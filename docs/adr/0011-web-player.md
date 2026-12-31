# ADR 0011: A web page as the player on PC and phone

Status: accepted, 2026-12-31. Design log: Q22. Leaves ADR 0001 and 0003 as they are for the WPF app.

## Context
The owner wants to use the library from the player on the PC and on a phone, in something that behaves like the
player. The WPF app is Windows-only. The library is MP3, plus voice recordings the player makes as WAV files in
Microsoft ADPCM, which browsers can't play. Options: a native Android app beside the WPF one (two code bases),
.NET MAUI (a new toolkit and an Android build), or one web page.

## Decision
- One static page in `player/`: plain HTML, CSS and JavaScript, no packages and no build step.
- Songs are copied into IndexedDB when added, so they play offline and need no server or repeated permission.
  Details and file contents are in separate stores, so listing the library doesn't read the songs.
- The scripts are classic scripts, not modules, so the page also works opened straight from a folder on a PC.
- Voice recordings are decoded in the page, five minutes at a time: a three-hour recording would
  otherwise need about 500 MB of memory.
- Bass boost routes the sound through Web Audio only once it is first used, since that can stop background
  playback on some phones.
- A service worker keeps the page itself available offline when it is served over HTTPS.

## Consequences
- The library takes its size again in the browser's storage, and clearing the page's data removes it.
- A change on the real player doesn't reach the page by itself; the folder is added again.
- WMA can't be played. The library that prompted this has none.
- Phones need the page on HTTPS to install it; where it is hosted is the owner's choice. No music is hosted.
