#!/usr/bin/env python3
import argparse, json, os, subprocess, sys, time
from pathlib import Path
root=Path(__file__).resolve().parent.parent
p=argparse.ArgumentParser();p.add_argument('--output',type=Path,default=root/'artifacts'/'regression');p.add_argument('--suite',action='append');a=p.parse_args();a.output=a.output.resolve();a.output.mkdir(parents=True,exist_ok=True)
projects=sorted((root/'tests').glob('*/*.csproj')); results=[]
if a.suite:
    projects=[x for x in projects if x.stem in a.suite]
    if set(a.suite)!={x.stem for x in projects}:raise SystemExit('Required suite missing')
if not projects:raise SystemExit('No regression projects found')
for project in projects:
    name=project.stem; start=time.monotonic(); log=a.output/(name+'.log'); print('RUN '+name,flush=True)
    command=['dotnet','run','--project',str(project),'-c','Release','-p:Platform=x64']
    if name=='InstallerContractChecks':command+=['--',str(root)]
    try:
        with log.open('w',encoding='utf-8') as out:
            rc=subprocess.run(command,cwd=root,stdout=out,stderr=subprocess.STDOUT,timeout=900).returncode
        status='PASS' if rc==0 else 'FAIL'
    except (subprocess.TimeoutExpired,OSError) as ex:
        status='FAIL';rc=-1
        with log.open('a',encoding='utf-8') as out:out.write('\n'+str(ex))
    results.append(dict(suite=name,status=status,exitCode=rc,seconds=round(time.monotonic()-start,2),log=log.name));print(status+' '+name,flush=True)
    if status=='FAIL':
        with log.open('r',encoding='utf-8',errors='replace') as f:
            print('Full log: '+str(log),flush=True)
            print(f.read(),flush=True)
    (a.output/'report.json').write_text(json.dumps(results,indent=2),encoding='utf-8')
print(f'{sum(x["status"]=="PASS" for x in results)}/{len(results)} passed; report: {a.output}',flush=True)
sys.exit(0 if all(x['status']=='PASS' for x in results) else 1)
