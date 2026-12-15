# ADR-0002 — Pure core, one assembly per side

- **Status:** Accepted (2026-12-14).
- **Context:** The legacy mod mixed physics, input and drawing in game-bound classes, so its rules could only be tested by
  reflection against the live game and its performance problems were hard to isolate.
- **Decision:** All rules (flight, solver, spring, controller, lock, settings, texts, resilience) live in `Barohaka.Core`,
  BCL-only, time passed in. The adapter (`src/Barohaka.Game`) only reads the game, calls the core and draws. Core and
  adapter compile into one DLL per side (`Barohaka.Client.dll`, `Barohaka.Server.dll`); Core also builds alone for tests.
- **Alternatives:** separate Core DLL at run time (extra load-context risk for no gain).
- **Consequences:** (+) the hard parts are tested in milliseconds with exact expectations; (+) one file per side to deploy;
  (−) the adapter must translate units and angle conventions at the boundary (03 §1).
