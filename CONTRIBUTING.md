# Contributing to Clipwave

Thanks for helping! Clipwave is an open-source project and contributions of code, docs, design and bug reports are welcome.

## Setup

Requirements: Windows 10/11 and the .NET 8 SDK (WPF workload ships with it).

```powershell
./scripts/dev.ps1     # sets up caches/TEMP and runs the app
./scripts/build.ps1   # dotnet build
./scripts/test.ps1    # dotnet test
```

The scripts in `scripts/` pin every cache and temp directory outside the system drive (see `scripts/env.ps1`).

## Before you open a PR

1. `./scripts/build.ps1` passes with no warnings.
2. `./scripts/test.ps1` passes.
3. The change is focused: one feature or fix per PR.

## Code style

- C# 12, nullable enabled, file-scoped namespaces.
- Keep the existing structure: UI and shell concerns in `Clipwave.App` (WPF/MVVM), domain and storage in `Clipwave.Core` (no WPF types).
- UI text in Portuguese (pt-BR) unless the file is developer docs.
- Commits in Conventional Commits style (`feat:`, `fix:`, `docs:`, `chore:`).

## Reporting bugs

Open an issue with: what you did, what you expected, what happened, your Windows version and a log from `D:\Clipwave\logs` if available.

## Security

Do not open a public issue for vulnerabilities. See [SECURITY.md](SECURITY.md).
