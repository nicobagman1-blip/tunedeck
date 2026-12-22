# ADR 0003: Device browser, not library sync

Status: accepted, 2026-12-22. Design log: Q3, Q13.

## Context
A music manager can either browse the device directly or keep a PC library and sync a selection to it.
Sync needs a database, sync rules and conflict handling.

## Decision
TuneDeck shows and changes what is on the player. The player is the only source of truth.
The app keeps no library and no database; songs are added from wherever they are on the PC.

## Consequences
- Little state: the app reads the device on connect and after each change.
- No "what changed since last sync" view. If wanted later, sync is a new feature with its own ADR.
- Every operation goes straight to the device, so failure handling (ADR 0004) matters for all of them.
