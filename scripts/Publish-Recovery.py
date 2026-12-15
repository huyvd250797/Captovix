#!/usr/bin/env python3
"""Build a standalone Recovery Center in a fresh source workspace per attempt.
Retry only the observed SDK GenerateBundle manifest error, never a failed smoke test.
"""
import argparse, errno, hashlib, json, os, shutil, subprocess, sys, tempfile, time
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parent.parent
EXE = 'Captovix.Recovery.exe'

def emit(text):
    print(text.encode(sys.stdout.encoding or 'utf-8', errors='replace').decode(sys.stdout.encoding or 'utf-8'), flush=True)

def run(command, cwd, log, timeout, env=None):
    with log.open('wb') as stream:
        stream.write(('COMMAND: '+repr(command)+'\n').encode('utf-8')); stream.flush()
        try:
            return subprocess.run(command, cwd=cwd, stdout=stream, stderr=subprocess.STDOUT, timeout=timeout, env=env).returncode
        except (OSError, subprocess.TimeoutExpired) as exc:
            stream.write(('\n'+str(exc)).encode('utf-8', errors='replace'))
            return -1

def is_bundle_error(text):
    return 'GenerateBundle' in text and 'It is forbidden to change Manifest state after it was written or BundleId was obtained.' in text

def is_pe(path):
    with path.open('rb') as f: return f.read(2)==b'MZ'

def copy_workspace(root, work):
    # Keep linked C# files, project references, assets and root build configuration.
    # Never reuse a previous attempt's obj/bin or publish output.
    shutil.copytree(root/'src', work/'src', ignore=shutil.ignore_patterns('bin','obj','.vs','_wpftmp*','*.log','*.pdb'))
    for p in root.iterdir():
        if p.is_file() and (p.name.lower() in {'global.json','nuget.config','directory.build.props','directory.build.targets','directory.packages.props'}):
            shutil.copy2(p, work/p.name)

def is_cleanup_lock(exc):
    # Windows may retain an executable mapping briefly after its process exits,
    # or a scanner may open it. Only known access/sharing errors are deferrable.
    winerror = getattr(exc, 'winerror', None)
    if winerror is not None:
        return winerror in (5, 32, 33)
    return exc.errno in (errno.EACCES, errno.EPERM, errno.EBUSY)


def cleanup_workspace(work, *, remove=shutil.rmtree, sleep=time.sleep):
    """Remove only this invocation's private workspace. Never kill other processes.

    A successful child exit and validation are separate from temporary-file cleanup.
    Persistent sharing violations are reported, not allowed to overwrite test results.
    Unexpected cleanup failures still block the build.
    """
    delays = (0.25, 0.5, 1, 2, 4)
    for index in range(len(delays) + 1):
        try:
            remove(work)
            return {'status': 'REMOVED', 'attempts': index + 1}
        except FileNotFoundError as exc:
            if not work.exists():
                return {'status': 'REMOVED', 'attempts': index + 1}
            return {'status': 'FAIL', 'attempts': index + 1, 'path': str(work), 'error': str(exc)}
        except OSError as exc:
            if not is_cleanup_lock(exc):
                return {'status': 'FAIL', 'attempts': index + 1, 'path': str(work), 'error': str(exc)}
            if index == len(delays):
                return {'status': 'DEFERRED', 'attempts': index + 1, 'path': str(work), 'error': str(exc)}
            sleep(delays[index])


def publish(root, output, logs, runner=run, cleaner=cleanup_workspace):
    version=ET.parse(root/'src/Captovix/Captovix.csproj').findtext('.//Version')
    logs.mkdir(parents=True, exist_ok=True)
    output.mkdir(parents=True, exist_ok=True)
    entries=[]
    report=logs/'report.json'
    def record(status, **extra):
        report.write_text(json.dumps(dict(status=status, version=version, attempts=entries, **extra),indent=2),encoding='utf-8')
    record('RUNNING')
    runner(['dotnet','--info'], root, logs/'dotnet-info.log', 60)
    for attempt in (1,2):
        log=logs/f'publish-attempt-{attempt}.log'
        entry={'attempt':attempt,'log':log.name,'status':'RUNNING'}; entries.append(entry)
        # No TemporaryDirectory finalizer: it could mask the actual test result
        # with WinError 5 while Windows releases the standalone executable.
        work=None; stage=None; digest=None
        try:
            work=Path(tempfile.mkdtemp(prefix='CVX-recovery-'))
            copy_workspace(root,work); out=work/'publish'
            cmd=['dotnet','publish','src/Captovix.Recovery/Captovix.Recovery.csproj','-c','Release','-r','win-x64','--self-contained','true','--disable-build-servers',f'-p:Version={version}','-p:PublishSingleFile=true','-p:IncludeNativeLibrariesForSelfExtract=true','-p:EnableCompressionInSingleFile=false','-p:DebugType=None','-p:DebugSymbols=false','-p:UseSharedCompilation=false','-o',str(out)]
            emit(f'RECOVERY PUBLISH attempt {attempt}/2 (fresh workspace, uncompressed standalone bundle)')
            rc=runner(cmd,work,log,1800)
            text=log.read_text(encoding='utf-8',errors='replace')
            entry['exitCode']=rc
            if rc != 0:
                entry.update(status='FAIL',knownBundleError=is_bundle_error(text)); emit(text)
            else:
                exe=out/EXE
                if not exe.is_file() or exe.stat().st_size < 1024 or not is_pe(exe):
                    entry['status']='INVALID_OUTPUT'; emit('Missing or invalid Recovery executable.')
                else:
                    # Run only the copied EXE in an otherwise empty directory.
                    smoke=work/'standalone-smoke'; smoke.mkdir(); copied=smoke/EXE; shutil.copy2(exe,copied)
                    env=dict(os.environ,DOTNET_BUNDLE_EXTRACT_BASE_DIR=str(work/'bundle-extract'))
                    smoke_log=logs/f'smoke-attempt-{attempt}.log'
                    # subprocess.run waits for the actual child exit, including on timeout.
                    rc=runner([str(copied),'--verify-bundle',version],smoke,smoke_log,90,env)
                    entry.update(smokeExitCode=rc,smokeLog=smoke_log.name)
                    if rc!=0:
                        entry['status']='SMOKE_FAIL'; emit(smoke_log.read_text(encoding='utf-8',errors='replace'))
                    else:
                        # Stage outside temporary workspace; publish only after smoke PASS.
                        fd, name=tempfile.mkstemp(prefix='.recovery-',suffix='.tmp',dir=output); os.close(fd)
                        stage=Path(name)
                        shutil.copy2(exe,stage)
                        with stage.open('rb') as stream:
                            h=hashlib.sha256()
                            for chunk in iter(lambda:stream.read(1024*1024),b''): h.update(chunk)
                            digest=h.hexdigest()
                        if not is_pe(stage): raise OSError('Invalid staged Recovery executable')
                        entry['status']='VERIFIED'
        except Exception as exc:
            entry.update(status='FAIL',error=repr(exc)); emit('RECOVERY PUBLISH ERROR: '+repr(exc))
        finally:
            # Report actual exit codes and smoke result even if cleanup is interrupted.
            record('RUNNING')
            if work is not None:
                try:
                    cleanup=cleaner(work)
                except Exception as exc:
                    cleanup={'status':'FAIL','path':str(work),'error':repr(exc)}
                entry['cleanup']=cleanup
                if cleanup['status']!='REMOVED':
                    emit('RECOVERY TEMP CLEANUP '+cleanup['status']+': '+str(cleanup.get('path',''))+'; '+str(cleanup.get('error','')))
                    if cleanup['status']=='DEFERRED':
                        emit('Temporary build files only; retry removal after the file lock is released. No user data was touched.')
        if entry.get('cleanup',{}).get('status')=='FAIL':
            # Preserve the original stage outcome rather than replacing it.
            entry['stageStatus']=entry['status']; entry['status']='CLEANUP_FAIL'
        if entry['status']=='VERIFIED':
            try:
                os.replace(stage,output/EXE)
                stage=None
                entry['status']='PASS'
                record('PASS',sha256=digest,output=str(output/EXE))
                emit('RECOVERY PUBLISH + standalone smoke PASS'); return 0
            except OSError as exc:
                entry.update(status='OUTPUT_FAIL',error=repr(exc)); emit('RECOVERY OUTPUT ERROR: '+repr(exc))
        if stage is not None:
            try: stage.unlink(missing_ok=True)
            except OSError as exc:
                entry['stageCleanupError']=repr(exc); emit('RECOVERY STAGING CLEANUP ERROR: '+repr(exc))
        record('FAIL')
        if attempt==1 and entry['status']=='FAIL' and entry.get('knownBundleError'):
            emit('Known GenerateBundle manifest-state error; retry once in a NEW source workspace.'); continue
        return 1
    return 1

if __name__=='__main__':
    parser=argparse.ArgumentParser(); parser.add_argument('--output',type=Path,required=True); parser.add_argument('--logs',type=Path,required=True); args=parser.parse_args()
    sys.exit(publish(ROOT,args.output.resolve(),args.logs.resolve()))
