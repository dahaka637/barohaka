# ADR-0013 — Barohaka as a mod in the game's mod list

- **Status:** Accepted (1.1.0). Amended by ADR-0014: the package carries the Barohaka headset and is synced in
  multiplayer; the mod list's copy runs in place of the installed one. Amended by ADR-0015: the package is built from
  the public edition.
- **Context:** The installed copy reaches the game through a loader patched into its assemblies (ADR-0001): Linux only
  (bash, a pristine copy of the Linux game, the Linux MonoGame) and outside the Workshop. Since 1.15.34.1 the game loads
  C# plugins from content packages itself (`Barotrauma.Plugins.IBarotraumaPlugin`, `PluginInfo` files), on every
  platform, and unloads them when the package is disabled.
- **Decision:** The same assemblies also ship as a content package (`./barohaka package`): `filelist.xml` with one
  `PluginInfo`, whose `plugin.xml` names a client for Linux, a client for Windows and the server, not synced in
  multiplayer (players without Barohaka join a server that runs it, and the other way round). `Plugin` starts `Entry`
  where the installed loader does: the client once the game has finished loading (`GameMain.ExecuteAfterContentFinishedLoading`;
  plugins load with the content, before the game has built its screens), the server at once; `Dispose` takes it all
  down. The Windows client is the Linux build with its one MonoGame reference renamed to the Windows assembly
  (`MonoGame.Framework.Windows.NetStandard`, version 0.0.0.0 so any shipped version binds), and the start-up check
  (`LinkCheck`) now resolves MonoGame members too, so a member the Windows MonoGame lacks turns Barohaka off with its
  name instead of failing mid-round. Only one copy runs per process: a game carrying the installed loader runs that
  copy, and a process-wide mark stops any second copy.
- **Alternatives:** a Windows port of the installer (bash, baseline and stage rebuilt for Windows, still outside the
  Workshop); redirecting the MonoGame reference at run time (the runtime rejects an assembly whose name differs from the
  one requested); LuaCs (a dependency, and the game now loads plugins itself).
- **Consequences:** (+) Windows and Linux players install from the Workshop or a zip, with nothing changed in the
  game's files; (+) one source and one build for both ways; (−) the Windows client is checked against the game's
  source and at start-up, never run here; (−) unsigned, so the game asks the player to allow its code when it is
  enabled; (−) the installed copy stays Linux only.
