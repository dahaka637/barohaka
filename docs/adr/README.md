# Architecture decision records

| ADR | Decision | Status |
|---|---|---|
| [0001](0001-guarded-loader.md) | Load through a guarded loader injected into the pristine game | Superseded by 0019 |
| [0002](0002-pure-core.md) | Pure core, one assembly per side | Accepted |
| [0003](0003-lock-through-aim-input.md) | Lock through the character's aim input, never the mouse | Accepted, amended |
| [0004](0004-replicate-game-physics.md) | Replicate the game's flight and turret code exactly | Accepted |
| [0005](0005-modules-and-breakers.md) | Isolated modules behind breakers, one hook per game method | Accepted |
| [0006](0006-own-settings-and-texts.md) | Own settings file and text files | Accepted, amended by 0015; texts superseded by 0021 |
| [0007](0007-verified-bindings.md) | Private game members only through verified bindings | Accepted |
| [0008](0008-scenario-harness.md) | Verify features in the real game with a scripted scenario | Superseded by 0020 |
| [0009](0009-spawn-through-the-game-command.md) | Spawn through the game's own command and permissions | Moved to Dahaka Utilities |
| [0010](0010-free-camera-through-the-spectating-segment.md) | Free camera relevance through the game's spectating segment | Moved to Dahaka Utilities |
| [0011](0011-own-console-commands.md) | Own console commands for the F3 menu (`f3spawn`, `f3loadout`) | Moved to Dahaka Utilities |
| [0012](0012-server-intel-for-the-owner.md) | The server tells its owner what only it knows (`f3intel`) | Moved to Dahaka Utilities |
| [0013](0013-mod-list-package.md) | Barohaka as a mod in the game's mod list (Windows and Linux) | Accepted, amended by 0014, 0015, 0019 |
| [0014](0014-the-barohaka-headset.md) | The Barohaka headset: the mod list's copy needs it worn | Accepted, amended by 0015, 0017 |
| [0015](0015-two-editions.md) | Two editions: public (the mod) and special (the owner's) | Superseded by 0019 |
| [0016](0016-enhanced-vision.md) | Enhanced vision: the special vision as the game's own buff, decided where the game decides hits | Accepted |
| [0017](0017-how-the-visor-is-obtained.md) | How the visor is obtained: advanced military gear, as the game sells its own | Accepted |
| [0018](0018-tick-after-the-game-screen.md) | The mod's tick stays after the game screen's update | Accepted |
| [0019](0019-one-plugin-no-editions.md) | One way in: the mod list's plugin; no editions | Accepted |
| [0020](0020-the-journal.md) | The journal: one diary, validated by normal play | Accepted |
| [0021](0021-texts-in-the-games-text-packs.md) | Texts in the game's own text packs | Accepted |
| [0022](0022-relations-from-the-servers-facts.md) | Relations and creatures' intent decided from the game's facts, where the game decides | Accepted |
| [0023](0023-smart-vision-paints-the-light-maps-characters.md) | Smart vision paints the light map's characters itself | Accepted |
| [0024](0024-the-sonars-zoom-written-for-one-pass.md) | The sonar's zoom, written for one pass and put back in one place | Accepted |
| [0025](0025-the-visor-on-bots.md) | The visor on bots: the game's AI chooses, the visor aims | Accepted |

Format: Status, Context, Decision, Alternatives, Consequences.
