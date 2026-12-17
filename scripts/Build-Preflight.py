#!/usr/bin/env python3
"""Compile application and recovery before regression. Never suppress build errors."""
import argparse
import json
import subprocess
import sys
from pathlib import Path

root = Path(__file__).resolve().parent.parent
parser = argparse.ArgumentParser()
parser.add_argument('--output', type=Path, default=root/'artifacts'/'compile-preflight')
args = parser.parse_args()
output = args.output.resolve()
output.mkdir(parents=True, exist_ok=True)
report = output/'report.json'
results = []
report.write_text('[]', encoding='utf-8')
# Preserve the exact contract diagnostic alongside compiler reports.
contract_log = output/'EditorContracts.log'
with contract_log.open('wb') as stream:
    contract = subprocess.run([sys.executable, str(root/'scripts/Check-EditorContracts.py')], cwd=root, stdout=stream, stderr=subprocess.STDOUT)
print(contract_log.read_text(encoding='utf-8', errors='replace'), flush=True)
if contract.returncode != 0:
    report.write_text(json.dumps([{'project':'EditorContracts','status':'FAIL','exitCode':contract.returncode,'log':contract_log.name}], indent=2), encoding='utf-8')
    sys.exit(1)
pipeline_log=output/'RecoveryPublishPipelineChecks.log'
with pipeline_log.open('wb') as stream:
    pipeline=subprocess.run([sys.executable, str(root/'scripts/Test-RecoveryPublish.py')], cwd=root, stdout=stream, stderr=subprocess.STDOUT)
if pipeline.returncode != 0:
    print(pipeline_log.read_text(encoding='utf-8', errors='replace'), flush=True)
    report.write_text(json.dumps([{'project':'RecoveryPublishPipelineChecks','status':'FAIL','exitCode':pipeline.returncode,'log':pipeline_log.name}],indent=2),encoding='utf-8')
    sys.exit(1)
print('RECOVERY PUBLISH PIPELINE SIMULATION PASS; real publish still required.',flush=True)
# XML-only suite: catch layout contract errors before the expensive application
# compile/publish. The same suite still runs in the mandatory candidate gate.
layout_log = output/'ShellLayoutChecks.log'
print('CHECK ShellLayoutChecks (source structure)', flush=True)
try:
    with layout_log.open('wb') as stream:
        layout_rc = subprocess.run(['dotnet', 'run', '--project', 'tests/ShellLayoutChecks/ShellLayoutChecks.csproj', '-c', 'Release', '-p:Platform=x64'], cwd=root, stdout=stream, stderr=subprocess.STDOUT, timeout=300).returncode
except (OSError, subprocess.TimeoutExpired) as exc:
    layout_rc = -1
    with layout_log.open('ab') as stream:
        stream.write(('\n'+str(exc)).encode('utf-8', errors='replace'))
results.append({'project':'ShellLayoutChecks','status':'PASS' if layout_rc == 0 else 'FAIL','exitCode':layout_rc,'log':layout_log.name})
report.write_text(json.dumps(results, indent=2), encoding='utf-8')
layout_message = layout_log.read_text(encoding='utf-8', errors='replace')
print(layout_message.encode(sys.stdout.encoding or 'utf-8', errors='replace').decode(sys.stdout.encoding or 'utf-8'), flush=True)
if layout_rc != 0:
    print('SHELL LAYOUT PREFLIGHT FAILED; application compile/publish and candidate regression have not started.', flush=True)
    sys.exit(1)
for name, project in [('Captovix', 'src/Captovix/Captovix.csproj'),
                      ('Captovix.Recovery', 'src/Captovix.Recovery/Captovix.Recovery.csproj')]:
    log = output/(name+'.log')
    print(f'COMPILE {name}', flush=True)
    command = ['dotnet', 'build', project, '-c', 'Release', '-p:Platform=x64', '--nologo']
    try:
        with log.open('wb') as stream:
            rc = subprocess.run(command, cwd=root, stdout=stream, stderr=subprocess.STDOUT, timeout=1800).returncode
    except (OSError, subprocess.TimeoutExpired) as exc:
        rc = -1
        with log.open('ab') as stream:
            stream.write(('\n'+str(exc)).encode('utf-8', errors='replace'))
    results.append({'project': name, 'status': 'PASS' if rc == 0 else 'FAIL', 'exitCode': rc, 'log': log.name})
    report.write_text(json.dumps(results, indent=2), encoding='utf-8')
    print(f'{results[-1]["status"]} {name}; log: {log}', flush=True)
    if rc != 0:
        # Print full compiler diagnostics and retain original log on disk.
        message = log.read_text(encoding='utf-8', errors='replace')
        print(message.encode(sys.stdout.encoding or 'utf-8', errors='replace').decode(sys.stdout.encoding or 'utf-8'), flush=True)
        print('COMPILE PREFLIGHT FAILED; regression has not started.', flush=True)
        sys.exit(1)
print('COMPILE PREFLIGHT PASS (2/2); checking actual Recovery Center publish.', flush=True)
recovery_log = output/'RecoveryPublish'
rc = subprocess.run([sys.executable, str(root/'scripts/Publish-Recovery.py'),
                     '--output', str(root/'artifacts/recovery-publish'), '--logs', str(recovery_log)], cwd=root).returncode
results.append({'project':'RecoveryPublish','status':'PASS' if rc == 0 else 'FAIL','exitCode':rc,'log':'RecoveryPublish/report.json'})
report.write_text(json.dumps(results, indent=2), encoding='utf-8')
if rc != 0:
    print('RECOVERY PUBLISH PREFLIGHT FAILED; regression has not started.', flush=True)
    sys.exit(1)
print('BUILD PREFLIGHT PASS: compile + Recovery standalone publish/smoke; runtime regression still required.', flush=True)
