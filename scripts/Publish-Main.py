#!/usr/bin/env python3
"""Actual application publish gate, with persistent diagnostics."""
import argparse,json,subprocess,sys
from pathlib import Path
root=Path(__file__).resolve().parent.parent
p=argparse.ArgumentParser(); p.add_argument('--output',type=Path,required=True); p.add_argument('--logs',type=Path,required=True); a=p.parse_args()
a.logs.mkdir(parents=True,exist_ok=True); log=a.logs/'publish.log'
command=['dotnet','publish','src/Captovix/Captovix.csproj','-c','Release','-r','win-x64','--self-contained','true','-p:Platform=x64','-p:PublishSingleFile=false','-p:DebugType=None','-p:DebugSymbols=false','-o',str(a.output.resolve())]
with log.open('wb') as stream:
    try: rc=subprocess.run(command,cwd=root,stdout=stream,stderr=subprocess.STDOUT,timeout=1800).returncode
    except (OSError,subprocess.TimeoutExpired) as exc: rc=-1; stream.write(str(exc).encode('utf-8',errors='replace'))
required=['Captovix.exe','Captovix.dll','Captovix.runtimeconfig.json']
missing=[n for n in required if not (a.output/n).is_file() or (a.output/n).stat().st_size==0]
ok=rc==0 and not missing
(a.logs/'report.json').write_text(json.dumps(dict(status='PASS' if ok else 'FAIL',exitCode=rc,missing=missing,log=log.name),indent=2),encoding='utf-8')
if not ok:
    text=log.read_text(encoding='utf-8',errors='replace'); print(text.encode(sys.stdout.encoding or 'utf-8',errors='replace').decode(sys.stdout.encoding or 'utf-8'),flush=True)
    print('MAIN PUBLISH FAIL; missing: '+str(missing),flush=True)
else: print('MAIN PUBLISH PASS; regression still required.',flush=True)
sys.exit(0 if ok else 1)
