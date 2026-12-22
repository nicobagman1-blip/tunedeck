# Threat model

TuneDeck is a local, single-user Windows app with no network access, no accounts and no money.
It does handle untrusted input (files and metadata from the device and from the PC) and it deletes data,
so these are the cases worth designing against. Reviewed 2026-12-22, before any device code exists.

## Assets
- The music, audiobooks and recordings on the player.
- The player itself (its system files).
- The user's PC files outside what they choose to transfer.

## Entry points and threats

| # | Entry point | Threat | Mitigation | OWASP 2025 |
|---|---|---|---|---|
| T1 | Device file names when downloading (trash, tag round trip, recording export) | A name like `..\..\x` writes outside the target folder (path traversal) | Build local paths from a sanitised file name only; reject `..`, rooted paths and invalid characters; check the final path stays inside the target folder | A01, A05 |
| T2 | `capability_00.xml` | XXE or entity-expansion attack from a crafted file | `XmlReader` with `DtdProcessing.Prohibit`, `XmlResolver = null`, size limit; fall back to defaults on any error (ADR 0005) | A05, A08 |
| T3 | Tags in audio files | Oversized or malformed tags crash the app or exhaust memory | Parse with ATL.NET inside error handling; cap field lengths shown and written | A10 |
| T4 | Delete, move, rename | A bug or a mis-click destroys data that cannot be recovered over MTP | Local trash before every delete (ADR 0004); protected list for system files; confirmations | A06 |
| T5 | Unplug mid-operation | Partial files, a half-applied rename set | Temporary names during upload; queue stops and reports; cleanup on reconnect (ADR 0004) | A10 |
| T6 | Logs | Leaking personal data | Log operations and errors only, not file contents or PC paths outside the transfer | A09 |
| T7 | Dependencies and CI | Compromised package or Action | Few packages, lockfiles, locked restore, Dependabot, Actions pinned to SHAs, `contents: read` | A03 |
| T8 | ffmpeg (post-v1) | Running an untrusted or replaced binary | Run by explicit path chosen by the user, arguments as a list, never a shell string | A05, A08 |

## Out of scope
- Malware already running as the user: it can change the player without TuneDeck.
- Physical access to the player.
