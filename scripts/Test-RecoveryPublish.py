#!/usr/bin/env python3
"""Offline orchestration regression: simulated dotnet and smoke exit codes only."""
import errno,importlib.util,json,os,shutil,tempfile,unittest
from pathlib import Path
spec=importlib.util.spec_from_file_location('recovery_publish',Path(__file__).with_name('Publish-Recovery.py'))
mod=importlib.util.module_from_spec(spec);spec.loader.exec_module(mod)
class PipelineTests(unittest.TestCase):
    def scenario(self, outcomes, smoke=0, missing=False, cleanup=None):
        with tempfile.TemporaryDirectory() as tmp:
            base=Path(tmp); root=base/'source'; (root/'src/Captovix').mkdir(parents=True)
            (root/'src/Captovix/Captovix.csproj').write_text('<Project><PropertyGroup><Version>1.78.0</Version></PropertyGroup></Project>')
            (root/'src/Captovix.Recovery/obj').mkdir(parents=True)
            (root/'src/Captovix.Recovery/obj/stale.txt').write_text('stale')
            attempts=[];smokes=[];out=base/'output';logs=base/'logs'
            def fake(cmd,cwd,log,timeout,env=None):
                log.write_text('fake execution',encoding='utf-8')
                if cmd[1]=='--info': return 0
                if cmd[1]=='publish':
                    self.assertFalse((cwd/'src/Captovix.Recovery/obj').exists())
                    self.assertIn('--disable-build-servers',cmd); self.assertIn('-p:PublishSingleFile=true',cmd)
                    attempts.append(str(cwd));code,text=outcomes[len(attempts)-1];log.write_text(text,encoding='utf-8')
                    if code==0 and not missing:
                        p=Path(cmd[-1]);p.mkdir();(p/mod.EXE).write_bytes(b'MZ'+b'x'*2000)
                    return code
                self.assertEqual(cmd[1:],[ '--verify-bundle','1.78.0']);self.assertEqual(list(cwd.iterdir()),[cwd/mod.EXE]);self.assertTrue(env['DOTNET_BUNDLE_EXTRACT_BASE_DIR']);smokes.append(str(cwd));return smoke
            def cleaner(work):
                if cleanup is None: return mod.cleanup_workspace(work)
                # Inject cleanup outcome; remove test-only workspace afterwards.
                result=cleanup(work)
                shutil.rmtree(work)
                return result
            rc=mod.publish(root,out,logs,fake,cleaner);report=json.loads((logs/'report.json').read_text());self.assertEqual(len(attempts),len(set(attempts)))
            return rc,report,len(attempts),len(smokes),(out/mod.EXE).exists()
    def test_success(self):
        rc,r,n,s,exists=self.scenario([(0,'ok')]);self.assertEqual((rc,r['status'],n,s,exists),(0,'PASS',1,1,True))
    def test_retry_known(self):
        msg='GenerateBundle: It is forbidden to change Manifest state after it was written or BundleId was obtained.'
        rc,r,n,s,exists=self.scenario([(1,msg),(0,'ok')]);self.assertEqual((rc,r['status'],n,s,exists),(0,'PASS',2,1,True));self.assertEqual(r['attempts'][0]['status'],'FAIL')
    def test_persistent_failure(self):
        msg='GenerateBundle: It is forbidden to change Manifest state after it was written or BundleId was obtained.'
        rc,r,n,s,exists=self.scenario([(1,msg),(1,msg)]);self.assertEqual((rc,r['status'],n,s,exists),(1,'FAIL',2,0,False))
    def test_other_failure(self):
        rc,r,n,s,exists=self.scenario([(1,'error CS1002')]);self.assertEqual((rc,r['status'],n,s,exists),(1,'FAIL',1,0,False))
    def test_smoke_failure(self):
        rc,r,n,s,exists=self.scenario([(0,'ok')],smoke=3);self.assertEqual((rc,r['status'],n,s,exists),(1,'FAIL',1,1,False))
    def test_missing_exe(self):
        rc,r,n,s,exists=self.scenario([(0,'ok')],missing=True);self.assertEqual((rc,r['status'],n,s,exists),(1,'FAIL',1,0,False))
    def test_deferred_cleanup_preserves_success(self):
        def locked(work): return {'status':'DEFERRED','path':str(work),'error':'WinError 5'}
        rc,r,n,s,exists=self.scenario([(0,'ok')],cleanup=locked)
        self.assertEqual((rc,r['status'],n,s,exists),(0,'PASS',1,1,True))
        self.assertEqual(r['attempts'][0]['cleanup']['status'],'DEFERRED')
        self.assertEqual(r['attempts'][0]['smokeExitCode'],0)
        self.assertEqual(len(r['sha256']),64)
    def test_deferred_cleanup_never_masks_failed_smoke(self):
        def locked(work): return {'status':'DEFERRED','path':str(work),'error':'WinError 5'}
        rc,r,n,s,exists=self.scenario([(0,'ok')],smoke=3,cleanup=locked)
        self.assertEqual((rc,r['status'],n,s,exists),(1,'FAIL',1,1,False))
        self.assertEqual(r['attempts'][0]['status'],'SMOKE_FAIL')
        self.assertEqual(r['attempts'][0]['smokeExitCode'],3)
    def test_unexpected_cleanup_error_blocks_publish(self):
        rc,r,n,s,exists=self.scenario([(0,'ok')],cleanup=lambda p:{'status':'FAIL','path':str(p),'error':'unexpected IO'})
        self.assertEqual((rc,r['status'],n,s,exists),(1,'FAIL',1,1,False))
        self.assertEqual(r['attempts'][0]['stageStatus'],'VERIFIED')
    def test_retry_transient_lock(self):
        calls=[]; delays=[]
        with tempfile.TemporaryDirectory() as tmp:
            path=Path(tmp)/'work';path.mkdir()
            def remove(p):
                calls.append(p)
                if len(calls)<3: raise PermissionError(errno.EACCES,'locked executable')
                shutil.rmtree(p)
            result=mod.cleanup_workspace(path,remove=remove,sleep=delays.append)
            self.assertEqual(result,{'status':'REMOVED','attempts':3})
            self.assertEqual(delays,[.25,.5]);self.assertFalse(path.exists())
    def test_persistent_lock_is_bounded(self):
        calls=[]; delays=[]
        def remove(p):
            calls.append(p);raise PermissionError(errno.EACCES,'locked executable')
        result=mod.cleanup_workspace(Path('private-work'),remove=remove,sleep=delays.append)
        self.assertEqual(result['status'],'DEFERRED');self.assertEqual(len(calls),6)
        self.assertEqual(sum(delays),7.75)
    def test_other_cleanup_error_not_retried(self):
        def remove(p): raise OSError(errno.EIO,'disk error')
        result=mod.cleanup_workspace(Path('private-work'),remove=remove,sleep=lambda _:self.fail('unexpected retry'))
        self.assertEqual(result['status'],'FAIL');self.assertEqual(result['attempts'],1)
    @unittest.skipUnless(os.name=='nt','requires actual Windows file sharing semantics')
    def test_real_windows_no_delete_sharing(self):
        import ctypes
        from ctypes import wintypes
        k=ctypes.WinDLL('kernel32',use_last_error=True)
        k.CreateFileW.argtypes=[wintypes.LPCWSTR,wintypes.DWORD,wintypes.DWORD,wintypes.LPVOID,wintypes.DWORD,wintypes.DWORD,wintypes.HANDLE]
        k.CreateFileW.restype=wintypes.HANDLE
        k.CloseHandle.argtypes=[wintypes.HANDLE];k.CloseHandle.restype=wintypes.BOOL
        with tempfile.TemporaryDirectory() as tmp:
            work=Path(tmp)/'work';work.mkdir(); exe=work/'Captovix.Recovery.exe';exe.write_bytes(b'fixture')
            # Allow reading/writing but deliberately deny delete sharing.
            handle=k.CreateFileW(str(exe),0x80000000,3,None,3,0x80,None)
            if handle==ctypes.c_void_p(-1).value: raise ctypes.WinError(ctypes.get_last_error())
            try:
                result=mod.cleanup_workspace(work,sleep=lambda _:None)
                self.assertEqual(result['status'],'DEFERRED');self.assertTrue(exe.exists())
            finally:
                if not k.CloseHandle(handle): raise ctypes.WinError(ctypes.get_last_error())
            self.assertEqual(mod.cleanup_workspace(work)['status'],'REMOVED')
if __name__=='__main__':unittest.main()
