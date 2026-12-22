# ADR 0002: MediaDevices for MTP, ATL.NET for tags

Status: accepted, 2026-12-22. Design log: Q7, Q8. Packages are added in the steps that use them (2 and 4).

## Context
The player is MTP-only. Tag editing must work on MP3 and WMA (the player's formats).
CPI allows permissive licences only without asking.

## Decision
- **MTP:** `MediaDevices` (MIT), a .NET wrapper over WPD. It is used only behind a TuneDeck interface
  (`IDeviceStorage`, defined in step 2) so that Core and tests never depend on it.
- **Tags:** `ATL.NET` / `z440.atl.core` (MIT). TagLib# was rejected: LGPL-2.1.
- Tag edits on files already on the player are a round trip: download to a temp folder, edit, upload,
  then delete the original only after the upload is verified (Q8).

Step 2 added `MediaDevices` 2.0.0 in its own project, `src/TuneDeck.Device`. The device is opened with
read access and read sharing only; every library or COM failure becomes a `DeviceException`.

## Consequences
- No custom COM interop to maintain.
- If `MediaDevices` stops being maintained, only the adapter behind `IDeviceStorage` changes.
- Before each package is added: confirm licence, maintenance and known vulnerabilities, and state them in the PR.
