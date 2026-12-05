# Security Policy

## Supported versions

Only the latest release (**0.1**) receives security fixes.

| Version | Supported |
| ------- | --------- |
| 0.1     | ✅        |
| < 0.1   | ❌        |

## Reporting a vulnerability

Please **do not** open a public issue for security problems.

Report vulnerabilities privately via GitHub's
[private vulnerability reporting](https://github.com/jmicaux/headsetpilot/security/advisories/new)
— on the repository, go to **Security → Advisories → Report a vulnerability**. This keeps the
report private and notifies the maintainer directly (no public issue).

Include:
- a description of the issue and its impact,
- steps to reproduce (or a proof of concept),
- the affected version, Windows version and device model.

Mask Bluetooth addresses and device names before attaching a log.

You can expect an acknowledgement within a few days. Once a fix is available, a new
release will be published and the advisory disclosed.

## Scope

This app talks to a paired Bluetooth device and stores its settings locally. It makes no
network requests, uses no credentials and collects no personal data. Vulnerabilities in the
device firmware, in Windows or in the Bluetooth stack are out of scope.
