# ADR-0008 — Verify features in the real game with a scripted scenario

- **Status:** Superseded by ADR-0020 (2026-12-17): validation by normal play and the journal; the harness went to Dahaka Utilities.
- **Context:** Unit and game tests prove the rules and the bindings, not the behaviour inside a running round: hooks firing,
  the barrel actually following, GUI built with the game's widgets, cost per frame. The developer cannot play the game.
- **Decision:** A test-only assembly (`tests/Barohaka.Scenarios`) is loaded by the runtime when, and only when, the
  environment variable `BAROHAKA_HARNESS` names it. It drives a singleplayer round by script and writes a JSON report and
  screenshots; `tools/scenario.sh` runs it with the game's configuration backed up and restored. The client assembly grants
  the harness internals access (`InternalsVisibleTo`) and exposes two inert seams: `Binding.Simulate()` and hook counters.
- **Alternatives:** manual testing only (not repeatable, not available to the developer); simulating the game in process
  (rendering, GUI and physics are too entangled with the running game).
- **Consequences:** (+) found four real defects on its first day (limited-arc command flip, hand-back swing, hidden-sub
  outlines, own-wall obstruction); (+) measured accuracy and cost in the game; (−) it needs a desktop session and takes
  about two minutes; (−) it covers singleplayer — multiplayer still needs a manual run.
