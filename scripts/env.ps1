# Build/dev environment for Clipwave on Windows.
# Every cache and temp directory is pinned outside the system drive (C:).
$ErrorActionPreference = 'Stop'

$RepoRoot = Split-Path -Parent $PSScriptRoot
$StudioRoot = Split-Path -Parent $RepoRoot
$CacheRoot = Join-Path $StudioRoot 'Cache'
$TempRoot = Join-Path $StudioRoot 'Temp'

$env:DOTNET_CLI_HOME = Join-Path $CacheRoot 'dotnet-home'
$env:NUGET_PACKAGES = Join-Path $CacheRoot 'nuget'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $CacheRoot 'nuget-http-cache'
$env:NUGET_PLUGIN_CACHE_PATH = Join-Path $CacheRoot 'nuget-plugin-cache'
$env:TEMP = $TempRoot
$env:TMP = $TempRoot
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

$DotnetRoot = Join-Path $CacheRoot 'dotnet'
if (Test-Path (Join-Path $DotnetRoot 'dotnet.exe')) {
  $env:DOTNET_ROOT = $DotnetRoot
  $env:PATH = "$DotnetRoot;$env:PATH"
}

foreach ($dir in @($env:DOTNET_CLI_HOME, $env:NUGET_PACKAGES, $env:NUGET_HTTP_CACHE_PATH, $env:NUGET_PLUGIN_CACHE_PATH, $env:TEMP, $env:TMP)) {
  New-Item -ItemType Directory -Force -Path $dir | Out-Null
}
