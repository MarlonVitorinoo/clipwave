# Security Policy

## Supported versions

Clipwave is in early development. Only the latest release and the `main` branch receive fixes.

## Reporting a vulnerability

Please do not open a public issue. Report privately through GitHub Security Advisories ("Report a vulnerability" on the repository's Security tab), handled by the maintainer Marlon Vitorino (JapaFlow Studio), with:

- affected version or commit,
- steps to reproduce,
- impact,
- any proof-of-concept file.

You can expect an acknowledgement within a few days and a public disclosure coordinated with you after a fix is available.

## Scope

Relevant areas: the WPF shell and MVVM boundaries, the local event API (port 47100), file handling of clips and thumbnails, and installer integrity. Out of scope: vulnerabilities that require an already-compromised machine, or issues in third-party dependencies that have no impact on Clipwave (report those upstream).

## Good practices for users

- Keep Windows and Clipwave updated.
- The event API listens on localhost only; do not expose it to the network.
- Treat clip files from other people as untrusted media.
