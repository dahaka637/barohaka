# ADR-0024 — The sonar's zoom, written for one pass and put back in one place

- **Status:** Accepted (2026-12-17). An exception to "the mod writes no game state that goes to the network", agreed in
  the 3.0 design (§18, answer 5: "write-and-restore, improved").
- **Context:** The overlay lets the wheel widen the sonar display past the instrument's own range (to the settings'
  radius, 100-2000 m). The game draws the display from its private zoom field (`DisplayScale = DisplayRadius / range ·
  zoom`, `Sonar.DrawSonar`), clamps it to 1-4 when set through its property, and also divides its ping's reach by it.
  The navigation terminal reads the zoom and the scale to place its maintain-position mark (`Steering.DrawHUD`) and to
  turn a click into a world position (`Steering.UpdateHUDComponentSpecific`). The zoom reaches the server only from
  `Sonar.ClientEventWrite`, an event queued in `Sonar.UpdateHUDComponentSpecific` and written by the client's network
  update (1.15.40.0).
- **Decision:**
  1. One place writes the zoom and puts it back: `SonarPainting`, reached through `SonarHooks`. For a widened display
     the zoom is written in the pass's prefix and put back in the same call's Harmony finalizer, which runs even when the
     game's method throws; the overlay is drawn in the postfix, between the two, over the view the game just drew.
  2. The navigation terminal gets the same: the widened scale while it draws, the widened zoom while it reads a click,
     each put back in its finalizer.
  3. None of these passes writes or queues the sonar's network event, so what the game sends is always the real zoom.
     A game test checks this against the game's IL (`SonarZoomTests`), and the hook targets are checked with the others.
  4. Zooming in from a widened view narrows it first and puts the game's slider back to its widest; the shown widening
     eases (`SonarWidening`, core, tested).
- **Alternatives:** drawing a second, wider sonar of the mod's own (duplicates the game's pings and blips); leaving the
  sonar at the instrument's range (the 2.0.x's players use the widening).
- **Consequences:** three patches with finalizers on internal game methods, found by name and checked by the game tests on
  every game version; a renamed member leaves its part off (the overlay when a `Sonar` member goes, `SonarBindings.Complete`;
  the terminal's reads or the encounter's mark when theirs does), never the game or the rest of the mod broken. The
  network fact is checked through every game method the three passes reach, four calls deep.
