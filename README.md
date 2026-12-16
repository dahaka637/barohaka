<p align="center">
  <img src="https://github.com/user-attachments/assets/ad696ee0-46e6-4c22-b702-6d8f7acf05c6" alt="Barohaka" width="800">
</p>

[Português](README.pt-BR.md)

Barohaka is a Barotrauma mod that adds a tactical visor: special-ops headgear with smart vision, an aimlock for turrets
and hand weapons, and a tactical map. It is a C# plugin for the game's own plugin system, built for Barotrauma
1.15.40.0, on Linux and Windows, in single player and multiplayer.

## The visor

The Barohaka Tactical Visor is an item worn in the headset slot, radio included. Everything the mod does belongs to it:
take it off and nothing runs.

- Smart vision (F): the dark amplified like a night-vision tube, anything alive outlined through it in the colour of
  its relation, hazards, minerals and eggs marked.
- With smart vision on:
  - enhanced vision, a buff that cuts hand weapons' spread to a third
  - infrared laser on hand weapons, ending where the shot lands
  - tracers
  - armed grenades' timer and blast radius, and the path of your own throw
  - mission targets, armed detonators and rebels
  - the aimlock (Mouse4) for turrets and hand weapons: lead mark, weak points, whatever part of a target shows past a
    wall, and the reason when a shot cannot hit
- Tactical map (M, N for range): terrain, rooms, water, fire, breaches, doors, crew, contacts, objectives. At a turret it
  becomes a fire-control map with the round's predicted flight. With it open, arrows at the screen edge point to
  nearby threats.
- Sonar: the same picture, wider than the game's, without pinging.
- Allies who strike you and NPCs who aim at you are marked hostile; accidents and medical care do not count.
- Quick options on F4. Keys and mark sizes are in Settings › Mod Settings › Barohaka.

It is obtained the way the game's own gear is:

| Where | From | Reputation | Price | Stock |
|---|---|---|---|---|
| Armory (colonies, military outposts) | the start | 25 | 3000 | one per store for the whole campaign |
| Military merchant (military outposts) | Europan Ridge | 40 | 2250 | restocked |

The reputation is with the faction that runs the station. A visor also turns up now and then in the security cabinet
of a wreck, a pirate submarine or an abandoned outpost. Mission and PvP rounds have no stores: the host can pick the
"Barohaka Visors" disembark perk (Armory, 3 points), one visor aboard for each player.

## Install

Subscribe on the Steam Workshop, or download the zip from [Releases](https://github.com/dahaka637/barohaka/releases)
and extract it into `LocalMods`. Enable Barohaka in the mod list.

In multiplayer the visor makes the mod synced content: the server (hosting from the game counts) and every player need
Barohaka, on the same version. A player without it is offered the Workshop item on joining. On a server without it,
the game turns the mod off for that session.

## How it works

**Aim.** The aim replicates the game's own flight model instead of approximating it: gravity and drag per medium (a
harpoon fired from a dry room through a breach falls only while in the air), hitscan rounds, the launcher's own
velocity, and the network delay between the client and the server. An intercept solver gives the lead. At a turret the
lock steers through the game's aim input, the same angle the server receives, so nothing is fired for the player. A
held weapon is turned about the shoulder, as the game turns it. Weak points are chosen among the parts in sight,
tested with ray casts against walls, doors and other bodies; between points of the same body the aim moves along a
minimum-jerk path.

**Vision.** Smart vision is drawn inside the game's render passes: the light map, outlines made with the game's
solid-colour shader, and a phosphor pass on the finished frame. Labels share one board per frame, so none covers
another, and labels saying the same thing close together join into one.

**Enhanced vision.** A buff (an affliction) that adds to the game's own `RangedSpreadReduction`, so it stacks with
skill and talents. In multiplayer the server decides it, through the game's plugin networking, as it decides every hit.

**Content.** The visor, its buff, the store prices, the loot and the perk are plain game content (XML), translated into
the game's 13 languages.

**Failure.** Each feature is a module with a circuit breaker: one that keeps failing turns itself off and says why
(`barohaka` in the console; `barohaka reset` restarts it). On start, every game member the mod uses is resolved against
the running game; a build made for another game version stays off instead of breaking the game.

## Building

Linux, the game installed through Steam with this repository inside its `LocalMods` folder, the .NET 10 SDK, git and
bash. The mod targets .NET 8, like the game.

```bash
./barohaka test      # unit and installer tests, no game needed (also run in CI)
./barohaka stage     # build both editions and run the game tests against the real game assemblies
./barohaka package   # the mod-list package (build/mod), the release zip and LocalMods/BarohakaMod
```

The same source also builds a second edition, the author's development build, installed into the game through its own
loader, with a spawn menu and a free camera. The [developer notes](docs/README.md) cover both.

| Path | What it is |
|---|---|
| `src/Barohaka.Core` | Logic with no game reference: ballistics, the solver, targeting, labels, settings. |
| `src/Barohaka.Game` | Everything that talks to the game, client and server. |
| `content/` | The visor (item, buff, perk, texture, texts) and the mod's translations. |
| `tools/` | The installer and packager, art and sound generators. |
| `tests/` | Unit tests, installer tests on a fake game folder, game tests against the game's assemblies and content. |
| `docs/` | Requirements, architecture, aim model, visual language, standards, testing, decision records. |

## License

MIT. Fan project, not affiliated with FakeFish, Undertow Games or Daedalic. The repository contains no code or assets
of the game.
