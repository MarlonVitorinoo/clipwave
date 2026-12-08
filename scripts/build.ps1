# Builds the whole solution.
. "$PSScriptRoot/env.ps1"
dotnet build (Join-Path $RepoRoot 'Clipwave.sln') -c Debug
