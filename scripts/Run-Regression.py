#!/usr/bin/env python3
import argparse, json, os, re, subprocess, sys, time
from pathlib import Path
root=Path(__file__).resolve().parent.parent
p=argparse.ArgumentParser();p.add_argument('--output',type=Path,default=root/'artifacts'/'regression');p.add_argument('--suite',action='append');a=p.parse_args();a.output=a.output.resolve();a.output.mkdir(parents=True,exist_ok=True)
projects=sorted((root/'tests').glob('*/*.csproj')); results=[]
if a.suite:
    projects=[x for x in projects if x.stem in a.suite]
    if set(a.suite)!={x.stem for x in projects}:raise SystemExit('Required suite missing')
if not projects:raise SystemExit('No regression projects found')
priority=['EditorWindowsChecks','TextStudioWindowsChecks','QuickVideoEditorWindowsChecks']
projects.sort(key=lambda x:(priority.index(x.stem) if x.stem in priority else len(priority),x.stem))
def failure_details(text):
    lines=text.splitlines()
    # Never describe the last passing assertion as the cause of failure.
    errors=[line.strip() for line in lines if re.search(r'\berror\s+[A-Z]+\d+\b|\b(?:[\w.]+Exception|[\w.]+Error):|^\s*FAIL(?:ED)?\b|^\s*Command .* timed out',line,re.I)]
    last_pass=next((line.strip() for line in reversed(lines) if line.startswith('PASS:')),None)
    last_stage=next((line.strip()[len('STAGE: '):] for line in reversed(lines) if line.startswith('STAGE: ')),None)
    return {'failureMessage': errors[0][:1000] if errors else 'No explicit exception/compiler diagnostic; inspect full log and exit code.', 'lastPassingCheck':last_pass, 'lastStage':last_stage}
def emit(text):
    print(text.encode(sys.stdout.encoding or 'utf-8',errors='replace').decode(sys.stdout.encoding or 'utf-8'),flush=True)
for project in projects:
    name=project.stem; start=time.monotonic(); log=a.output/(name+'.log'); print('RUN '+name,flush=True)
    command=['dotnet','run','--no-build','--project',str(project),'-c','Release','-p:Platform=x64']
    compile_command=['dotnet','build',str(project),'-c','Release','-p:Platform=x64','-m:1','-p:BuildInParallel=false','--nologo']
    if name=='InstallerContractChecks':command+=['--',str(root)]
    try:
        with log.open('w',encoding='utf-8') as out:
            rc=subprocess.run(compile_command,cwd=root,stdout=out,stderr=subprocess.STDOUT,timeout=900).returncode
            if rc==0:
                rc=subprocess.run(command,cwd=root,stdout=out,stderr=subprocess.STDOUT,timeout=900).returncode
        status='PASS' if rc==0 else 'FAIL'
    except (subprocess.TimeoutExpired,OSError) as ex:
        status='FAIL';rc=-1
        with log.open('a',encoding='utf-8') as out:out.write('\n'+str(ex))
    entry=dict(suite=name,status=status,exitCode=rc,seconds=round(time.monotonic()-start,2),log=log.name)
    if status=='FAIL':
        detail=log.read_text(encoding='utf-8',errors='replace');entry.update(failure_details(detail))
        emit('Full log: '+str(log));emit(detail)
    results.append(entry);print(status+' '+name,flush=True)
    (a.output/'report.json').write_text(json.dumps(results,indent=2),encoding='utf-8')
print(f'{sum(x["status"]=="PASS" for x in results)}/{len(results)} passed; report: {a.output}',flush=True)
failed=[x for x in results if x['status']!='PASS']
summary=[f'{len(results)-len(failed)}/{len(results)} passed']
for x in failed:
    summary.extend([f'FAILED SUITE: {x["suite"]} (exit {x["exitCode"]})',f'CAUSE: {x["failureMessage"]}',f'LOG: {a.output/x["log"]}'])
    if x.get('lastStage'): summary.append('LAST STAGE (not necessarily cause): '+x['lastStage'])
    if x['lastPassingCheck']: summary.append('LAST PASS (not failure): '+x['lastPassingCheck'])
(a.output/'failure-summary.txt').write_text('\n'.join(summary)+'\n',encoding='utf-8')
if failed: emit('\n'.join(summary))
sys.exit(1 if failed else 0)
