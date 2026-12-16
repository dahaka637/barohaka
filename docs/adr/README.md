# Architecture decision records

| ADR | Decision | Status |
|---|---|---|
| [0001](0001-guarded-loader.md) | Load through a guarded loader injected into the pristine game | Accepted |
| [0002](0002-pure-core.md) | Pure core, one assembly per side | Accepted |
| [0003](0003-lock-through-aim-input.md) | Lock through the character's aim input, never the mouse | Accepted, amended |
| [0004](0004-replicate-game-physics.md) | Replicate the game's flight and turret code exactly | Accepted |
| [0005](0005-modules-and-breakers.md) | Isolated modules behind breakers, one hook per game method | Accepted |
| [0006](0006-own-settings-and-texts.md) | Own settings file and text files | Accepted, amended by 0015 |
| [0007](0007-verified-bindings.md) | Private game members only through verified bindings | Accepted |
| [0008](0008-scenario-harness.md) | Verify features in the real game with a scripted scenario | Accepted |
| [0009](0009-spawn-through-the-game-command.md) | Spawn through the game's own command and permissions | Superseded by 0011 |
| [0010](0010-free-camera-through-the-spectating-segment.md) | Free camera relevance through the game's spectating segment | Accepted |
| [0011](0011-own-console-commands.md) | Own console commands for the F3 menu (`f3spawn`, `f3loadout`) | Accepted |
| [0012](0012-server-intel-for-the-owner.md) | The server tells its owner what only it knows (`f3intel`) | Accepted |
| [0013](0013-mod-list-package.md) | Barohaka as a mod in the game's mod list (Windows and Linux) | Accepted, amended by 0014, 0015 |
| [0014](0014-the-barohaka-headset.md) | The Barohaka headset: the mod list's copy needs it worn | Accepted, amended by 0015, 0017 |
| [0015](0015-two-editions.md) | Two editions: public (the mod) and special (the owner's) | Accepted, amended by 0016 |
| [0016](0016-enhanced-vision.md) | Enhanced vision: the special vision as the game's own buff, decided where the game decides hits | Accepted |
| [0017](0017-how-the-visor-is-obtained.md) | How the visor is obtained: advanced military gear, as the game sells its own | Accepted |

Format: Status, Context, Decision, Alternatives, Consequences.
