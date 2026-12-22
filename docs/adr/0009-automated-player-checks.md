# ADR 0009: Automated real-player and view-model tests instead of manual checklists

Status: accepted, 2026-12-22. Design log: Q16, Q19. Builds on ADR 0004, 0006.

## Context
Q16 asked for a manual checklist against the real Walkman in every step that touches the device. Running it
meant the user had to be at the PC while Claude took over the screen to click through the WPF app. Most of
what it checked (that writes land where planned, nothing is overwritten, a stop leaves songs whole) can be
checked by code; the fake player already covers every unplug point.

## Decision
- **Real-player tests (SWEBOK KA 5, integration at the device boundary):** `tests/TuneDeck.Player.Tests`
  connects through the real MTP adapter and runs the same planner, queue and operations the app uses.
  It is opt-in (`TUNEDECK_PLAYER_TESTS=1`) and skips when no Sony player is plugged in, so CI and ordinary
  builds never touch a device.
- **Containment (secure by design, least privilege):** a run writes only into two folders named for it
  (`TD-input-<time>`, `TD Artist <time>`), refuses to start if either exists, removes both afterwards to a
  temporary trash, and fails if any other file in the Music folder changed. Test songs are silent MP3s built
  in code, so no personal music or data is copied or logged.
- **View-model tests (KA 5, unit):** `tests/TuneDeck.App.Tests` runs `MainViewModel`, `TidyViewModel` and
  `TagPanelViewModel` on a one-thread synchronization context that stands in for the WPF UI thread, over the
  shared fake player. No window is opened.
- **Shared fakes (KA 2, low coupling):** the fake player, fake tag files and the audio builder move to
  `tests/TuneDeck.TestSupport`, used by the Core, Tags, App and Player tests.

## Consequences
- Device steps need no person at the PC; the user only plugs the Walkman in.
- A physical unplug and the player's own screen stay manual, checked once before v1.0.0.
- Window layout is not tested; real-window tests (FlaUI, MIT) are the next step if layout bugs recur.
- The player tests depend on a live device and take about half a minute; they are run by hand per step,
  not in CI.
