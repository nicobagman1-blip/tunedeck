# Threat model

TuneDeck is a local, single-user Windows app with no network access, no accounts and no money.
It does handle untrusted input (files and metadata from the device and from the PC) and it deletes data,
so these are the cases worth designing against. Reviewed 2026-12-22, before any device code exists;
mitigations for T1, T4 and T5 implemented and reviewed in step 3 (see the status notes below the table).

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

## Status (step 3)
- **T1:** local paths in the trash and staging are built by `LocalPaths` from sanitised names only;
  traversal names are rejected and the final path is checked to stay directly inside its folder. Trash
  records read back from disk are validated like any other input. Tests: `LocalPathsTests`, `TrashStoreTests`.
- **T4:** every delete goes through the trash with a size check first; delete, move and rename ask for
  confirmation; protected files and the content folders themselves are refused by `TransferRules`.
- **T5:** uploads use `~tdpart~` names and are size-checked before the rename; leftovers are removed on
  connect; the queue stops on failure and reports done, failed and not started. Checked on the real
  player by unplugging mid-copy (ADR 0006).
- **T6:** queue and trash log device paths and file names only, never full PC paths.

## Status (step 4)
- **T3:** tags are parsed only on staging copies of files up to 200 MB, inside error handling; any library
  error is a refusal with a fixed message. Text fields are cleaned and capped at 250 characters, track
  numbers at 1-999, when shown and when written. Tests: `AtlTagFilesTests` (malformed and oversized
  fixtures), `TagRulesTests`, `PlayerOperationsTagTests` (ADR 0007).
- **T4:** an on-device tag edit replaces the song only after the new copy is verified and the old one is in
  the trash; each failure step is tested against the fake player.
- **T6:** tag contents are never logged; `TagException` messages are fixed texts. Tests check the log after
  an edit and that library errors don't carry tag text.
- **T7:** ATL.NET 8.1.0 (MIT) and its dependency Ude.NetStandard 1.2.0 (MPL-1.1, archived, no known
  vulnerabilities) are pinned by the lockfiles; CI's vulnerable-package check covers both.

## Status (step 5)
- **T1:** names built from tags go through `SongNames.SafeSegment`: characters FAT forbids, separators and
  control characters are replaced or dropped, "." and ".." come out empty (the song then stays), and lengths
  are capped. Every change passes `TidyPlanner.CheckChange` (inside the Music tab, valid name, depth limit)
  when planned, queued and run. Tests: `SongNamesTests`, `TidyPlannerTests` (traversal in tags).
- **T4:** nothing is written before the preview is confirmed; nothing is overwritten (clash: number or skip);
  each song stays playable or in the trash if the player is unplugged at any step (ADR 0008).
  Tests: `PlayerOperationsTidyTests` (unplug at every write and mid-read).
- **T6:** tidy-ups log device paths only; titles that are not part of a path never reach the log.

## Status (step 6)
- **T1:** exports build PC paths with `ExportPaths`: every device folder and file name goes through
  `LocalPaths.SanitizeName` (traversal names rejected, forbidden characters replaced, reserved names
  prefixed), each step must be directly inside the one before, so the file stays inside the chosen folder.
  The chosen folder must be a full, existing path. Files are created with `CreateNew`: a taken name gets a
  number, nothing on the PC is overwritten, and a failed or short copy removes only the file it created.
  `DeviceDownload` no longer deletes a local file it did not create. Tests: `ExportPathsTests`,
  `PlayerOperationsExportTests` (clash, unplug mid-copy, short copy, traversal names).
- **T4:** export opens no write scope on the player; tests check the fake records no writes.
- **T6:** exports log the device path and the PC file name only; PC write errors are logged by type, since
  their messages hold PC paths.

## TuneDeck Player (Q22, ADR 0011)
- **T3:** tags and WAV headers are parsed with every length checked against the data read, text capped at 250
  characters, tags at 16 MB; damaged input gives an empty field or a file that is skipped. Tag text reaches the
  page only as text, never as HTML. Tests: `player/tests/library.test.js`.
- **Privacy:** songs stay in the browser's storage on the device. The page's content security policy allows
  loading only from its own origin, and there are no third-party scripts, fonts or packages (T7).

## Out of scope
- Malware already running as the user: it can change the player without TuneDeck.
- Physical access to the player.
