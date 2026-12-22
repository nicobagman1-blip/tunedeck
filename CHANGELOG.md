# Changelog

All notable changes are listed here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added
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
