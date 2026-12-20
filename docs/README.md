# Developer notes

How Barohaka is put together, the rules the tests hold it to, and how a release is made. Decisions and their reasons
are in [`adr/`](adr/README.md); this page is the map.

## One plugin, three parts

The mod is one assembly loaded through the game's plugin API (`IBarotraumaPlugin`). It runs in the client and in the
server (the dedicated server, which is also what the game starts when you host). The player who hosts from the game
menu is a client of that server, so anything that spawns or decides state happens in the server, never in the client.

| Part | Lives in | Does |
|---|---|---|
| Core | `src/Barohaka.Core` | Pure rules, no game reference (BCL only): ballistics, the intercept solver, aim, relations, layout, settings, breakers. Unit tested without the game. |
| Shared | `src/Barohaka.Game/Shared` | Loading (`Startup`, `LinkCheck`), the network link, the mod folder and log, and the authority: what the server decides (relations, blows, creature intent, the visor's enhanced vision). Reading the world a shot needs (weapon, rounds, bodies, the line of fire, their bindings) and the gunnery: one solving path (`FireControl`, `ContactSolver`, `WeakPoints`, `HeldPointing`) for the player's aim and the bots', and the bots' gunnery inside the game's AI (`Gunnery/`, `Platform/Hooks/GunneryHooks`, ADR 0025). |
| Server | `src/Barohaka.Game/Server` | The server's plugin and its runtime: reads the game's facts and sends each player its own picture. |
| Client | `src/Barohaka.Game/Client` | Everything the player sees and does. |

## The client in layers

```
Features      one folder per feature (Aim, Vision, Visor, Grenades, Intel, Map, Sonar, Threats, Tracers, Interface)
Presentation  drawing: Theme, Pen, Box, UiKit, Callouts, the tactical renderer
World         reading the game world: contacts, hazards, explosives, rounds, throws, tactical scene
Platform      the runtime, hooks, bindings, input, settings UI, published frames, texts
Core          the rules (separate assembly)
```

- **Platform** owns the game. `ClientRuntime` builds the context, adds the features to a `FeatureHost` and installs
  the hooks (`Hooks/AllHooks`). Every hook body runs through `Guard(...)`: hooks of the game's `ISimpleHookService`
  cannot be removed, so a stopped runtime must turn them into no-ops.
- **Bindings** (`Platform/Bindings`) are the only place that reaches private game members. Each one is resolved once
  and named; a binding that fails turns the feature that needs it off with a reason, not the mod.
- **Features never cite each other.** What one feature produces for others is published on the `ClientContext`:

| Published | Filled by | Read by |
|---|---|---|
| `Aim` (`AimFrame`) | Aim | Map |
| `Intel` (`IntelFrame`) | Intel | Vision |
| `Hazards` (`HazardReader`) | refreshed on demand by its readers, at most every interval | Vision, Map, Sonar |
| `Rounds` (`RoundTracks`) | the runtime, every tick | Tracers, Map, Sonar |
| `Tactical` (`TacticalScene`) | refreshed on demand by its readers, every 0.1 s at most | Map, Sonar |
| `Hud` (`HudFrame`) | the runtime, every frame | every HUD label |
| `SmartVisionOn` | Vision | Aim, Intel, Grenades, Tracers, Threats |
| `VisorOn` | the runtime (the headset gate) | Visor |

  A frame is filled during the tick and read while drawing. A feature that is turned off or paused clears what it
  published (`OnDisable`, `OnPaused`).

- **Drawing goes through dispatchers**, not hooks of their own: `HudDrawing` (two phases: every feature plans its
  labels, one `HudLayout` resolves them so none covers another or a panel, then everyone draws), `WorldPainting`,
  `SonarPainting`, `GuiLayers` and `CursorDrivers`. A label's identity is `HudLayout.LabelId(kind, entity)`; kinds are
  grouped by feature (aim 1-8, vision 10-12, grenades 20-22, intel 30-35).

## Features and breakers

A feature derives from `Core/Runtime/Feature`: `Name`, `IsWanted(settings)`, and the hooks `OnEnable`, `OnDisable`,
`OnRoundChanged` and `OnPaused`. The host runs every call through `Run`/`Ask`; an exception counts against the
feature's breaker, and a feature that fails repeatedly is paused, twice as long each time up to five minutes, then
runs again by itself; two quiet minutes forgive its past, and a new round resets every breaker and retries a feature
whose start failed (`DisabledReason`). The console command `barohaka` lists features, timings and pauses;
`barohaka reset` closes the breakers at once. The order of `Add` in `ClientRuntime` is the order of the tick, so producers come before
the features that read them.

## Rules the tests enforce

`tests/Barohaka.Tests/Architecture/SourceRules.cs` reads the sources and fails the build on:

- a file over 300 lines, `#if`, or a `partial` type;
- Core citing anything but the BCL;
- reflection (`BindingFlags`, `AccessTools`, `GetField`) outside `Bindings/` and `Hooks/`; Harmony outside those and
  `*Runtime.cs`;
- Platform, Presentation or Core citing a feature, or a feature citing another;
- `new Color(` outside `Presentation/Theme*` and `Pen*` (colours come from the theme);
- character or item list scans outside `World/`;
- a `RegisterHook<` without `Guard(`.

The game tests (`tests/Barohaka.GameTests`) compile against the game's assemblies and content and check that every
hook and binding target resolves, that there is no mutable static state (only `ClientRuntime.Current`), that every
text key the code cites exists in all 13 text packs, and the pieces that copy game physics (throws, the sonar zoom's
network path) against the game's own code.

## Settings and texts

Settings are the mod's own file, read and written by `Core/Settings/SettingsCodec`; an unknown or broken value falls
back to its default and is reported, never thrown. The in-game page is the game's own settings menu
(`Platform/Settings`), and the quick options window (default F4) edits the same values. Texts go into the game's text
packs (`content/texts`, ADR 0021), so the player's language is the game's language. `tools/texts` converts and checks
them.

## The journal

The mod keeps one diary of the session (ADR 0020): the game and mod versions, each round, each feature turning on or off
and why, errors and binding failures, and on the server a breaker opening and a grudge forgiven. The console command
`barohaka` shows each feature's tick time. The diagnostics written while 3.0.0 was built (each lock's summary, the
suggestion's costs, relation changes, vision passes, throws against where they landed, the bots' engagements and what
they cost, each feature's timings once a minute) were taken out for the release; reverting the commit that deleted
`Client/Features/Aim/AimJournal.cs` brings them back for an investigation.

## Testing and release

```bash
./barohaka refs      # copy the game's assemblies to .gameref/
./barohaka test      # unit tests (also on CI)
./barohaka check     # build with warnings as errors, unit tests, game tests
./barohaka package   # check, then build/mod and the release zip
./barohaka install   # copy build/mod to LocalMods/BarohakaMod; refuses while the game or the server runs
```

Nothing is tested by starting the game from a script: tests run offline, and what only the game can show is listed in
the changelog as checked in play or not. A release is a version bump in `Directory.Build.props`, a changelog entry,
`./barohaka package`, and the Workshop upload from the game's own publisher. The Workshop copies the whole mod folder,
so files outside `filelist.xml` (the sounds) travel with it.
