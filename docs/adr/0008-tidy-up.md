# ADR 0008: Tidy-up planned from one scan, applied one song at a time in one pass

Status: accepted, 2026-12-22. Design log: Q9, Q17, Q18. Implemented in step 5. Builds on ADR 0004, 0006, 0007.

## Context
Auto-arrange and clean-up (Q9) can touch every song on the player. A song may need new tags, a new folder
and a new name at once; doing those as a tag edit, then a move, then a rename would copy it over USB three
times. MTP can't move or edit in place, and the player may be unplugged at any moment (T4, T5).

## Decision
- **Separation (SWEBOK KA 2):** `Core/Arrange` holds pure logic: `SongNames` (noise, parsing, safe names),
  `TidyPlanner` (the plan and `CheckChange`, the one gate for every change), `TidyScan` (reading tags) and
  `TidyPreview` (ticks, emptied folders). The App window only binds to them; the queue applies the result.
- **Plan without reading twice:** the scan reads each song's tags once; the planner works on that scan and the
  tree snapshot, so the preview never writes and can be re-planned when the options change.
- **Never overwrite, never depend on order:** every existing name, including the song's own, counts as taken;
  clashes get a number or the song stays. Each change is checked when planned, when queued and when run.
- **One pass per song (`PlayerOperations.Tidy`):** a rename alone is done in place. Otherwise: copy to staging,
  write the changed tag fields, upload under `~tdpart~<name>` into the target folder (created if needed), verify
  the size, then:
  - new name differs from the old: rename the upload to its name, then remove the old copy (to the trash if its
    tags changed, else deleted, as in a move, since a verified identical copy exists);
  - same folder and name: old copy to the trash first, then rename the upload (ADR 0007 order).

  | Fails at | What is left |
  |---|---|
  | Checks, tag write | Nothing changed |
  | Download, upload or its check | Song unchanged; partial upload removed now or on next connect |
  | Rename of the upload (new name) | Song unchanged; upload removed on next connect |
  | Removing the old copy (new name) | Both copies, the new one complete: a duplicate, never a loss |
  | Trash or rename (same name) | As in ADR 0007: song unchanged, or in the trash |

- **Empty folders** are removed last, only if they hold no file when their turn comes (`RemoveEmptyFolder`).

## Consequences
- A song with new tags costs a download, an upload and a second download into the trash; a pure move costs a
  download and an upload; a rename costs nothing but the rename.
- A swap of two names, or a song whose wanted name is held by a song that is itself moving, gets a numbered
  name instead; the preview shows it and the user can untick it.
- The scan of a full player takes minutes (about 128 songs of a few MB each over USB 2); it can be stopped.
