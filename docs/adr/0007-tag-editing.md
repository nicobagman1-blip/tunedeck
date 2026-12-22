# ADR 0007: Tag editing on staging copies, and the on-device round trip

Status: accepted, 2026-12-22. Design log: Q8, Q10, Q17. Implemented in step 4. Builds on ADR 0002, 0004, 0006.

## Context
MTP can't change a file in place, so a tag edit on the player means replacing the song. Tags come from
files of unknown origin and may be malformed or huge (threat model T3). The PC files the user adds from
must never change. Logs must not hold tag contents (T6).

## Decision
- **Separation (SWEBOK KA 2):** Core defines `SongTags`, `TagEdit`, `TagRules` and `ITagFiles`.
  `src/TuneDeck.Tags` holds `AtlTagFiles`, the only code that uses ATL.NET (checked by `ArchitectureTests`).
  Core tests use a fake that keeps tags in the file's first line, so an edit really changes uploaded bytes.
- **Staging copies only:** every read and write happens on a copy in a fresh `StagingFolder`
  (`%LOCALAPPDATA%\TuneDeck\Staging\<guid>\`), deleted afterwards; folders older than a day are left over
  from a crash and removed at start. The adapter opens files it reads with read access only.
- **On-device round trip (Q8), in this order:** check the rules; copy the song to staging and verify its
  size; read, apply the edit, write; upload under `~tdpart~<name>` and verify the size; move the old copy
  to the trash (ADR 0004); rename the upload to the song's name. Unchanged tags skip everything after the read.

  | Fails at | What is left | Reported as |
  |---|---|---|
  | Rules, size cap, unreadable tags, tag write | Nothing changed on the player | Refused, with the reason |
  | Download to staging | Song unchanged | Device failure; queue stops |
  | Upload or its size check | Song unchanged; partial upload removed now or on next connect | Device failure |
  | Copy to the trash | Song unchanged; complete upload removed on next connect | Device failure |
  | Delete of the old copy | Song unchanged and a copy in the trash | Device failure |
  | Rename | Old song in the trash (restorable); upload removed on next connect | Device failure |

- **Untrusted tags (OWASP A10, T3):** files over 200 MB are not parsed; every library error becomes a
  `TagException` with a fixed message (the library's own text is dropped, since it may quote tags);
  title, artist and album are cleaned of control characters and capped at 250 characters, and track
  numbers kept only from 1 to 999, both when shown and when written.
- **Compatibility:** MP3 tags are written as ID3v2.3, which older players read more reliably than ID3v2.4.
  ATL.NET rewrites the four fields and keeps the other tags.
- **Scope:** Music tab, MP3 and WMA only (Q10); one song, or artist and album for a folder's songs, one
  queue item each so a damaged file only skips itself.

## Consequences
- An on-device edit costs a download, an upload and a second download into the trash, and puts the old
  copy in the trash for 30 days (disk on the PC, at most the player's size).
- Unplugging at the rename leaves the song only in the trash; the user restores it from the Trash tab.
- If ATL.NET changes or is replaced, only `src/TuneDeck.Tags` and its tests change.
