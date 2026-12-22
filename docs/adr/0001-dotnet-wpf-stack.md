# ADR 0001: C# / .NET 10 with WPF

Status: accepted, 2026-12-22. Design log: Q2, Q7, Q13.

## Context
TuneDeck is a Windows-only desktop app for one user (Q2). The hard part is talking to an MTP device,
which on Windows goes through the Windows Portable Devices (WPD) COM API. Options considered:
.NET + WPF, Python + PySide6 (LGPL, hand-written COM for WPD), Tauri or Electron (two languages plus a native helper).

## Decision
- C# on .NET 10 (LTS), UI in WPF.
- Solution layout:
  - `src/TuneDeck.Core`: domain logic, no UI and no device code. Plain `net10.0`, unit-tested.
  - `src/TuneDeck.App`: WPF shell (`net10.0-windows`). Device and tag adapters arrive in later steps.
  - `tests/TuneDeck.Core.Tests`: xUnit tests for Core.
- One formatter and one linter: `dotnet format` and the built-in Roslyn analyzers
  (`AnalysisLevel latest-recommended`, warnings as errors). Both run in CI.
- Dependencies are pinned through central package management and committed `packages.lock.json` files;
  CI restores in locked mode.

## Consequences
- Native access to WPD and a mature UI toolkit with no extra runtime.
- Windows only. Core stays free of Windows APIs so the domain logic could be reused if that changes.
- WPF code-behind is hard to unit-test, so logic belongs in Core; the App stays thin.
