# Barohaka

[Português](README.pt-BR.md)

A Barotrauma mod for special operations style play: night vision that shows anything alive in the dark, intel on your
mission, a tactical map, a sonar that sees further, and aim assistance for turrets and firearms.

It also has an item and loadout menu on F3, made for training (setting up drills, trying weapons and kits). It comes
switched off and isn't meant for real games.

For Barotrauma 1.15.38.1 on Windows and Linux. Other players don't need the mod.

## Features

**Night vision (F).** Lights up the dark in green and outlines every living thing by relation: hostile, neutral or ally.
Bodies show in grey. Hazards like vents, spores and gas are marked, along with minerals and eggs, and a small panel shows
the hostiles in view and how exposed you are to light. With the visor on you also get:

- an infrared laser on firearms, ending where your shot would land, red when a friend is in the way;
- tracers on shots in flight;
- a countdown and blast radius over armed grenades, a warning when you're standing in one, and the path your own throw
  will take before you let go;
- mission targets marked where they really are (items to recover, minerals, nests, monsters and people to kill,
  hostages, scan points), armed bombs with their timer, passengers or prisoners set to rebel, and, if the server runs
  the mod, the round's traitors.

**Aim assist.** Turrets and firearms show where to aim to hit a moving target. **Mouse4** locks onto the target nearest
your cursor and keeps the gun on it; you still pull the trigger. Against creatures it goes for the weak spot for the
ammo you have loaded. When a shot can't hit, it tells you why: blocked, your own hull in the way, out of range,
reloading, and so on. It knows which walls really stop a shot, so you can fire through a breach or an open hatch.

**Tactical map (M).** A map in the corner with the terrain, your sub's rooms (water, fires, breaches, doors), the crew,
contacts, bodies, hazards, objectives and shots in flight. **N** changes the range, the mouse wheel zooms. The sonar
shows the same picture, further than the game's own range and without waiting for a ping. Arrows at the screen edge
point to threats nearby that you can't see.

**Free camera (F4).** Move the view anywhere around the level while your character stays put, with a marker on every
submarine. A quick menu at the top changes vision and overlays.

**Hostility.** Allies who attack you are marked hostile: for 20 seconds after a single hit, in case it was an accident,
and for the rest of the round if they keep at it. Friendly NPCs who aim at you or come to arrest you turn hostile too.
Healing, welding sparks and fights with monsters nearby don't count. The free camera's menu can forgive everyone at once.

**F3 training menu.** Off by default; turn it on in the settings when you want to practice. Spawn any item (mods
included) into your inventory or place it in the world, and save your whole gear as loadouts you can equip in one click.
In multiplayer it only works with the mod on the server and the host's permission.

## Installing

### As a mod (Windows and Linux)

Subscribe to Barohaka on the Steam Workshop, or download `Barohaka-<version>.zip` from
[Releases](https://github.com/dahaka637/barohaka/releases) and extract it into the game's `LocalMods` folder. Then
enable Barohaka in the game's mod list. The game asks you to allow the mod's code the first time; that's expected, it's
a C# mod.

### Built into the game (Linux only)

The other way, for Linux, puts Barohaka into the game itself, outside the mod list. You need the
[.NET 10 SDK](https://dotnet.microsoft.com/download), git and bash.

1. Verify the game files in Steam (Properties → Installed Files → Verify).
2. Close the game and any server, then in a terminal:
   ```bash
   cd ~/.local/share/Steam/steamapps/common/Barotrauma/LocalMods
   git clone https://github.com/dahaka637/barohaka.git
   cd barohaka
   ./barohaka install
   ```

To update: `git pull && ./barohaka install`. To remove: `./barohaka restore`, then delete the folder. When Steam
updates the game, verify the files again, then run `./barohaka baseline` and `./barohaka install`.

Use one way or the other. If both are there, the built-in copy runs and the mod list's stays off.

Content mods work alongside Barohaka; LuaCs doesn't work with the built-in copy.

## Keys

| Key | What it does |
|---|---|
| F | Night vision on/off |
| Ctrl+L | Normal sight, full light, night vision |
| Mouse4 | Aimlock |
| M / N | Map / map range |
| F4 | Free camera |
| F3 | Training menu (when turned on) |

Everything else is in Settings, on the Barohaka tab (the crosshair icon). The aimlock button and the night vision key can
be changed there. The texts follow the game's language, twelve languages in all.

## Multiplayer

The mod works on any server. A few things need Barohaka on the server too (hosting from the game counts, since it uses
the same install):

- a free camera that sees the whole area around it, not only what's near your character;
- the round's traitors, for the host or players given `f3intel`;
- the F3 menu, for the host or players given `f3spawn` and `f3loadout`.

The aimlock, the outlines and the intel are real advantages. Play with people who know you're using it, and respect
other servers' rules.

## If something goes wrong

Type `barohaka` in the game's console to see what's running and why something is off. `barohaka reset` restarts what
stopped. After a game update the mod switches itself off until it's updated; the game keeps working.

## License

[MIT](LICENSE). Unofficial fan project, not affiliated with FakeFish, Undertow Games or Daedalic Entertainment. Notes for
developers are in [docs](docs/).
