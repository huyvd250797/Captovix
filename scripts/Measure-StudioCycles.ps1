param([int]$Cycles=10,[string]$Output='artifacts/studio-cycles')
$ErrorActionPreference='Stop'
if($Cycles -lt 1 -or $Cycles -gt 50){throw 'Cycles must be 1..50.'}
$root=Split-Path $PSScriptRoot -Parent
Set-Location $root
New-Item -ItemType Directory -Path $Output -Force | Out-Null
# This executable drives real image/video/camera entry/exit and decoder release;
# each run is isolated by the existing test host and does not use production credentials.
dotnet build tests/QuickVideoEditorWindowsChecks/QuickVideoEditorWindowsChecks.csproj -c Release -p:Platform=x64 -m:1 -p:BuildInParallel=false
if($LASTEXITCODE -ne 0){throw 'Studio regression compile failed.'}
$rows=@()
for($i=1;$i -le $Cycles;$i++){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    dotnet run --no-build --project tests/QuickVideoEditorWindowsChecks/QuickVideoEditorWindowsChecks.csproj -c Release -p:Platform=x64 *> (Join-Path $Output "cycle-$i.log")
    $code=$LASTEXITCODE
    $rows+=@{Cycle=$i;Seconds=$clock.Elapsed.TotalSeconds;ExitCode=$code}
    $rows | ConvertTo-Json | Set-Content (Join-Path $Output 'cycles.json') -Encoding UTF8
    if($code -ne 0){throw "Studio lifecycle cycle $i failed. See its full log."}
}
Write-Host 'Decoder lifecycle cycles completed. Measure interactive latency / CPU / RAM separately using Measure-QuickVideo.ps1 and the same real workload.'
