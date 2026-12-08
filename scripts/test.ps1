# Runs the xUnit test suite.
. "$PSScriptRoot/env.ps1"
dotnet test (Join-Path $RepoRoot 'Clipwave.sln') -c Debug
