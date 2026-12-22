# Changelog

All notable changes are listed here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added
- Automated checks replace the manual per-step checklist (Q19, ADR 0009): opt-in real-player tests
  (`TUNEDECK_PLAYER_TESTS=1`) that change only folders made for the run and verify the rest of the player is
  untouched, and view-model tests that drive the app's main window logic over the fake player.
  Test fakes moved to a shared `tests/TuneDeck.TestSupport` library.
- Tidy up (step 5, ADR 0008): for the selected Music folder or the whole tab, reads every song's tags and
  previews each change with a tick box: clean-up strips "(Official Video)", "[Lyrics]" and similar from names
  and titles and fills empty title, artist and track tags from "Artist - Title" names; arrange moves songs to
  `MUSIC\Artist\Album\NN - Title.ext` (`Singles` without an album). Songs lacking artist or title stay put,
  listed with the reason. Nothing is overwritten (taken names get a number); folders left empty are offered
  for removal. Changes run through the queue, one pass per song.
- Tag editing (step 4, ADR 0007): the Music tab shows the selected song's title, artist, album and track
  number, read from the player; saving replaces the song through a round trip (copy, edit, upload under a
  temporary name, verify, old copy to the trash, rename). Selecting a folder sets artist and album for
  every song in it. "Add with tags…" lets the tags of chosen files be fixed before they are added; the
  files on the PC are never changed.
- `src/TuneDeck.Tags`: adapter over ATL.NET 8.1.0 (MIT) behind `ITagFiles`; MP3 tags are written as ID3v2.3.
  ATL.NET brings Ude.NetStandard 1.2.0 (MPL-1.1), listed in `THIRD-PARTY-NOTICES.md`.
- Malformed or oversized tags are refused or capped, never a crash; tag contents are never logged.
- Staging folders left by a crash are removed at start.
- Change what is on the player (step 3): add files and folders (drag from Explorer or "Add files"),
  new folder, rename, move and delete, each through a transfer queue with per-item progress, Stop and
  a summary of what was done, refused, failed and not started. Unplayable formats and paths past the
  depth limit are refused before copying; system files are refused everywhere.
- Local trash (ADR 0004): every deleted file is copied to `%LOCALAPPDATA%\TuneDeck\Trash\<date>\`,
  size-checked, then deleted on the player; kept 30 days and restorable from the Trash tab.
- Uploads use a temporary name and are size-checked before the rename; unfinished uploads are removed
  on the next connect (ADR 0006). Moves are copy, verify, then delete.
- `TuneDeck.Device.Tests` for the adapter's error classification.
- Connect and browse, read-only (step 2): TuneDeck finds the plugged-in Walkman, follows plug and unplug,
  and shows Music, Audiobooks and Recordings as folder trees plus a Device page (storage, formats,
  depth limit, whether defaults were used). Sony system files are never shown.
- Capability file parser (ADR 0005) hardened against DTD/entity attacks and oversized files.
- `TuneDeck.Device`: adapter over MediaDevices 2.0.0 (MIT) behind `IDeviceStorage` (ADR 0002).
- Log files in `%LOCALAPPDATA%\TuneDeck\logs\`; users see only generic error messages.
- Project scaffold: .NET 10 solution with a WPF shell, Core library and tests.
- CI (locked restore, format check, build with warnings as errors, tests, vulnerable-package check),
  CodeQL and Dependabot.
- Design log, ADRs 0001-0005, threat model, `install.ps1`.

### Changed
- The adapter opens the player read-only and asks for write access only for the length of one change.
