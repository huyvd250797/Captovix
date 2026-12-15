# Capture the same workload and duration for each release. The optional
# PresentMon CSV must cover the same interval and identify Captovix.exe.
param(
    [Parameter(Mandatory=$true)][int]$ProcessId,
    [ValidateRange(5,900)][int]$Seconds=60,
    [string]$PresentMonCsv,
    [string]$Output='quick-video-performance.json'
)
$ErrorActionPreference='Stop'
$app=Get-Process -Id $ProcessId
if($app.ProcessName -ne 'Captovix'){throw 'ProcessId must identify Captovix.exe.'}
$clock=[Diagnostics.Stopwatch]::StartNew()
$previousTime=$clock.Elapsed.TotalSeconds
$previousCpu=$app.TotalProcessorTime.TotalSeconds
$samples=[Collections.Generic.List[object]]::new()
$gpuAvailable=$true
while($clock.Elapsed.TotalSeconds -lt $Seconds){
    Start-Sleep -Milliseconds 1000
    $app.Refresh()
    if($app.HasExited){throw 'Captovix closed before sampling finished.'}
    $now=$clock.Elapsed.TotalSeconds
    $cpu=$app.TotalProcessorTime.TotalSeconds
    $gpu=$null
    if($gpuAvailable){
        try {
            $filter="Name LIKE 'pid_"+$ProcessId+"_%'"
            $engines=@(Get-CimInstance -ClassName Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine -Filter $filter | ForEach-Object { [double]$_.UtilizationPercentage })
            if($engines.Count){$gpu=($engines | Measure-Object -Maximum).Maximum}
        } catch {$gpuAvailable=$false}
    }
    $samples.Add([pscustomobject]@{
        seconds=[Math]::Round($now,3)
        cpuPercent=[Math]::Round(100*($cpu-$previousCpu)/(($now-$previousTime)*[Environment]::ProcessorCount),2)
        workingSetMiB=[Math]::Round($app.WorkingSet64/1MB,2)
        privateMiB=[Math]::Round($app.PrivateMemorySize64/1MB,2)
        busiestAppGpuEnginePercent=$gpu
    })
    $previousTime=$now
    $previousCpu=$cpu
}
$frameStats=$null
if($PresentMonCsv){
    $frames=@(Import-Csv -LiteralPath $PresentMonCsv | Where-Object {
        $_.Application -eq 'Captovix.exe' -and [int]$_.ProcessID -eq $ProcessId
    })
    if(!$frames.Count){throw 'No PresentMon rows for the requested Captovix process.'}
    if($frames[0].PSObject.Properties['SwapChainAddress']){
        $frames=@(($frames | Group-Object SwapChainAddress | Sort-Object Count -Descending | Select-Object -First 1).Group)
    }
    $field=if($frames[0].PSObject.Properties['MsBetweenPresents']){'MsBetweenPresents'}else{'FrameTime'}
    $times=@(foreach($frame in $frames){
        $value=0.0
        if([double]::TryParse($frame.$field,[Globalization.NumberStyles]::Float,[Globalization.CultureInfo]::InvariantCulture,[ref]$value) -and $value -gt 0){$value}
    })
    if(!$times.Count){throw 'PresentMon CSV has no positive presentation intervals.'}
    $sorted=@($times | Sort-Object)
    $avg=($times | Measure-Object -Average).Average
    $frameStats=[pscustomobject]@{
        samples=$times.Count
        appPresentationFps=[Math]::Round(1000/$avg,2)
        p95FrameTimeMs=[Math]::Round($sorted[[Math]::Min($sorted.Count-1,[int][Math]::Ceiling($sorted.Count*.95)-1)],2)
    }
}
$gpuSamples=@($samples | Where-Object {$null -ne $_.busiestAppGpuEnginePercent})
[pscustomobject]@{
    version=$app.MainModule.FileVersionInfo.ProductVersion
    processId=$ProcessId
    cpuMeanPercent=($samples | Measure-Object cpuPercent -Average).Average
    workingSetPeakMiB=($samples | Measure-Object workingSetMiB -Maximum).Maximum
    privatePeakMiB=($samples | Measure-Object privateMiB -Maximum).Maximum
    busiestAppGpuEnginePeakPercent=if($gpuSamples.Count){($gpuSamples | Measure-Object busiestAppGpuEnginePercent -Maximum).Maximum}else{$null}
    presentMon=$frameStats
    samples=$samples
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $Output -Encoding UTF8
