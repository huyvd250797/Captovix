param([string]$Destination = (Join-Path (Split-Path $PSScriptRoot -Parent) 'media-engine'))
$ErrorActionPreference = 'Stop'
# Keep the exact pinned build; never fall back to an unpinned release alias or PATH executable.
$version = '9.0.2'
$archiveHash = '60f467265b1e312373dbcd92200c2618a74850f98d3d078e94296bb3fa2047ba'
$exeHash = '3256173f3f8bffd7df12227c68adf68025edb1832273a9530688a7bb1ed8edec'
$name = "ffmpeg-$version-essentials_build.zip"
$urls = @("https://github.com/GyanD/codexffmpeg/releases/download/$version/$name", "https://www.gyan.dev/ffmpeg/builds/packages/$name")
$local = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
$cacheRoot = Join-Path $local 'CaptovixBuildCache\media-engine'
$cacheDir = Join-Path $cacheRoot $archiveHash
$cached = Join-Path $cacheDir $name
$temp = Join-Path ([IO.Path]::GetTempPath()) ('Captovix-Engine-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
function Test-PinnedArchive([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $false }
    try { return ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() -eq $archiveHash) }
    catch { return $false }
}
try {
    $archive = Join-Path $temp 'engine.zip'
    $sources = @()
    if ($env:CAPTOVIX_FFMPEG_ARCHIVE) { $sources += $env:CAPTOVIX_FFMPEG_ARCHIVE }
    $sources += (Join-Path (Split-Path $PSScriptRoot -Parent) $name)
    $sources += $cached
    $verified = $false
    foreach ($candidate in $sources) {
        if (-not (Test-Path -LiteralPath $candidate -PathType Leaf)) { continue }
        try {
            Copy-Item -LiteralPath $candidate -Destination $archive -Force
            if (-not (Test-PinnedArchive $archive)) { throw 'Archive SHA256 does not match the pinned build.' }
            Write-Host "MEDIA_ENGINE: verified local archive $candidate"
            $verified = $true
            break
        } catch { Write-Warning "MEDIA_ENGINE: local archive rejected: $candidate ($($_.Exception.Message))" }
    }
    # Round-robin retries: a 503 on one source immediately tries the other.
    if (-not $verified) {
        # Windows PowerShell 5.1 can default to older TLS; keep newer protocols enabled.
        if ($PSVersionTable.PSVersion.Major -lt 6) {
            [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        }
        $oldProgress = $ProgressPreference
        $ProgressPreference = 'SilentlyContinue'
        try {
            for ($round = 1; $round -le 3 -and -not $verified; $round++) {
                foreach ($url in $urls) {
                    if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive -Force }
                    Write-Host "MEDIA_ENGINE: attempt $round/3 $url"
                    try {
                        Invoke-WebRequest -Uri $url -OutFile $archive -UseBasicParsing -TimeoutSec 300 -ErrorAction Stop
                        if (-not (Test-PinnedArchive $archive)) { throw 'Archive SHA256 does not match the pinned build.' }
                        $verified = $true
                        break
                    } catch { Write-Warning "MEDIA_ENGINE: download rejected or unavailable: $($_.Exception.Message)" }
                }
                if (-not $verified -and $round -lt 3) { Start-Sleep -Seconds (3 * $round) }
            }
        } finally { $ProgressPreference = $oldProgress }
    }
    if (-not $verified) {
        throw "MEDIA_ENGINE_UNAVAILABLE: All sources failed or returned an invalid archive. Download $name from $($urls[0]) or $($urls[1]), place it next to Build-Update.cmd (or set CAPTOVIX_FFMPEG_ARCHIVE to its full path), then rerun. Required SHA256: $archiveHash. No unverified engine was accepted."
    }
    # The working copy is verified before extraction; verify all required members exist.
    Expand-Archive -LiteralPath $archive -DestinationPath (Join-Path $temp 'expanded')
    $source = Join-Path $temp "expanded/ffmpeg-$version-essentials_build"
    $binary = Join-Path $source 'bin/ffmpeg.exe'
    $members = @{'bin/ffmpeg.exe'='ffmpeg.exe'; 'bin/ffprobe.exe'='ffprobe.exe'; 'LICENSE'='FFmpeg-LICENSE.txt'; 'README.txt'='FFmpeg-build.txt'}
    foreach ($member in $members.Keys) {
        $path = Join-Path $source $member
        if (-not (Test-Path -LiteralPath $path -PathType Leaf) -or (Get-Item -LiteralPath $path).Length -le 0) { throw "MEDIA_ENGINE: missing or empty archive member $member" }
    }
    if ((Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash.ToLowerInvariant() -ne $exeHash) { throw 'Media engine executable checksum mismatch.' }
    New-Item -ItemType Directory -Force -Path $Destination | Out-Null
    foreach ($member in $members.Keys) {
        $from = Join-Path $source $member
        $to = Join-Path $Destination $members[$member]
        Copy-Item -LiteralPath $from -Destination $to -Force
        if ((Get-FileHash -LiteralPath $to -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $from -Algorithm SHA256).Hash) { throw "MEDIA_ENGINE: installed member checksum mismatch: $to" }
    }
    # Cache only the complete pinned archive, using a unique temporary file in the same directory.
    # Cache failures must not invalidate a working, verified build dependency.
    $cacheTemp = $null
    try {
        if (-not (Test-PinnedArchive $cached)) {
            New-Item -ItemType Directory -Force -Path $cacheDir | Out-Null
            $cacheTemp = Join-Path $cacheDir ($name + '.' + [guid]::NewGuid().ToString('N') + '.partial')
            Copy-Item -LiteralPath $archive -Destination $cacheTemp
            if (-not (Test-PinnedArchive $cacheTemp)) { throw 'Cache copy checksum mismatch.' }
            if (-not (Test-PinnedArchive $cached)) {
                if (Test-Path -LiteralPath $cached) { [IO.File]::Replace($cacheTemp, $cached, $null) }
                else { [IO.File]::Move($cacheTemp, $cached) }
            }
        }
        if (Test-PinnedArchive $cached) { Write-Host "MEDIA_ENGINE: verified cache ready: $cached" }
    } catch { Write-Warning "MEDIA_ENGINE: cache not saved: $($_.Exception.Message)" }
    finally { if ($cacheTemp -and (Test-Path -LiteralPath $cacheTemp)) { Remove-Item -LiteralPath $cacheTemp -Force -ErrorAction SilentlyContinue } }
    Write-Host "MEDIA_ENGINE_READY: FFmpeg $version (verified)" -ForegroundColor Green
} finally { Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue }
