# ADR 0006: Write access per change, moves as copy-verify-delete, temporary upload names

Status: accepted, 2026-12-22. Design log: Q8, Q11, Q13. Implemented in step 3. Builds on ADR 0004.

## Context
Step 3 is the first that changes the player. Probing the real NWZ-B172F through MediaDevices 2.0 showed:
create folder, upload, rename (also case-only) and delete work; uploading over an existing name and
deleting a non-empty folder fail; the player accepts any extension (a `.flac` uploads without error);
sizes listed after an upload match the PC file. MediaDevices has no move operation. Unplugged
mid-upload, the player discarded the unfinished object itself; the library then reported the failure
as an `AggregateException` around a `MediaDeviceException`.

## Decision
- **Least privilege (SWEBOK KA 13, OWASP A06):** the adapter connects read-only. `IDeviceStorage.AllowWrites()`
  reconnects with write access for one change and back to read-only afterwards (about 8 ms each way);
  write calls outside that scope throw.
- **One gate for every change:** `TransferRules` checks area, protected files, names, format and depth
  before anything happens; `PlayerOperations` checks again against the live player, then acts. Formats
  are refused in the app because the player itself refuses nothing (Q10).
- **Uploads** go to `~tdpart~<name>` (the prefix keeps the extension), the size the player reports is
  compared with the PC file, and only then is the file renamed. Such files are hidden from the tree and
  deleted on the next connect, in case another player keeps them (T5).
- **Moves** are copy to a local staging folder, upload with the steps above, then delete the original.
  The original is deleted only after the copy at the target is verified.
- **Queue:** one change at a time on a background thread, each holding the connection's lock. A refusal
  skips one item; a device failure or unexpected error stops the queue, the rest is marked not started,
  and nothing is retried (ADR 0004).
- **Failure classification:** the adapter treats an `AggregateException` as a device failure only when
  everything inside it is one, so an unplug reads as an unplug and a bug still reads as a bug.

## Consequences
- A move costs a full copy and needs local disk space for one file at a time; a failed move leaves the
  original in place (at worst a duplicate, never a loss).
- The depth limit counts folder levels inside a content folder (files in `\MUSIC\` are level 0), as the
  Device page states. Audiobooks use the same limit; Recordings accept no new files.
- `TuneDeck.Device.Tests` tests the adapter's own logic without opening a device.
