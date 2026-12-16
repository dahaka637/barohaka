# ADR-0015 — Two editions: public (the mod) and special (the owner's)

- **Status:** Accepted (2026-12-16), amended by ADR-0016. Amends ADR-0006 (settings), ADR-0013 (package) and ADR-0014 (headset).
- **Context:** The owner wants the published Barohaka to read as game content: gear (the Barohaka headset), options
  where the game keeps mod options, nothing of a training tool. His own build keeps every tool he uses: the spawn menu,
  the free camera, traitor intel, module timing, full light and the Barohaka settings tab. Choosing between them must
  not mean editing code before a build.
- **Decision:**
  1. **One source, two editions, chosen by the build command.** MSBuild property `Edition` (`Special` by default,
     `Public`); `Special` defines the symbol `SPECIAL` and the assemblies carry `AssemblyMetadata("Edition", …)`.
     `./barohaka install` builds Special; `./barohaka package` builds Public; `./barohaka stage` builds and tests both,
     ending with Special. The installer refuses to install a Public build or to package a Special one.
  2. **Special-only code is not compiled into Public:** the spawn menu and loadouts (client, server, shared), the free
     camera (and the server's camera relevance), traitor intel (client and server), module timing, the scenario harness
     and the Barohaka settings tab. Whole folders are removed from the Public compile; the few places that wire them in
     use `#if SPECIAL`. The Public package ships no server assembly: every server feature is special. (Amended by
     ADR-0016: the Public package ships the server part again, for the visor's enhanced vision alone.)
  3. **Public behaviour:** the vision always needs the Barohaka headset (no switch, no option); two sight modes, normal
     and smart vision (F toggles; no Ctrl+L cycle); keys: F4, Mouse4, M, N, F. Settings a public player cannot change
     are held at their public values whatever the file says (vision on; free camera, spawn, traitors, timing off; full
     light read as normal).
  4. **Where options live (Public):** the game's Mod settings tab (`ISettingsService`, registered by the plugin):
     the keys and the overlay's size and opacity. Everything else is in the F4 menu: prediction marks, aimlock always
     on, aim targets, barrel line, hand weapon line, aiming zoom; threat arrows, tracers, grenade warnings; smart vision;
     enhanced sonar, map corner. The panel is one setting adapter over Barohaka's own settings file (one source of
     truth) with the game's Apply/Cancel: edits stay pending until Apply, Cancel/Close drops them. The game calls every
     setting's `ResetToDefault` when it reloads mod settings after leaving a server, so the adapter resets only while
     the settings menu is open (its Reset button).
  5. **Options removed in both editions:** the aimlock switch (the key and "always on" already decide), network latency
     compensation and weak points (always on), the language (the game's is followed). Aiming zoom steps: 1×, 1.25×,
     1.5×, 2×, 4× (8× read as 4×).
  6. **Special** keeps its settings tab with every remaining option, the F4 menu, F3, the free camera, full light, and
     has no headset.
- **Alternatives:** deciding by how the copy loaded (ADR-0014's `FromModList`): no build switch, but every special
  feature, server commands included, would ship in the published DLL; a separate repository or branch for the special
  build: two sources to keep in step.
- **Consequences:** (+) the published mod has no training tools and no server part (amended by ADR-0016: it ships a
  server part for the enhanced vision alone); (+) one source, no edit per build;
  (−) two builds to test (`stage` runs both); (−) the Public panel depends on the game's plugin settings API, checked by
  the link check and the game tests.
