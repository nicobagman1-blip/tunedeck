# Changelog

All notable changes are listed here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added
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
