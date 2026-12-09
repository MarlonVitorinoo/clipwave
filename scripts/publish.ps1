# Publishes a self-contained win-x64 build and packages it for a GitHub release.
# Output: dist/clipwave-win-x64-<versao>.zip + .sha256
param([string]$Version = "")

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\env.ps1"

$RepoRoot = Split-Path -Parent $PSScriptRoot
$AppProject = Join-Path $RepoRoot 'src\Clipwave.App\Clipwave.App.csproj'
$Dist = Join-Path $RepoRoot 'dist'

if (-not $Version) {
    [xml]$project = Get-Content $AppProject
    $Version = ($project.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
}

if (-not $Version) {
    throw 'Sem versão: defina <Version> em Clipwave.App.csproj ou passe -Version 0.3.0.'
}

$PublishDir = Join-Path $Dist 'win-x64'
if (Test-Path $Dist) {
    Remove-Item $Dist -Recurse -Force
}

New-Item -ItemType Directory -Force $PublishDir | Out-Null

Write-Host "Publicando Clipwave $Version (self-contained win-x64)…" -ForegroundColor Cyan
dotnet publish $AppProject -c Release -r win-x64 --self-contained true -p:Version=$Version -o $PublishDir
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish falhou (exit $LASTEXITCODE)."
}

$ZipName = "clipwave-win-x64-$Version.zip"
$ZipPath = Join-Path $Dist $ZipName
Compress-Archive -Path (Join-Path $PublishDir '*') -DestinationPath $ZipPath -CompressionLevel Optimal

$Hash = (Get-FileHash $ZipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$HashPath = "$ZipPath.sha256"
"$Hash  $ZipName" | Set-Content -Path $HashPath -Encoding Ascii

$SizeMb = [math]::Round((Get-Item $ZipPath).Length / 1MB, 1)

Write-Host ""
Write-Host "Pacote pronto ($SizeMb MB):" -ForegroundColor Green
Write-Host "  $ZipPath"
Write-Host "  $HashPath"
Write-Host ""
Write-Host "Publique no GitHub (repositório público):"
Write-Host "  1. git tag v$Version && git push origin v$Version"
Write-Host "  2. gh release create v$Version `"$ZipPath`" `"$HashPath`" --title `"Clipwave $Version`" --generate-notes"
Write-Host "     (sem gh: crie a release no site, tag v$Version, anexe o zip e o .sha256)"
Write-Host ""
Write-Host "Feed do app: https://api.github.com/repos/<dono>/<repo>"
