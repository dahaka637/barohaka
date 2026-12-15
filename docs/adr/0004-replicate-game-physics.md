# ADR-0004 — Replicate the game's flight and turret code exactly

- **Status:** Accepted (2026-12-14).
- **Context:** The legacy predictor approximated physics and searched numerically, re-integrating whole flights inside its
  search; failed searches cost 4–6 ms each. The game's rules are simple and fixed-step.
- **Decision:** `FlightIntegrator` and `TurretDynamics` transcribe the game tick for tick (03 §3, §5) with every constant
  citing its source. Underwater default-density rounds, which fly straight, are solved on a one-dimensional speed profile;
  only unusual rounds use the full integrator.
- **Alternatives:** continuous closed forms (drift from the discrete game); generic optimisers (slow, unbounded).
- **Consequences:** (+) exact answers in microseconds, failures named and cheap; (−) a game physics change needs a
  matching change here — the constants are centralised in `GamePhysics` to make that a one-file review.
