# Security policy

## Reporting a problem

Please report security problems privately through GitHub:
**Security** tab, then **Report a vulnerability**. Don't open a public issue.

Include what you found, how to reproduce it, and which version or commit you used.
Expect a first answer within a week. This is a one-person hobby project, so fixes go to the latest version only.

## Scope

TuneDeck is a local Windows app with no network access. The main risks are untrusted file names,
tags and device files, and data loss on the player. See [docs/threat-model.md](docs/threat-model.md).
