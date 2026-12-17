# ADR-0014 — The Barohaka headset: the mod list's copy needs it worn

- **Status:** Accepted (2026-12-16). Amends ADR-0013 (the package is now synced in multiplayer). Amended by ADR-0015:
  the headset is the public edition's and always required (the setting is gone); the special edition has none. Amended
  by ADR-0017: who sells the headset and how (decision 3's stores and price).
- **Context:** The owner wants the vision (everything behind F4: smart vision, maps, aim assist, marks, free camera) to
  come from gear the character wears, a special-ops headset named Barohaka, bought at the stores. The owner's personal build,
  installed into the game (ADR-0001), must stay as it is: no headset, any server, nothing synced. An item is synced
  content: one item file makes the whole package synced (`ContentPackage.HasMultiplayerSyncedContent`), so a client
  joining a server without the package has it set aside for that session (`ModDownloadScreen`, the client's own list is
  backed up and restored on leaving). A package with a plugin is never downloaded from a server
  (`PluginInfoFile.CanBeDownloadedFromServer` is false): a player without it is offered the Workshop item (it needs
  one), and the game compares packages by hash, which covers the content files and the mod version, not the assemblies.
- **Decision:**
  1. **Two copies, two behaviours, one build.** The copy started from the mod list (`Plugin`) carries the headset; the
     installed copy never does. `Entry` records which copy runs (`Entry.FromModList`).
  2. **The package ships the item.** `content/visor/barohaka.xml` (identifier `barohaka`, named Barohaka Tactical
     Visor, translated in each language) and its texts (`content/visor/texts/<Language>.xml`, the game's 13 languages) go into the package; the
     installer copies only assemblies, so the installed copy never sees them. `plugin.xml` drops
     `notSyncedInMultiplayer`: the package is synced either way, and the assemblies then travel with it.
  3. **The item** is the game's headset made special: headset slot, the same radio, its own art (one texture,
     `content/visor/barohaka.png`, built from `art/visor`; the worn sprite is drawn on the game's head cell at twice its
     resolution, so it fits every head the game has), sold at every store kind (outpost, city, research, military,
     mine), deconstructs to silicon and copper. No fabricator recipe.
  4. **The gate.** The vision's modules (vision, tracers, aim, grenades, map, sonar overlay, free camera, quick menu,
     threats, intel) are registered as gated; the host enables a gated module only while the gate is open. The gate is
     open unless the headset is required: the mod list's copy, the setting "Require the Barohaka headset" on (default),
     and the item loaded. Required, it is open while the controlled character wears an unbroken Barohaka in an equipped
     slot (`Character.HasEquippedItem`); no controlled character closes it. The runtime re-syncs the host when the gate
     flips. Pressing the menu key (F4) with the gate closed shows a short message naming the headset.
  5. **Who runs.** The mod list decides:
     - The plugin marks itself pending in `Init` (process-wide data, as the running mark); the installed copy, which
       the game starts first (right after `HasLoaded`), stays off while a list copy is pending or running.
     - A list copy that starts while the installed one runs stops it first (the running copy leaves its `Stop` in the
       process-wide data).
     - When the list copy is disposed, it clears its mark and, on the client, hands back to the installed copy (the
       game's `BarohakaLoader.Start`) unless the game is exiting or the player's own mod list still holds Barohaka. The
       player's own list is the game's backup while a server's list is in place (`EnabledPackages.BackupPackages`,
       read by reflection, checked by a game test); without a backup the disposal is the player's change. The game
       unloads a package before it updates its list, so the current list cannot answer.
     - A list copy takes over only once its own check passed; a list copy that cannot start (built for another game
       version) clears its mark and hands back, so a stale package never leaves nothing running.
     - So: the mod enabled in the list and a server without it, nothing runs (disable the mod before joining to play
       with the personal build); leaving a server whose list carried Barohaka, the personal build comes back.
  6. **The setting** `General.RequireVisor` (default on) sits above the modules in the settings tab, shown only by the
     mod list's copy.
- **Alternatives:** the item in a second package (the vision then works free on servers without it; the owner chose one
  package); the item in the installed copy too (the owner wants the personal build untouched); a vanilla item as the
  headset (no art, works everywhere, not the gear the owner wants); the installed copy taking over whenever the package drops
  (what runs would depend on the server joined).
- **Consequences:** (+) the personal build is unchanged; (+) on a server with the mod every player can buy the headset;
  (−) the Workshop copy now needs the mod on the server, and every player subscribes to it on the Workshop (the game
  offers it on joining) and allows its code; (−) every release needs a new mod version, since the game's hash does not
  see the assemblies; (−) the requirement is each player's own setting, not the server's; (−) the hand-back reads a
  private game field, so a game update can break it (the game test says so before release).
