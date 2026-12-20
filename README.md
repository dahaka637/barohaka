<p align="center">
  <img src="https://github.com/user-attachments/assets/036eb2f8-eb08-48eb-84c0-d489eee89509" alt="Barohaka" width="800">
</p>

[Português](README.pt-BR.md)

Barohaka is a Barotrauma mod that adds a tactical visor: special-ops headgear with smart vision, an aimlock for turrets
and hand weapons, and a tactical map. It is a C# plugin for the game's own plugin system, built for Barotrauma
1.15.40.0, on Linux and Windows, in single player and multiplayer.

## The visor

The Barohaka Tactical Visor is an item worn in the headset slot, radio included. Everything the mod does belongs to it:
take it off and nothing runs.

- Smart vision (F): night vision, anything alive outlined through it in the colour of its relation, hazards, minerals
  and eggs marked.
- Worn, with smart vision on or off:
  - enhanced vision, a buff that cuts hand weapons' spread to a third, adds 25 to the weapons skill, which steadies and
    quickens turrets, and 20 to the helm skill, which quickens the helm and the autopilot
  - infrared laser on hand weapons, ending where the shot lands
- With smart vision on:
  - tracers
  - armed grenades' timer and blast radius, and the path of your own throw
  - mission targets, armed detonators and rebels
- The aimlock (Mouse4) for turrets and hand weapons, with smart vision on or off: lead mark, weak points, whatever part
  of a target shows past a wall, and the reason when a shot cannot hit.
- Tactical map (M, N for range): terrain, rooms, water, fire, breaches, doors, crew, contacts, objectives. At a turret
  it becomes a fire-control map with the round's predicted flight. With it open, arrows at the screen edge point to
  nearby threats; arrows that would cover one another join into one with how many.
- Sonar: the same picture, wider than the game's, without pinging.
- With the Real Sonar mod, its pings show on the map as a faint wave that passes around the rooms they cannot reach
  and lights the water they hurt in.
- Bots use it too: a bot wearing the visor has the buff, and at a turret aims with the aimlock's prediction (lead with
  the round's real flight, weak points, half again the turret's range, no shot that would miss), while the game's AI
  still chooses the target and when to fire.
- Hostility as the game decides it: NPCs that come at you, and allies who keep striking you, are marked hostile;
  accidents and medical care do not count.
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
velocity, and the network delay between the client and the server. An intercept solver gives the lead. Creatures are led
as tracking filters lead them: one latched onto a hull or a wall by what it clings to, a free one at the velocity its
own AI drives its body at, so the swing of its limbs does not shake the lead. At a turret the lock steers through the
game's aim input, the same angle the server receives, so nothing is fired for the player. A held weapon is turned about
the shoulder, as the game turns it. Weak points are chosen among the parts in sight, tested with ray casts against
walls, doors and other bodies; between points of the same body the aim moves along a minimum-jerk path.

**Vision.** Smart vision is drawn inside the game's render passes: the light map, outlines made with the game's
solid-colour shader, and a phosphor pass on the finished frame. Every HUD text goes through one layout per frame, so
none covers another or a panel, and labels saying the same thing close together join into one.

**Hostility.** Decided where the game decides it: the server (alone, the player's own game) reads the game's own
verdicts, each NPC's combat objective and the blows the game confirms after its friendly-fire filter, and sends each
player a snapshot of what that player can see, with what each creature in it is after (the player, their submarine, or
something else). The target suggestion, the threat arrows and smart vision's marks use it.

**Enhanced vision.** A buff (an affliction) that adds to the game's own `RangedSpreadReduction` and
`WeaponsSkillBonus` (which sets a turret's spring and top speed) and `HelmSkillBonus` (how fast the helm answers and the
autopilot's top speed), so it stacks with skill and talents. In multiplayer the server decides it, through the game's
plugin networking, as it decides every hit.

**Bots.** A bot wearing the visor has the buff. Where the game runs the AI (the server, or the game alone), patches
around the game's own turret and combat AI, none replacing it, give a buffed bot the aimlock's solution: the game's
pointing check measures the solved shot, the cursor follows the barrel controller, a transpiler lengthens the AI range,
and a shot the game asks for that would miss is taken back. The player's aim and the bots' solve through the same code.

**Content.** The visor, its buff, the store prices, the loot and the perk are plain game content (XML), translated into
the game's 13 languages.

**Failure.** Each feature runs behind a circuit breaker: one that keeps failing pauses itself, twice as long each time
up to five minutes, and comes back by itself; two quiet minutes forgive it, and a new round starts every feature with a
clean slate, retrying any that could not start (`barohaka` in the console shows what is paused and why). On start, every game
member the mod uses is resolved against the running game; a build made for another game version stays off instead of
breaking the game. For a bug report, the journal in the game's `ModData/Barohaka/journal` folder (`journal-server` on a
server) has the versions, each round, modules turning on or off, and every error.

## Building

Linux, the game installed through Steam with this repository inside its `LocalMods` folder, the .NET 10 SDK, git and
bash. The mod targets .NET 8, like the game.

```bash
./barohaka refs      # copy the game's assemblies the mod compiles against into .gameref/
./barohaka test      # unit tests, no game needed (also run in CI)
./barohaka check     # build, then the unit tests and the tests against the game's assemblies and content
./barohaka package   # the mod-list package (build/mod) and the release zip
./barohaka install   # the package into LocalMods/BarohakaMod (refused while the game or its server runs)
```

| Path | What it is |
|---|---|
| `src/Barohaka.Core` | Logic with no game reference: ballistics, the solver, targeting, relations, layout, settings. |
| `src/Barohaka.Game` | Everything that talks to the game: `Client`, `Server` and `Shared`. |
| `content/` | The visor (item, buff, perk, art), the switch sounds and the texts in the game's 13 languages. |
| `tools/` | The packager, the art and sound generators, the text converter. |
| `tests/` | Unit tests, and game tests against the game's assemblies and content. |
| `docs/` | Developer notes and decision records. |

## License

MIT. Fan project, not affiliated with FakeFish, Undertow Games or Daedalic. The repository contains no code or assets
of the game.
