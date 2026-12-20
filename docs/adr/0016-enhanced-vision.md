# ADR-0016 — Enhanced vision: the special vision as the game's own buff, decided where the game decides hits

- **Status:** Accepted (2026-12-16). Amends ADR-0015 (the public package ships a server part again). Amended
  (2026-12-19): the buff follows the visor worn unbroken by anyone alive, player or bot, smart vision on or off; smart
  vision is the night vision and its marks. Decision 3 reads "the visor is worn unbroken and the character is alive",
  and decision 4 is withdrawn: no message carries the vision, the server checks the visor alone.
- **Context:** With the special vision on, hand weapons should spread less, in single player and in multiplayer alike,
  and together with whatever else already narrows a weapon's spread; the player should see that the vision's effects
  are on, without it reading as a medical condition. What the game does (1.15.40.0):
  - `RangedWeapon.GetSpread` gives a hand weapon's spread for its user: from the weapon's `Spread` toward its
    `UnskilledSpread` by the square of the user's skill shortfall, divided by `1 + RangedSpreadReduction`, plus the
    dual-wielding penalty. `Character.GetStatValue` sums that stat from talents, afflictions, worn items, held items and
    saved stats (the Commando talent adds 0.7 while crouched).
  - In multiplayer the server fires every round and sends each client its launch, the spread already in the rotation
    (`Projectile.ClientEventRead`): only the server's spread reaches a target or anyone's screen.
  - The special vision is a state of the player's own game. The game's plugin networking (`IGameNetwork`) carries a
    plugin's typed messages from a client to the server, tagged with the content package's hash, so a client's and a
    server's assembly of the same package address each other. A plugin with a client and a server part is synced in
    multiplayer (`PluginInfoFile`): a server that has the mod runs its part, every player the same build.
  - `Character.ResetTalents` (a talent respec) clears every stat changed with `Character.ChangeStat`.
  - Where an affliction shows: the status icons by the health bar and the health window wait for `ShowIconThreshold`
    (the player's own) or `ShowIconToOthersThreshold`; the health scanner for `ShowInHealthScannerThreshold`; the clinic
    for the lower of those two. The health window places an affliction that is not a limb's on its `IndicatorLimb`, and
    leaves out one whose indicator limb is `None` (it filters `IndicatorLimb != LimbType.None`; no body part matches it).
    `CharacterHealth.Save` skips an affliction marked `resetbetweenrounds`.
- **Decision:**
  1. **Enhanced vision, the game's own buff.** An affliction of the visor's content (`barohaka_enhancedvision`,
     content/visor/afflictions.xml): a buff, not limb-specific, of a type of its own, never decaying and never saved
     with a character between rounds (`resetbetweenrounds`: a round's buff cannot outlive the mod's code in a campaign
     save). Among what the vision gives, its one effect over its whole strength adds a flat `RangedSpreadReduction`
     (2.0: a third of the spread on its own); the game sums it with every other source, so skill, talents and the rest stack
     with it as they stack with each other, and the game's crosshair and the aim's own spread model (`WeaponProbe`) read
     it like any other.
  2. **Shown to its player alone, as a status, not a condition:** its icon by the health bar, with its name and
     description (13 languages), on no body part in the health window (`indicatorlimb="None"`), and to no one else, no
     health scanner and no clinic (`ShowIconToOthersThreshold`, `ShowInHealthScannerThreshold` above its strength).
     Its icon is drawn in the game's style for buffs by tools/art/vision_icon.py: the shield nearly every buff shares
     (measured on the game's own: outline, rim and field widths), and on it a bold eye with a four-pointed glint, in grey
     the game's buff green tints.
  3. **Given and taken where the game decides health:** the server in multiplayer (`EnhancedVisionAuthority`), the game
     itself alone (`EnhancedVisionModule`). Both apply one rule (`EnhancedVision`), read again every tick: the buff
     while the player's special vision is on (the vision running in smart vision, not merely set to it), the visor is
     worn unbroken and the character is alive; away from every other character. A change is sent with the character's
     next position update (`HealthUpdateInterval = 0`, as the game does for important changes). The server's handler and
     hooks (`PluginOnPostUpdateDelegate`, `PluginRoundEndedDelegate`) are registered once per load of the plugin and
     reach whichever authority runs, since the game keeps them for the whole load (in 1.15.40.0 `DeregisterHook`
     removes nothing).
  4. **The special vision reaches the server through the game's plugin networking:** one message kind
     (`PluginNet.Header.Sight`, `SightMessage { On }`), sent by the player's game on every change and again for each
     new character (a new round, a respawn), and when it stops. The server keeps one state per player and forgets it
     when the player leaves and when the round ends. It checks the visor itself: the message alone grants nothing.
  5. **The public package ships the server part** (`bin/Server/Barohaka.Server.dll`, no platform: the server has no
     MonoGame), listed with the clients in plugin.xml, so the game syncs the plugin. The packager refuses a server part
     of the special edition. The server part runs only where the game's plugin loader runs it (the official services);
     an installed copy has none, and there no player gets the buff.
- **Alternatives:** patching `GetSpread` (a multiplier outside the game's sum: it would not stack as every other
  source does, and it bypasses the game's own model of spread); `Character.ChangeStat`, as talents do (a respec clears
  it under the mod's feet); a stat on the worn visor (`Wearable` stat values: on whether or not the vision is); a hidden
  control on the item as a channel, or console lines (not what those are for); single player only (not the feature);
  the buff shown in the health window (it is the vision's state, not a condition to treat).
- **Consequences:** (+) one rule, decided where the game decides, stacking with everything as the game does; (+) no
  edit to any game method for the effect, only the game's content, stats and plugin services; (+) whatever ends the
  rule ends the buff within a tick, the mod takes it from everyone when it stops, and no save keeps it; (−) the public
  package runs code on servers that have the mod (synced plugin: every player runs the same build); (−) multiplayer
  behaviour can only be checked on a server with the mod (the game tests check the content, the message on the game's
  own serializer from the client's build to the server's, and the headers on both sides).
- **Later (3.0.0), turrets:** the same buff adds 25 to the weapons skill (`WeaponsSkillBonus`, the stat
  `Character.GetSkillLevel` adds to the skill, as the captain's Deputy buff adds 20). A turret takes its spring and top
  speed from that skill, on the server that fires and on the operator's game alike, so its handling improves without
  touching the turret. Considered: a much larger bonus only while the aimlock steers, the lock told to the server with
  the vision. Rejected: the server and the operator's game would switch springs at different ticks, and the lock's
  inverted commands would overshoot on the server's barrel, where the shot leaves; a firmer pull in the lock's own
  controller (`BarrelController.Gain` 14 → 25, client only) gives it most of that.
- **Later (3.0.0), the helm:** the buff also adds 20 to the helm skill (`HelmSkillBonus`, as much as the Deputy gives),
  the smart sonar's eyes on the helm. `Steering` takes from that skill how fast the helm answers the stick
  (`10 / (1 − s)²` a second, `s = lerp(0.2, 1, skill / 100)`) and the autopilot's top speed (`lerp(50 %, 100 %, skill /
  100)`), on the server and the player's game alike, as the skill is read there.
