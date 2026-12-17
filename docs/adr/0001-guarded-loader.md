# ADR-0001 — Load through a guarded loader injected into the pristine game

- **Status:** Superseded by ADR-0019 (2026-12-17): the mod list's plugin is the only way in; the installer went to Dahaka Utilities.
- **Context:** Barohaka must run without being enabled in the mod list. The legacy mod injected a direct call into its own
  assembly and added it to `Barotrauma.deps.json`: a missing or broken DLL then stopped the game, and the manifest edits
  had to be tracked and reverted. The official plugin system requires a content package in the mod list.
- **Decision:**
  1. The installer patches a pristine copy of `Barotrauma.dll`/`DedicatedServer.dll` (captured in `.baseline/`, verified by
     hash) with one internal type, `Barotrauma.BarohakaLoader`, and one call: after `HasLoaded = true` in `GameMain.Load`
     (client), before the single return of `GameMain.Init` (server).
  2. The loader opens `<game>/Barohaka/<assembly>` with `Assembly.LoadFrom` and invokes `Barohaka.Entry.Start` by
     reflection inside `try/catch (Exception)`, writing "did not start" to stderr on failure.
  3. The game's manifests and configuration are never edited. All references in the injected IL are built against the
     game's own framework references.
- **Alternatives:** plugin package (needs the mod list); direct call plus `deps.json` entry (hard dependency); startup hook
  environment variables (depend on how Steam launches the game).
- **Consequences:** (+) a missing or broken Barohaka never stops the game; (+) restore is a file copy; (−) a Steam update
  replaces the patched DLLs — the installer detects it by hash and requires a new baseline. The game tests execute the
  loader's IL in both paths.
