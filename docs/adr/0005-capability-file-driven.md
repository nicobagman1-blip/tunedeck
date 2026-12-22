# ADR 0005: Device limits come from the capability file

Status: accepted, 2026-12-22. Design log: Q14. Implemented in step 2.

## Context
Sony Walkmans carry a `capability_00.xml` in the device root. On the NWZ-B172F it declares the storage
type (MTP), playable formats (mp3, wma) and the music folder with its maximum depth (`\MUSIC\`, depth 6).

## Decision
- Playable formats, the music root and the depth limit are read from `capability_00.xml` on connect.
- If the file is missing or cannot be parsed: MP3 only, `\MUSIC\`, depth 6, and the Device page says so.
- The XML is parsed as untrusted input: DTDs prohibited, no external resolution, size limit (see the threat model).

## Consequences
- Other MTP Walkman models should work, though only the NWZ-B172F is tested.
- Parsing the capability file needs its own tests, including malformed and hostile files.
