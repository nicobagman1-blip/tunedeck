# Design log

Decisions from the design grilling on 2026-12-22. Each entry: the decision, then why.
Look entries up by number (`grep -n "Q7" docs/design-log.md`). Significant ones also have an ADR.

## Facts about the target device

Sony Walkman NWZ-B172F, read from its `capability_00.xml` and over Windows Portable Devices:

- Connects over **MTP only** (`<Storage type="MTP">`). No drive letter.
- Plays **MP3 and WMA** only.
- Music lives under `\MUSIC\`, at most **6 folders deep**.
- Other content: `\AudioBooks\`, `\Record\FM\`, `\Record\Voice\`.
- Sony system files in the root: `Setup.exe`, `DevIcon.fil`, `DevLogo.fil`, `capability_00.xml`.
- 1.93 GB storage (1,931,083,776 bytes), which Windows shows as 1.79 GB because it counts 1 GB as 1024³ bytes. Settings (EQ, clock, radio) live in firmware and are not reachable from a PC.

## Decisions

**Q1 Device.** Target the NWZ-B172F, connected over MTP.
Why: it is the user's player; the facts above come from the device itself.

**Q2 Audience and platform.** For the owner, on Windows only. The repo is public.
Why: three platforms would triple testing for one user; MTP access is Windows-specific anyway.

**Q3 App model.** A device browser: the app shows what is on the player. No PC-side library, no sync.
Why: covers add, delete and move with far less state. Sync can be added later. See ADR 0003.

**Q4 Device settings.** A "Device" page: storage use, files the player cannot play, files too deep,
the capability file's contents. No firmware settings.
Why: firmware settings are not reachable over MTP on this model.

**Q5 v1 scope.** Add, delete, move and rename; tag editing; auto-arrange.
Later, in order: format conversion, playlists, backup, duplicate finder.
Why: tags and layout fix the existing messy files; the rest is not needed yet.

**Q6 Name and licence.** Repo `tunedeck`, public, MIT. "Walkman" is only a nickname.
Why: "Walkman" is a Sony trademark. Describing the app as a manager *for* Sony Walkman players is fine.

**Q7 Stack.** C# / .NET 10 + WPF. `MediaDevices` (MIT) for MTP, `ATL.NET` (MIT) for tags.
Why: the only option with a maintained MTP library under a permissive licence. TagLib# is LGPL. See ADR 0001, 0002.

**Q8 Tag editing.** Both on add and for songs already on the player. On-device edits are a round trip:
download, edit, upload the new copy, delete the old one.
Why: MTP cannot edit files in place, and the existing songs are the ones that need fixing.

**Q9 Auto-arrange.** `MUSIC\Artist\Album\NN - Title.mp3`; songs without an album go to `Artist\Singles\`.
A clean-up action strips video-site noise ("(Official Video)", "[Lyrics]") from names and fills
missing tags from the name. Every change is shown as a preview and applied only after confirmation.
Why: stays within the 6-level depth limit; the preview keeps renames safe.

**Q10 Unplayable formats.** v1 refuses files the player cannot play, with a clear message.
Conversion through ffmpeg (installed separately, not shipped) is the first feature after v1.
Why: keeps a large external dependency out of v1.

**Q11 Deletes and failures.** Before deleting, the app copies the file to a local trash folder kept
30 days and restorable. If the player is unplugged mid-queue: stop, report what was and was not done,
remove any half-copied file on the next connect. See ADR 0004.
Why: MTP has no recycle bin, so every delete would otherwise be permanent.

**Q12 Other content.** Three tabs: Music, Audiobooks, Recordings (export to PC and delete).
Sony system files are on a protected list: never shown, never modified.
Why: the player has these areas; touching system files could break it.

**Q13 Layout.** One pane: the player's folder tree, a queue panel for transfers.
Songs are added by dragging from Explorer or with "Add files". Follows the Windows light or dark theme.
Why: Explorer already browses the PC.

**Q14 Device support.** Read formats and depth from `capability_00.xml`; hard-code nothing.
If the file is missing: MP3 only, depth 6. Tested only on the NWZ-B172F. See ADR 0005.
Why: other MTP Walkmans then work at little extra cost.

**Q15 Install and releases.** `install.ps1` publishes a self-contained exe to
`%LOCALAPPDATA%\Programs\TuneDeck\` and adds a Start menu shortcut. No admin rights.
Roll back by checking out an earlier tag and running it again.
Releases are git tags plus CHANGELOG entries; binaries on GitHub Releases only when the owner decides.

**Q16 Build order.** One step per session:
1. Scaffold: solution, CI, ADRs, docs
2. Connect and browse, read-only; Device page with storage and capability file
3. Add, delete (to trash), move, rename; transfer queue; unplug handling
4. Tag editing, on add and on device
5. Auto-arrange and clean-up, with preview
6. Audiobooks and Recordings tabs; Device page warnings
7. Polish and v1.0.0

The device is reached through an interface with a fake for unit tests (CI has no Walkman).
Each step that touches the device also has a manual checklist run against the real player (replaced by
automated checks in Q19).
Why: read-only until step 3, so nothing on the player can be harmed while the basics are built.

**Q17 Tag editing details** (step 4, decided 2026-12-22).
- Fields: title, artist, album, track number. Other tags in a file are kept as they are.
- A song's tags are read only when it is selected (one download of a few MB), not for every song on connect.
- One edit covers the selected song, or artist and album for every MP3/WMA directly in the selected folder;
  no multi-select in the tree. On add, "Add with tags…" lists the chosen files in one editable table;
  drag-and-drop and "Add files" stay as they are.
- Tags are edited in the Music tab only; Audiobooks and Recordings come in step 6.
- ATL.NET's dependency Ude.NetStandard (MPL-1.1/GPL-2.0/LGPL-2.1, archived) is accepted under MPL-1.1.
Why: the four fields drive auto-arrange (Q9); reading every song on connect would cost minutes of USB
traffic each time; a folder edit covers the common "fix an album" case without custom tree selection.
See ADR 0007.

**Q18 Tidy-up details** (step 5, decided 2026-12-22, within Q9).
- One "Tidy up…" window for the selected Music folder or the whole tab, with two ticks: clean-up and arrange.
  Changing a tick plans again from the same scan.
- The window reads every song's tags when it opens (one song at a time, cancellable), never on connect (Q17).
- Clean-up also strips noise from title tags that are set, and fills an empty track number from a leading
  "01 - " in the name. Tags that are set are otherwise kept; only the fields that change are written.
- A song's current name and every name on the player count as taken, so a clash gets "Name (2)" up to 99,
  else the song stays; no change depends on another one happening first.
- Folder names are capped at 64 characters, file names at 100; characters FAT forbids are replaced or dropped.
- Folders the ticked changes empty are offered (ticked) for removal, after the songs; empty folders that were
  already empty are not touched.
Why: one scan serves both actions and the preview; counting current names as taken trades a few numbered
names for never relying on order, which keeps every failure safe (ADR 0008).

**Q19 Automated checks instead of manual ones** (decided 2026-12-22, replaces Q16's per-step checklist).
- Real-player tests (`tests/TuneDeck.Player.Tests`) do what the checklist did: connect, add, edit tags, tidy up,
  never overwrite, stop part-way. They run only with `TUNEDECK_PLAYER_TESTS=1` and a Sony player plugged in,
  and skip everywhere else (CI has no Walkman). Each step that touches the device runs them before its PR.
- They write only to two folders named for the run, which must not exist beforehand; both are removed
  afterwards (to a temporary trash), and the rest of the Music folder must be exactly as it was. Songs are
  silent MP3s built in the test, so no one's music is copied.
- View-model tests (`tests/TuneDeck.App.Tests`) drive the main window's logic over the fake player on a
  one-thread UI context: connect, tag panel, Tidy up from scan to applied, unplug mid-run.
- A person checks only what a test can't: a physical unplug mid-run and the names on the player's own screen,
  once, before v1.0.0 (step 7). Real-window UI tests (FlaUI) are added only if layout bugs keep slipping through.
Why: the checklist needed the user at the PC and the screen taken over; the fake already covers every unplug
point, and the real-player run showed the same behaviour as the fake (ADR 0009).

**Q20 Audiobooks, Recordings and Device warnings** (step 6, decided 2026-12-22, within Q4, Q12, Q17).
- Recordings: "Export to PC…" copies the selected recording or folder, or the whole tab when nothing is
  selected, to a folder picked on the PC. A folder keeps its name and subfolders inside the picked folder;
  existing PC folders are reused. A taken file name gets " (2)" up to 99, else that file is refused. Export only
  reads the player and never deletes; delete stays a separate action. Export is offered in Recordings only.
- Audiobooks: the tag panel and "Add with tags…" as in Music, same four fields; Tidy up stays Music-only (Q9).
- Device warnings come from the snapshot read on connect (no extra USB reads): a file whose extension is not
  in the capability's formats, or that lies more folder levels deep than the capability's limit, in every
  tab; one row per file with all its reasons. "Show" switches to the tab and selects the entry.
Why: recordings are made on the player, so copying them off is the useful action; the snapshot already holds
every name and depth, so warnings cost nothing; the same limit applies wherever `TransferRules` applies it.
See ADR 0010.

**Q22 TuneDeck Player** (decided 2026-12-31, widens Q2 and Q3).
- The owner wants TuneDeck to also act as the player, so the library can be used on the PC and the phone.
- One web page in `player/` for both; the WPF app stays the manager of the real player. See ADR 0011.
- It has the NWZ-B172F's keys (BACK/HOME, ZAP/BASS, shuttle, VOL) with a taller display that also takes taps.
  FM radio and voice recording are left out. It carries no Sony names, logos or artwork (Q6).
- The look takes after Vikora, the owner's other app, with its own colour schemes: violet, amber, coral, blue.

**Q23 Installer for the player** (decided 2026-12-31).
- An NSIS installer, `player/installer/player.nsi`: per user, no admin rights, file by file uninstall.
- The shortcuts open the page in an Edge (or Chrome) app window with a browser profile of its own in
  `%LOCALAPPDATA%\TuneDeckPlayer`, so clearing the everyday browser's data doesn't remove the songs.
- Uninstalling asks before it removes that folder. CI installs, starts, updates and uninstalls it on Windows.
Why: a browser window is already on every Windows 11 PC; a program with its own web view would add a second build.

**Q21 Polish and v1.0.0** (step 7, decided 2026-12-22).
- Polish covers: counts in words ("3 files", never "file(s)"), a queue summary without zero counts, "Open log
  folder" on the error screen, and Restore enabled only with a selection. Alt-key access keys are left out.
- v1.0.0 is a git tag plus the CHANGELOG entry; no GitHub Release with binaries (Q15). The owner's PC gets it
  through `install.ps1` after the merge.
- The Q19 manual check (a physical unplug mid-queue, names on the player's screen) is done once on the PR.
Why: the review found no broken keys, empty states or theme handling; these were the rough edges a user sees.
