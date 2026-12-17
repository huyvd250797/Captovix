#!/usr/bin/env python3
"""Fail early if a known reflection-sensitive Editor entry point drifts.
This is a targeted source guard, not a general C# parser or runtime test.
"""
import argparse, re, sys
from pathlib import Path

def check(root):
    source = root / 'src/Captovix'
    texts = [p.read_text(encoding='utf-8-sig') for p in source.glob('MainWindow*.cs')]
    errors = []
    expected = {'SelectTool': 'EditorTool tool', 'SelectToolCore': 'EditorTool tool,bool preserveSelection', 'SelectUserTool': 'EditorTool tool', 'EnterVideoStudio': '', 'ExitVideoStudio': '', 'ChooseStyle': 'Annotation style'}
    for name, signature in expected.items():
        declarations = [m.group(1) for text in texts for m in re.finditer(r'\b(?:private|internal|public|protected)\s+void\s+' + name + r'\s*\(([^()]*)\)', text)]
        normalize = lambda s: re.sub(r'\s+', '', s)
        if len(declarations) != 1 or normalize(declarations[0]) != normalize(signature):
            errors.append(f'{name}: expected exactly one declaration ({signature}); found {declarations}')
    candidate = (root/'scripts/Build-UpdateCandidate.ps1').read_text(encoding='utf-8-sig')
    match = re.search(r'\$selectedChecks\s*=\s*@\(([^)]*)\)', candidate)
    selected = set(re.findall(r"'([^']+)'", match.group(1))) if match else set()
    required = {'EditorWindowsChecks', 'TextStudioWindowsChecks', 'QuickVideoEditorWindowsChecks', 'SmartLibraryWindowsChecks', 'ShellLayoutChecks'}
    for project in (root/'tests').glob('*/*.csproj'):
        if any(re.search(r'"SelectTool"', p.read_text(encoding='utf-8-sig')) for p in project.parent.rglob('*.cs')):
            required.add(project.stem)
    for name in sorted(required - selected):
        errors.append(f'{name}: reflection-sensitive Editor suite missing from candidate gate')
    # The real-media console fixture drives async WPF selection. STAThread
    # without a dispatcher synchronization context is not sufficient.
    quick = (root/'tests/QuickVideoEditorWindowsChecks/Program.cs').read_text(encoding='utf-8-sig')
    install = 'SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher))'
    if install not in quick or quick.index(install) > quick.index('new MainWindow()'):
        errors.append('QuickVideoEditorWindowsChecks: install owner dispatcher synchronization context before constructing windows')
    return errors

if __name__ == '__main__':
    p = argparse.ArgumentParser(); p.add_argument('--root', type=Path, default=Path(__file__).resolve().parent.parent); a=p.parse_args()
    errors=check(a.root)
    for error in errors: print('EDITOR CONTRACT FAIL: '+error, flush=True)
    if errors: sys.exit(1)
    print('EDITOR CONTRACT PASS: stable selection signatures and required suites', flush=True)
