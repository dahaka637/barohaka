# 02 — Architecture

> **Normative.** Structure, contracts and invariants. "Must" and "never" are mandatory. Reasons live in the [ADRs](adr/).

## 1. Context

```
┌──────────────────────── Game process (Barotrauma client, or DedicatedServer) ────────────────────────┐
│                                                                                                         │
│  Barotrauma.dll / DedicatedServer.dll  (patched: + BarohakaLoader, + one call at the end of start-up)   │
│        │ reflection, inside try/catch (ADR-0001)                                                         │
│        ▼                                                                                                 │
│  <game>/Barohaka/Barohaka.Client.dll | Barohaka.Server.dll                                              │
│        Entry ─► LinkCheck ─► Runtime (composition root) ─► ModuleHost ─► modules                         │
│                                   │                                                                      │
│                                   └─ Harmony hooks (one per game method, owned by the runtime)           │
└─────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

Nothing in the game's manifests or configuration references Barohaka. Removing `<game>/Barohaka` leaves a game that starts
and reports "did not start" once on the console.

The same assemblies also reach the game as a mod in its mod list (ADR-0013): the game's own plugin loader reads the
package's `plugin.xml`, loads the client for its platform (Linux, or Windows with the MonoGame reference renamed) or the
server, and creates `Plugin`, which starts `Entry` at the same point as the injected loader and stops it when the
package is disabled. A game carrying the injected loader runs that copy; the mod list's stays off.

## 2. Principles

| # | Principle | Consequence | ADR |
|---|---|---|---|
| P1 | Guarded, manifest-free loading | One injected loader; a broken mod never stops the game | 0001 |
| P2 | Pure core | Ballistics, control, lock rules, settings, texts and resilience are BCL-only C#, tested outside the game | 0002 |
| P3 | Act through the game's own inputs | The lock changes the character's aim input, as the game's AI does; it never moves the mouse or the barrel | 0003 |
| P4 | Replicate, do not approximate | The flight and turret models mirror the game's code tick for tick | 0004 |
| P5 | Isolated, observable modules | Each feature is a module with a breaker and a profiler section; failure is local and reported | 0005 |
| P6 | Own state, own files | Settings and texts are Barohaka's; the game's config and text packs are never written | 0006 |
| P7 | Verified bindings | Every private game member is bound in one place and checked by the game tests | 0007 |

## 3. Projects and dependencies

| Project | Kind | Contents | May depend on |
|---|---|---|---|
| `src/Barohaka.Core` | net8.0 library | Domain: `Mathematics`, `Geometry`, `Ballistics`, `Aim`, `Targeting` (lock rules, weak points, grudges), `Settings`, `Localization`, `Resilience`, `Diagnostics`, `Spawning`, `Loadouts`, `Intel` (wire formats) | BCL only |
| `src/Barohaka.Game` | code folder | Game adapter: `Shared/` (entry, runtime, log, link check, settings store, texts), `Client/`, `Server/` | Core, game, Harmony |
| `src/Barohaka.Client`, `src/Barohaka.Server` | build projects | One DLL per side: Core + Game/Shared + Game/<side>, compiled against the **pristine baseline** | — |
| `tools/Barohaka.Installer` | net10.0 tool | Baseline capture, patching (Mono.Cecil from the game), stage, install, check, restore | game's Mono.Cecil (NuGet's outside a game folder) |
| `tests/Barohaka.Tests` | net10.0 runner | Core and architecture tests; translations complete | Core |
| `tests/Barohaka.InstallerTests` | net10.0 runner | Installer flows end to end on a fake game folder | installer |
| `tests/Barohaka.GameTests` | net10.0 runner | Built mod against the real baseline/stage assemblies, in process | game assemblies |
| `tests/Barohaka.Scenarios*` | harness | Scripted scenarios inside the real game (ADR-0008) | game, mod |

Rules (verified):
1. Core references only the BCL — `ArchitectureTests.Core_ReferencesOnlyTheBcl`.
2. The mod compiles against `.baseline/`, never against a patched game — `Directory.Build.props` `BaselineDir`.
3. Every game member the mod references resolves in the baseline — `ClientBindingTests.LinkCheck_ResolvesEveryGameReference`.

## 4. Runtime (client)

### 4.1 Start-up
1. `GameMain.Load` (loading thread) sets `HasLoaded = true`, then calls `BarohakaLoader.Start("Barohaka.Client.dll")`.
2. `Entry.Start` binds the log, runs `LinkCheck`; any unresolved member → log each, stay off.
3. The mod's files kept under its former name (ModData/Baroraka) move to ModData/Barohaka.
4. `ClientRuntime.Start`: settings load, texts load and select, hooks install (`ClientHooks`, `SettingsTab.Install`,
   console command), modules constructed. Modules are enabled on the first update tick (main thread) by `ModuleHost.Sync`.

### 4.2 Hooks
| Game method | Kind | Dispatch |
|---|---|---|
| `GameScreen.Update(double)` | postfix | settings sync, round change, `IUpdates.Update` |
| `Character.UpdateLocalCursor(Camera)` | postfix | `ICursorHook.AfterLocalCursor` (local character only) |
| `Character.DrawHUD(SpriteBatch, Camera, bool)` | prefix | `IDrawsHud.DrawHud` (controlled character, HUD not hidden), under the game's hotbar and item HUDs |
| `Character.DrawHUD(SpriteBatch, Camera, bool)` | postfix | `IDrawsHudOverlay.DrawHudOverlay`: screen-edge threat cues and the spawn placement hint, over the game's HUD |
| `Sonar.DrawSonar(SpriteBatch, Rectangle)` | postfix | `IDrawsSonar.DrawSonar` (inside the sonar's batch) |
| `GameScreen.AddToGUIUpdateList()` | postfix | `IGuiLayer.AddToGuiUpdateList` (modules with game widgets) |
| `DebugConsole.Toggle()` | prefix | `IConsoleToggle` may take F3 (spawn menu) |
| `SettingsMenu..ctor / HasUnsavedChanges / ApplyInstalledModChanges / Close` | postfix | Barohaka settings tab |
| `DebugConsole.IsCommandPermitted` | postfix | lets the local `barohaka` command run without admin |
| `Camera.ClientWrite` | postfix | free camera position in the game's `SpectatingPos` segment (ADR-0010) |
| `Camera.MoveCamera` | prefix | zoom limit (turret zoom, free camera) |
| `Steering.DrawHUD`, `Steering.UpdateHUDComponentSpecific` | prefix + postfix | the widened sonar's scale for the navigation terminal |
| `Level.DrawBack`, `LightManager.GetVisibleHulls / RenderLightMap / UpdateObstructVision`, `RenderLightMap` local `DrawCharacters` | prefix / postfix | sight modes: full light, smart vision's light, outlines |
| `GameScreen.DrawMap` | transpiler | smart vision's tube on the finished frame, before the game's screen effects |
| `Explosion.Explode`, `Projectile.DoLaunch`, `Projectile.LaunchProjSpecific` | postfix | round trails and bursts; neutrals firing at the crew |
| `Character.AddAttacker` | postfix | blows between the player and allies (hostility) |
| `StatusEffect.Apply` (protected), `Character.ApplyAttack`, `Explosion.DamageCharacters` | prefix + finalizer | what the game is doing when it deals damage (`Intel/Blows`): an act with what the attacker holds is a blow; care, work tools, affliction ticks, fires and machines are not |
| `DebugConsole.NewMessage` | postfix | the server's `[F3]`/`[F3L]`/`[F3I]` lines, handed to the main thread through queues |
| `SubmarineEncounterMission.SonarLabels` | postfix | the encounter submarine where it is instead of guesses |

Server: `Client.SpectatePos` setter, `GameServer.Update`, `GameServer.ClientWriteIngame`,
`Character.GetDistanceSqrToClosestPlayer` (`Camera/CameraRelevance`); `TraitorManager.CreateTraitorEvent`
(`Intel/`); console commands `f3spawn`, `f3loadout`, `f3intel`.

Each game method is patched **once**, by the runtime, on the main thread. Every hook body catches everything. Counters
per hook (`UpdateCount`, `CursorCount`, `HudCount`, `SonarCount`) feed diagnostics and the scenario harness.

### 4.3 Modules
A module (`Runtime/Module`) declares a name, `IsWanted(settings)`, `OnEnable`/`OnDisable` (idempotent release) and
`OnRoundChanged`, plus capability interfaces. `ModuleHost.Run` times each call into the module's profiler section,
catches exceptions and feeds the module's `CircuitBreaker` (3 failures in 10 s → paused 5 s; third pause → off for the
session with the reason). Dispatch uses static lambdas with value-tuple state: no closure allocation per frame.

| Module | Capabilities | Wanted when |
|---|---|---|
| `vision` | update, HUD | Vision (does work only in a sight mode other than normal) |
| `aim` | update, cursor, HUD | Vision and (Predict or Lock) |
| `tracers` | update, HUD | Vision, Hud.Tracers and smart vision |
| `grenades` | update, HUD, overlay | Vision, Hud.Grenades and smart vision |
| `map` | update, HUD, GUI | Vision |
| `sonar` | sonar, update | Vision and Sonar.Enhanced |
| `camera` | update, cursor, HUD, GUI | Vision |
| `spawn` | update, cursor, overlay, GUI, console key | Spawn |
| `threats` | update, overlay | Vision and Hud.ThreatArrows |
| `intel` | update, HUD | Vision (does work only with smart vision) |
| `diagnostics` | HUD | Hud.Diagnostics |

Shared client state lives in `ClientContext`: settings, profiler, text cache, `Hostility` (one verdict for every module),
the `TacticalScene` (one picture, collected around one focus), the fire-control picture, the visor's `Briefing` and the
free camera's state.

## 5. State and scopes

| Scope | Owner | Cleared by |
|---|---|---|
| Process | `ClientRuntime` / `ServerRuntime` (single static `Instance`), `Log`, `Texts` | `Stop()` (unpatch, unregister) |
| Session settings | `SettingsStore` (file in `ModData/Barohaka`) | — |
| Round | each module (`OnRoundChanged`) | level change detected on update |
| Lock | `AimAssist` (Core) inside `AimModule` | release, target loss, leaving the weapon |
| Hostility | `Hostility` in `ClientContext` (provocations, grudges) | round change, the player's reset |
| Tactical picture | `TacticalScene` in `ClientContext` | level change (terrain), 10 Hz refresh (contacts) |
| Free camera | `FreeCameraModule` (restores camera zoom limit and lighting) | toggle, round change, module off |

No other static mutable state is allowed, except hand-over queues filled by hooks that may run off the main thread
(console lines) and drained on it.

## 6. The aim pipeline (one tick)

```
GameScreen.Update ─► Character.Update ─► UpdateLocalCursor ─► [AimModule.AfterLocalCursor: command angle → CursorPosition]
                    ─► Controller.SecondaryUse (sends last tick's angle to the turret, computes the new one from the cursor)
                    ─► Turret.Update (spring) ─► physics
                 └─► [AimModule.Update: read turret, scan (4 Hz), solve (locked: every tick; others: 3/tick, ≥0.1 s), lock rules]
Draw ─► Character.DrawHUD ─► [AimHud.Render]
```

The command is computed for the barrel state one tick ahead (the pending command applied first), because the game applies
a command one tick late. Details and formulas: [03-aim-model.md](03-aim-model.md).

## 7. Multiplayer model

- The client sends only its aim angle (`intAim`, 20 Hz). The lock's command travels that path, so a vanilla server turns
  the turret exactly as the client predicts, one round trip later; predictions add the measured round trip (ADR-0003).
- Spawning (F3) in multiplayer uses Barohaka's own console commands, `f3spawn` (catalogue) and `f3loadout` (a whole
  loadout in one Base64 argument, as the server takes at most 50 commands in 5 s): the game's dispatch applies its
  permission checks (owner, or `givecommandperm`), and the server answers in the requester's console (ADR-0011). They
  need Barohaka on the server.
- The server side is optional. With it, the free camera's surroundings are simulated and streamed to the owner and to
  clients with console permission, through the game's own spectating segment (ADR-0010); a vanilla server ignores that
  segment for living players, so nothing new is ever sent to a vanilla peer.
- With it, the server also tells its owner (and players granted `f3intel`) the round's traitors (ADR-0012), as console
  lines tied to the level they belong to. Nothing else comes from the server: hostility is judged on the client.

## 8. Resilience and errors

| Situation | Behaviour |
|---|---|
| Barohaka files missing | Loader prints "did not start"; game runs unmodded |
| Game update changed a referenced member | LinkCheck lists the members; Barohaka stays off |
| Hook target missing | Runtime start fails, logged; Barohaka stays off |
| Module throws repeatedly | Its breaker trips; module off with the reason in `barohaka` |
| Settings file unreadable | Moved aside with a timestamp; defaults used; nothing overwritten |
| Install fails midway | Snapshot restored; previous state intact |

## 9. Extension points

- **New module:** subclass `Module`, implement capability interfaces, register in `ClientRuntime`; add its texts to every
  language file and its settings to `BarohakaSettings` with defaults and `Normalize` rules.
- **New hook:** add it to the relevant `Targets()` list so the game tests verify it.
- **New language:** add `content/lang/<code>.json` and map the game's language name in `Texts.GameLanguages`.
