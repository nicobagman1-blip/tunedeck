# TuneDeck

A Windows desktop manager for Sony Walkman MP3 players that connect over MTP.
Add, delete, move and rename songs, fix their tags, and keep the player tidy, without Sony's software.

Built for the NWZ-B172F. Other MTP Walkmans that carry a `capability_00.xml` should work but are untested.
TuneDeck is not affiliated with Sony. "Walkman" is a trademark of Sony Group Corporation.

> **Status:** early development. TuneDeck finds the player and shows what is on it (read-only);
> adding, deleting and moving songs come next.
> See the build plan in [docs/design-log.md](docs/design-log.md) (Q16).

## Why

The player has no drive letter (MTP only), plays only MP3 and WMA, and has a folder depth limit.
Explorer can copy files to it but can't fix tags, enforce the limits or undo a delete.
TuneDeck does those, and keeps a local trash so deletes can be undone.

## Requirements

- Windows 10 or 11
- To build: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`winget install Microsoft.DotNet.SDK.10`)

## Run from source

```powershell
dotnet run --project src/TuneDeck.App
```

## Test

```powershell
dotnet test --solution TuneDeck.slnx
```

The full check that CI runs:

```powershell
dotnet restore TuneDeck.slnx --locked-mode
dotnet format TuneDeck.slnx --verify-no-changes --no-restore
dotnet build TuneDeck.slnx -c Release --no-restore
dotnet test --solution TuneDeck.slnx -c Release --no-build
```

## Install

Quit TuneDeck if it is running, then from the repo root:

```powershell
.\install.ps1
```

This builds a self-contained `TuneDeck.exe` into `%LOCALAPPDATA%\Programs\TuneDeck` and adds a
Start menu shortcut. No admin rights needed.

**Update:** `git pull`, then run `.\install.ps1` again.
**Roll back:** `git checkout <earlier tag>`, run `.\install.ps1`, then `git switch main`.
**Uninstall:** delete `%LOCALAPPDATA%\Programs\TuneDeck` and the TuneDeck Start menu shortcut.
App data (trash, logs) lives in `%LOCALAPPDATA%\TuneDeck`. If something goes wrong, the details are in
`%LOCALAPPDATA%\TuneDeck\logs\` (one file per day).

## Project layout

| Path | What |
|---|---|
| `src/TuneDeck.Core` | Domain logic and the device interfaces, no UI or device library |
| `src/TuneDeck.Device` | Adapter over MediaDevices (MTP); the only project that references it |
| `src/TuneDeck.App` | WPF app |
| `tests/TuneDeck.Core.Tests` | Unit tests |
| `docs/design-log.md` | Design decisions (Q1-Q16) |
| `docs/adr/` | Architecture decision records |
| `docs/threat-model.md` | Threat model |

## Licence

[MIT](LICENSE)
