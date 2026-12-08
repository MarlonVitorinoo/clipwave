# Downloads a static ffmpeg build into tools/ffmpeg (never touches C:).
# Usage: ./scripts/fetch-ffmpeg.ps1 [-Force]
param(
  [switch]$Force
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'env.ps1')

$RepoRoot = Split-Path -Parent $PSScriptRoot
$ToolsDir = Join-Path $RepoRoot 'tools'
$FfmpegDir = Join-Path $ToolsDir 'ffmpeg'
$FfmpegExe = Join-Path $FfmpegDir 'ffmpeg.exe'
$FfprobeExe = Join-Path $FfmpegDir 'ffprobe.exe'
$WorkDir = Join-Path $env:TEMP 'clipwave-ffmpeg-download'
$ZipPath = Join-Path $WorkDir 'ffmpeg.zip'

# gyan.dev essentials is the smallest full-featured Windows build; BtbN is the fallback.
$Sources = @(
  'https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip',
  'https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip'
)

function Test-Ffmpeg {
  if (-not (Test-Path $FfmpegExe)) { return $false }
  try {
    # ffmpeg prints its banner on stderr; PowerShell 5.1 wraps that as error records.
    $out = (& $FfmpegExe -version 2>&1 | Out-String)
    return ($LASTEXITCODE -eq 0 -and $out -match 'ffmpeg version')
  } catch { return $false }
}

if ((Test-Ffmpeg) -and -not $Force) {
  Write-Host "ffmpeg already present: $FfmpegExe"
  & $FfmpegExe -version | Select-Object -First 1
  exit 0
}

New-Item -ItemType Directory -Force -Path $ToolsDir, $FfmpegDir, $WorkDir | Out-Null
if ($Force -and (Test-Path $ZipPath)) { Remove-Item $ZipPath -Force }

$downloaded = $false
foreach ($url in $Sources) {
  try {
    Write-Host "Downloading $url ..."
    if (Get-Command curl.exe -ErrorAction SilentlyContinue) {
      # curl resumes a partial download and is much faster than Invoke-WebRequest on PS 5.1.
      & curl.exe -L --fail --retry 3 -C - -o $ZipPath $url
      if ($LASTEXITCODE -ne 0) { throw "curl.exe exited with $LASTEXITCODE" }
    } else {
      $ProgressPreference = 'SilentlyContinue'
      Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $ZipPath -TimeoutSec 600
    }
    $downloaded = $true
    break
  } catch {
    Write-Warning "Download failed from $url : $($_.Exception.Message)"
  }
}

if (-not $downloaded) {
  throw 'Could not download ffmpeg from any known source.'
}

$extractDir = Join-Path $WorkDir 'extracted'
try {
  Write-Host 'Extracting...'
  Remove-Item $extractDir -Recurse -Force -ErrorAction SilentlyContinue
  Expand-Archive -Path $ZipPath -DestinationPath $extractDir -Force

  $ffmpeg = Get-ChildItem -Path $extractDir -Recurse -Filter 'ffmpeg.exe' | Select-Object -First 1
  if (-not $ffmpeg) { throw 'ffmpeg.exe not found inside the downloaded archive.' }
  $binDir = $ffmpeg.DirectoryName

  Copy-Item (Join-Path $binDir 'ffmpeg.exe') $FfmpegDir -Force
  if (Test-Path (Join-Path $binDir 'ffprobe.exe')) {
    Copy-Item (Join-Path $binDir 'ffprobe.exe') $FfmpegDir -Force
  }
} finally {
  Remove-Item $extractDir -Recurse -Force -ErrorAction SilentlyContinue
}

if (-not (Test-Ffmpeg)) {
  throw "ffmpeg validation failed: $FfmpegExe -version did not report a version."
}

# The zip is only kept while it is useful for a retry; drop it once ffmpeg is installed.
Remove-Item $ZipPath -Force -ErrorAction SilentlyContinue

Write-Host "ffmpeg ready at $FfmpegExe"
& $FfmpegExe -version | Select-Object -First 1
if (Test-Path $FfprobeExe) { & $FfprobeExe -version | Select-Object -First 1 }
