<p align="center">
  <img src="https://github.com/user-attachments/assets/ad696ee0-46e6-4c22-b702-6d8f7acf05c6" alt="Barohaka" width="800">
</p>

[Português](README.pt-BR.md)

Barotrauma mod for special ops gameplay. Built for Barotrauma 1.15.38.1.

## Features

- Night vision (F). Outlines anything alive in the dark, colored by relation. Marks hazards, minerals and eggs.
- With night vision on:
  - IR laser on handheld weapons, ending where the shot lands
  - tracers
  - timer and blast radius over armed grenades, plus a preview of your own throw
  - mission targets, armed bombs, rebels and traitors (traitors need the mod on the server)
- Aim assist for turrets and handheld weapons: lead marker, aimlock on Mouse4, weak spots on creatures, and the reason
  when a shot can't hit. Knows when a wall is breached or a hatch is open.
- Tactical map (M, N for range): terrain, rooms, water, fire, breaches, crew, contacts, objectives.
- Sonar shows the same picture, further out, without pinging.
- Arrows at the screen edge pointing to nearby threats.
- Free camera (F4) with a marker on every sub.
- Allies who attack you and NPCs who aim at you get marked hostile. Accidents and medical treatment don't count.
- Spawn menu (F3): items and loadouts. Off by default, it's for training, not for real games.

## Install

Subscribe on the Steam Workshop, or download the zip from [Releases](https://github.com/dahaka637/barohaka/releases)
and extract it into `LocalMods`. Then enable Barohaka in the mod list.

## Keys

| Key | Action |
|---|---|
| F | Night vision |
| Ctrl+L | Normal light / full light / night vision |
| Mouse4 | Aimlock |
| M / N | Map / map range |
| F4 | Free camera |
| F3 | Spawn menu (if enabled) |

Everything else is in the Barohaka tab of the game's settings.

## Multiplayer

Works on any server, and other players don't need it. With Barohaka on the server too (hosting from the game counts):

- the free camera sees everything around it, not just near your character
- the host sees the traitors (`f3intel` gives that to other players)
- the F3 menu works for the host (`f3spawn` and `f3loadout` for others)

It's a real advantage, so use it where people are fine with that.

## Problems

Type `barohaka` in the console to see what's running. `barohaka reset` restarts anything that stopped.

## License

MIT. Fan project, not affiliated with FakeFish, Undertow Games or Daedalic. Building from source: [docs](docs/).
