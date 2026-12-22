# ADR 0004: Local trash for deletes, and failure handling

Status: accepted, 2026-12-22. Design log: Q11, Q12. Implemented in step 3.

## Context
MTP has no recycle bin: a delete on the device is permanent. The player can be unplugged at any time,
including in the middle of a copy. Sony system files in the device root must never change.

## Decision
**What can fail, and how it is handled:**

| Failure | Reported as | Recovery |
|---|---|---|
| Delete | (not a failure) | The file is first copied to `%LOCALAPPDATA%\TuneDeck\Trash\<date>\`, kept 30 days, restorable. The device copy is deleted only after the local copy is verified (size match). |
| Unplug during the queue | Queue stops; a summary lists done, failed and not started | Nothing is retried automatically. On the next connect, partial files left by the app are removed. |
| Upload of a file the player cannot play | Refused before the copy, with the reason | None needed. |
| Path deeper than the device allows | Refused before the copy | None needed. |
| Any operation on a protected system file | Refused; never shown in the UI | None needed. |
| Unexpected error | Generic message to the user; details to the log | The operation stops; the device is re-read. |

- Uploads go to a temporary name first and are renamed when complete, so a partial file is recognisable.
  How writes, moves and temporary names work in detail: ADR 0006.
- Logs go to `%LOCALAPPDATA%\TuneDeck\logs\`. They hold paths and error details, never tag contents
  beyond file names, and nothing from the user's PC outside the files being transferred.

## Consequences
- Every delete is undoable for 30 days, at the cost of local disk (at most the player's 2 GB).
- Operations fail closed: anything not known to be safe is refused.
- The trash and the cleanup of partial files each need tests with the fake device.
