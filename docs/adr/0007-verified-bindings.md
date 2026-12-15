# ADR-0007 — Private game members only through verified bindings

- **Status:** Accepted (2026-12-14).
- **Context:** A few things Barohaka needs are internal or private (`DebugConsole`, `SettingsMenu`, `Turret.angularVelocity`).
  Reflection fails silently at run time when the game changes.
- **Decision:** Each such member is bound in one place, listed by a `Targets()` or `Verify()` method of its owner; the game
  tests enumerate those lists against the pristine assemblies, and `LinkCheck` covers all public references at load.
- **Alternatives:** publicized reference assemblies or `IgnoresAccessChecksTo` (hidden coupling, no runtime report).
- **Consequences:** (+) a game update that breaks a binding fails the game tests before install; (−) bindings must be kept
  enumerable — a review item (05 §6).
