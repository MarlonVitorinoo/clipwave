# Runs the app in development mode (Windows, native WPF).
. "$PSScriptRoot/env.ps1"
dotnet run --project (Join-Path $RepoRoot 'src\Clipwave.App')
