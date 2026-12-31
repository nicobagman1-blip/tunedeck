# TuneDeck

A Windows desktop manager for Sony Walkman MP3 players that connect over MTP.
Add, delete, move and rename songs, fix their tags, and keep the player tidy, without Sony's software.

Built for the NWZ-B172F. Other MTP Walkmans that carry a `capability_00.xml` should work but are untested.
TuneDeck is not affiliated with Sony. "Walkman" is a trademark of Sony Group Corporation.

> **Status:** v1.0.0. Next: converting other formats to MP3 with ffmpeg, then playlists, backup and a
> duplicate finder ([design log](docs/design-log.md) Q5, Q10).

## What it does

Plug in the player; TuneDeck finds it and shows its **Music**, **Audiobooks** and **Recordings** folders.

- **Add** songs by dragging them from Explorer onto a folder, or with "Add files…". "Add with tags…" lets you
  fix the tags first; the files on the PC are never changed. Formats the player can't play and folders deeper
  than it reads are refused before anything is copied.
- **Rename** (F2), **move**, **delete** (Delete key) and **new folder**. Deleted files go to a trash on the PC
  for 30 days; restore them from the Trash tab.
- **Tags:** select a song to change its title, artist, album and track number; select a folder to set artist
  and album for every song in it (Music and Audiobooks).
- **Tidy up** (Music): previews removing "(Official Video)" and similar from names and tags, and arranging
  songs into `Artist\Album\NN - Title`. Only the ticked changes are applied; nothing is overwritten.
- **Export to PC** (Recordings): copies recordings to a folder on the PC; the player is only read.
- **Device** page: storage, formats, folder limit, and a list of files the player can't play or won't find.
- Every change runs through a queue with progress and Stop. Unplugging mid-way never leaves half a song on
  the player; unfinished copies are removed on the next connect.

## TuneDeck Player: the library on a PC and phone

[`player/`](player/index.html) is a second, separate part: a web page that works like the player itself, with a small
display, BACK/HOME, ZAP/BASS, a shuttle and volume keys. It plays the library copied from the player, offline.

- **On a PC:** run `TuneDeck-Player-Setup.exe`, start **TuneDeck Player**, choose "Add a folder…" and pick the copied
  folder. It needs no admin rights and opens in its own Edge or Chrome window. Opening `player/index.html` works too.
- **On a phone:** the page must be served over HTTPS, for example with GitHub Pages. Copy the folder to the phone,
  open the page, use the browser's "Add to Home screen", then "Add a folder…".
- Music, audiobooks and voice recordings go to their own lists. Audiobooks and recordings continue where you stopped.
- Short press ZAP for 15-second clips of each song; hold it for bass boost. Hold BACK for Home.
- Settings hold the play mode, four colour schemes, and light or dark.
- To build the installer: `makensis player/installer/player.nsi` ([NSIS](https://nsis.sourceforge.io/) 3). It is not
  signed, so Windows may warn the first time. Uninstall from Windows Settings; it asks before removing the songs.
- Songs are copied into the browser's own storage on that device and are never sent anywhere. When the player is used as
  a page in the everyday browser, clearing its data removes them. WMA files are skipped, as browsers can't play them.

## Why

The player has no drive letter (MTP only), plays only MP3 and WMA, and has a folder depth limit.
Explorer can copy files to it but can't fix tags, enforce the limits or undo a delete.
TuneDeck does those, and keeps a local trash so deletes can be undone.

## Requirements

- Windows 10 or 11
- To build: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`winget install Microsoft.DotNet.SDK.10`)

## Run

Installed (see Install): start **TuneDeck** from the Start menu. From source:

```powershell
dotnet run --project src/TuneDeck.App
```

## Test

```powershell
dotnet test --solution TuneDeck.slnx
```

The player's tests need only [Node](https://nodejs.org/): `node --test player/tests/*.test.js`

The full check that CI runs:

```powershell
dotnet restore TuneDeck.slnx --locked-mode
dotnet format TuneDeck.slnx --verify-no-changes --no-restore
dotnet build TuneDeck.slnx -c Release --no-restore
dotnet test --solution TuneDeck.slnx -c Release --no-build
```

The real-player tests skip unless asked for. To run them, plug in the Walkman, quit TuneDeck, then:

```powershell
$env:TUNEDECK_PLAYER_TESTS = "1"; dotnet test --project tests/TuneDeck.Player.Tests -c Release
```

They take about half a minute, write only to `TD-…` test folders made for the run (two in Music, one in
Audiobooks), remove them, and fail if anything else in Music, Audiobooks or Recordings changed. The export
test copies one existing recording to a temporary PC folder; the player is only read.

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
App data lives in `%LOCALAPPDATA%\TuneDeck`: `Trash\` holds deleted songs for 30 days (restore them
from the Trash tab), `Staging\` holds copies briefly during moves, tag edits and tidy-ups. If something goes wrong, the details are in
`%LOCALAPPDATA%\TuneDeck\logs\` (one file per day).

## Project layout

| Path | What |
|---|---|
| `src/TuneDeck.Core` | Domain logic and the device interfaces, no UI or device library |
| `src/TuneDeck.Device` | Adapter over MediaDevices (MTP); the only project that references it |
| `src/TuneDeck.Tags` | Adapter over ATL.NET (tags); the only project that references it |
| `src/TuneDeck.App` | WPF app |
| `player` | TuneDeck Player, a web page without a build step or packages |
| `tests/TuneDeck.Core.Tests` | Unit tests for Core, against a fake player |
| `tests/TuneDeck.Device.Tests` | Tests of the adapter's own logic (no device needed) |
| `tests/TuneDeck.Tags.Tests` | Tag adapter tests on MP3 and WMA files built in the tests |
| `tests/TuneDeck.App.Tests` | The app's view models end to end, over the fake player |
| `tests/TuneDeck.Player.Tests` | Opt-in tests against the real player (see Test) |
| `tests/TuneDeck.TestSupport` | Fake player, fake tag files and test audio shared by the tests |
| `docs/design-log.md` | Design decisions (Q1-Q22) |
| `docs/adr/` | Architecture decision records |
| `docs/threat-model.md` | Threat model |

## Licence

[MIT](LICENSE). Third-party packages and their licences: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
