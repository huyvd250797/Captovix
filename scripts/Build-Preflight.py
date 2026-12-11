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
print('COMPILE PREFLIGHT PASS (2/2); runtime tests still required.', flush=True)
