# Contributing to Clipwave

Thanks for helping! Clipwave is an open-source project and contributions of code, docs, design and bug reports are welcome.

## Setup

Requirements: Windows, Node.js 20+ and npm.

```powershell
npm install
npm run dev
```

If your npm/Electron caches must stay off a specific drive, use the helper scripts in `scripts/` (they set cache and TEMP env vars before calling npm).

## Before you open a PR

1. `npm run typecheck` passes.
2. `npm test` passes.
3. `npm run build` passes.
4. The change is focused: one feature or fix per PR.

## Code style

- TypeScript strict, no `any` unless justified.
- Keep the existing structure: main/preload/renderer/shared boundaries.
- UI text in Portuguese (pt-BR) unless the file is developer docs.
- Commits in Conventional Commits style (`feat:`, `fix:`, `docs:`, `chore:`).

## Reporting bugs

Open an issue with: what you did, what you expected, what happened, your Windows version and a log from `D:\Clipwave\logs` if available.

## Security

Do not open a public issue for vulnerabilities. See [SECURITY.md](SECURITY.md).
