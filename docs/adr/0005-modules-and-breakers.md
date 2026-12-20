# ADR-0005 — Isolated modules behind breakers, one hook per game method

- **Status:** Accepted (2026-12-14). Amended (2026-12-19): no breaker turns a feature off for the session any more;
  each pause lasts twice the last (5 s up to 5 min), two quiet minutes forgive, a new round resets every breaker and
  retries what could not start, and the quick options' retry button is gone.
- **Context:** In the legacy mod a single failure could disable a whole module group, hooks were scattered, and nothing
  reported per-feature cost.
- **Decision:** Features are `Module`s enabled from settings. The runtime patches each game method once and dispatches
  to the modules through `ModuleHost.Run`, which times every call into the module's profiler section and feeds its
  `CircuitBreaker` (3 failures/10 s → 5 s pause; 3 pauses → off for the session, with the reason).
- **Alternatives:** per-module Harmony patches (ordering and unpatch hazards; no central timing).
- **Consequences:** (+) failures stay local and are explained by `barohaka`; (+) every feature has a measured cost;
  (−) new game hooks go through the runtime, not the module.
