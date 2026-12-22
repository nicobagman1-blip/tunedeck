# ADR 0010: Exporting recordings to the PC

Status: accepted, 2026-12-22. Design log: Q12, Q20. Builds on ADR 0004, 0006. Threat model: T1, T6.

## Context
Q12 gives the Recordings tab two actions: export to the PC and delete. Export is the first path that writes
files the user keeps on the PC, under names that come from the player. A crafted or odd name must not write
outside the chosen folder (T1), and an export must never replace a file the user already has there.

## Decision
- **Read-only on the player (least privilege):** `PlayerOperations.Export` opens no write scope. Delete stays
  a separate action through the trash (ADR 0004).
- **Safe PC paths (SWEBOK KA 13, validate input; OWASP A01/A05):** `ExportPaths` builds the target from the
  chosen folder plus each device folder name, sanitised by `LocalPaths`; every step must be directly inside
  the one before. Checked when planned and again when the item runs.
- **Never overwrite (KA 3, error handling designed up front):** the file is created with `CreateNew`; when the
  name is taken by a file or folder, " (2)" to " (99)" are tried, then the file is refused. A race with another
  program cannot replace a file, because creation itself fails.
- **Verified copies (A10):** the copy's size must match what the player reports; on any failure, including an
  unplug mid-copy, only the file the export created is removed. PC write errors are refusals with a fixed text
  and the queue goes on; device errors stop the queue as elsewhere.
- **One queue item per file:** a folder export lists its files from the snapshot, so one failure skips one file.

## Consequences
- A second export of the same recordings gives numbered copies rather than skipping; the user tidies those.
- Free space on the PC drive is checked when it can be read; on a network folder the copy fails cleanly instead.
- Export is offered only in Recordings; songs and audiobooks are already on the PC in most cases.
