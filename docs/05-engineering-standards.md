# 05 — Engineering standards

> **Normative.** Reviews use this as the checklist.

## 1. Inviolable rules

Barohaka code **never**:
1. moves the OS mouse, except to ease the cursor toward a followed target (`AimModule.PullCursor`, a few pixels a tick,
   ADR-0003 amended) where the player's own movement always wins; writes `PlayerInput` state, fires a weapon or changes
   a weapon's physics;
2. writes the game's configuration, saves, prefabs or text packs (its own files live in `ModData/Barohaka`);
3. lets an exception escape a hook, or uses an empty `catch`;
4. keeps mutable static state outside the runtime's scopes (02 §5). The one exception is `Rendering.Draw`'s frame
   parameters (scale, opacity, blend mode), which the client runtime sets every frame and resets on stop;
5. uses threads, tasks or timers for game work (the game is single-threaded; physics is not thread-safe);
6. allocates on a per-frame path after warm-up, except bounded caches with an owner;
7. reaches a private game member except through a binding listed in a `Targets()`/`Verify()` method covered by the game tests;
8. adds a NuGet package to the shipped assemblies;
9. puts a ballistic, control or lock rule outside `Barohaka.Core`.

## 2. Code

- C# 12, nullable enabled, warnings as errors (compiler and MSBuild), file-scoped namespaces, braces always.
- Namespaces follow folders (`Barohaka.Core.Ballistics`, `Barohaka.Aim`).
- One public type per file unless types are one concept.
- `///` docs on types and non-trivial members: contract, units, invariants. Body comments only for the why.
- No magic numbers: named constants with units in the name or the doc comment. Game-mirrored constants cite the game code.
- Core: no game types, time passed in, no randomness, no I/O except parsing strings given to it.
- Immutability by default: `readonly record struct` for values, `IReadOnlyList` for exposed collections.

## 3. Errors and logs

- `Log.Info/Warn/Error(area, message)`; format `[Barohaka] [area] message`; warnings and errors rate-limited per area (5 s).
- Expected outcomes are values, not exceptions (`AimStatus`, `LockEvent`, `SettingsCodec.ReadResult`).
- A module that cannot start throws from `OnEnable`; the host records the reason.

## 4. Tests

- Every Core rule has a test; a rule change without a test change does not pass review.
- Names: `Unit_Condition_Expectation`.
- Property tests use the deterministic `Lcg`; no clock, no order dependence.
- Every hook or binding appears in a `Targets()`/`Verify()` the game tests call.
- A bug fix starts with a failing test.

## 5. Git and versions

- `main` always builds and passes both suites. Commit messages are plain English prose, one paragraph saying what
  changed and why, with no type prefix.
- SemVer: a major version when players lose or must change something (2.0.0: the visor, features removed), a minor one
  for new things, a patch for fixes. `CHANGELOG.md`, written for players, keeps an "Unreleased" section between releases.
- The version lives only in `Directory.Build.props`.

## 6. Review checklist

- [ ] Rules §1 respected; dependency rules (02 §3) hold.
- [ ] Per-frame path allocation-free; new work is profiled (module section) and within NFR-01.
- [ ] Hooks catch everything; new bindings listed and tested.
- [ ] Texts in every language file.
- [ ] Docs updated with the change (01–04, ADR when a decision changes).
- [ ] `./barohaka stage` passes.
