# Developer notes

The player guide is the [README](../README.md) at the root. This folder is for working on the mod itself.

## Building and testing

You need the game installed (Linux, Steam) with this repository inside its `LocalMods` folder, the .NET 10 SDK, git
and bash. The mod targets .NET 8 like the game; the tools and tests run on .NET 10.

```bash
./barohaka test      # core and installer tests, no game needed (the same ones run in CI)
./barohaka build     # client and server assemblies
./barohaka stage     # build, patch a copy of the game, run the game tests against the real assemblies
./barohaka install   # stage, then install into the game (the game and any server must be closed)
./barohaka package   # stage, then the mod-list package: build/mod, the release zip, and LocalMods/BarohakaMod
```

Two ways into the game, from the same build: `install` patches a loader into the Linux game ([ADR-0001](adr/0001-guarded-loader.md));
`package` makes the content package the game's own plugin loader starts, for Linux and Windows
([ADR-0013](adr/0013-mod-list-package.md)). `LocalMods/BarohakaMod` is what the in-game Workshop publisher uploads.

To use the installed copy instead of the mod: verify the game files in Steam, clone into `<game>/LocalMods`, close the
game and run `./barohaka install`. `./barohaka restore` undoes it. After a game update, verify the files again and run
`./barohaka baseline` before installing. With both present, the installed copy runs and the mod stays off.

`./barohaka status` and `check` show what is installed.

## Layout

| Path | What it is |
|---|---|
| `src/Barohaka.Core` | Pure logic with no game reference: ballistics, aim, targeting, settings, protocols. Unit tested. |
| `src/Barohaka.Game` | Everything that talks to the game, client and server, checked against the real assemblies by the game tests. |
| `src/Barohaka.Client`, `src/Barohaka.Server` | The two assemblies built from it. |
| `content/` | Translations and the visor's sounds. |
| `tools/Barohaka.Installer` | Patches the game with the loader, installs, checks and restores. |
| `tools/sounds` | Generates the visor's sounds. |
| `tests/` | Unit, installer, game binding and in-game scenario tests. |

## Documents

| Document | Contents |
|---|---|
| [01 Vision and requirements](01-vision-and-requirements.md) | Goals, anti-goals, requirements, frame budget |
| [02 Architecture](02-architecture.md) | Loading, runtime, modules, hooks, resilience |
| [03 Aim model](03-aim-model.md) | Units, flight model, solver, turret controller, lock rules |
| [04 Visual language](04-visual-language.md) | Palette, shapes, motion, text |
| [05 Engineering standards](05-engineering-standards.md) | Rules and review checklist |
| [06 Testing strategy](06-testing-strategy.md) | Test levels and in-game scenarios |
| [07 Roadmap](07-roadmap.md) | What is done and what comes next |
| [Decision records](adr/README.md) | Decisions and their reasons |

The game's own source is published by its developers at
[FakeFishGames/Barotrauma](https://github.com/FakeFishGames/Barotrauma).

This repository contains no code or assets of the game: building it needs your own copy, and the installer only changes
your own game files, keeping the originals.
