# 01 — Vision and requirements

> **Normative.** What Barohaka is for, what it must do, and what would make it a failure even if it "works".

## 1. Intent

Barohaka (Barotrauma + Dahaka) is a quality-of-life and tactical-awareness mod for Barotrauma. It succeeds an earlier
private mod, *Dahaka Changes*: the feature ideas carry over, and nothing else does.

One source builds two editions (ADR-0015):

- **Public**, the mod in the game's mod list (Steam Workshop, or the zip). Its vision comes from gear, the Barohaka
  Tactical Visor (ADR-0014), obtained as the game's own advanced military gear (ADR-0017). The item makes the package
  synced in multiplayer: the server needs Barohaka too, and its server part decides the visor's enhanced vision
  (ADR-0016). On a server without it, the game turns the mod off for that session.
- **Special**, the owner's build installed into the game (ADR-0001): no visor, any server, and the training tools. What
  needs the server's help (the F3 menu's commands, the free camera's surroundings, the traitors of ADR-0012) works when
  the host runs Barohaka too, and says so when it does not.

Hostility, between allies included, is always the client's own judgement.

## 2. Goals

| # | Goal | Measured by |
|---|---|---|
| G1 | A lock that puts the round on the target: the barrel follows the lead point without lag or overshoot. | Controller tests (02 §6), in-game scenarios S-A1…S-A6 (06 §4) |
| G2 | A visual language of its own: quiet by default, loud only where it matters, readable in any scene. | docs/04, review checklist |
| G3 | No measurable frame cost in normal play. | Budget NFR-01, profiler overlay |
| G4 | Never break the game: a broken or outdated Barohaka degrades to "off, with the reason". | NFR-03…NFR-05 |
| G5 | Professional engineering: normative docs, ADRs, tests at three levels, reproducible install and restore. | docs/05, docs/06 |

## 3. Non-goals

- Firing for the player. The lock aims (turrets and handheld firearms, ADR-0003); the player pulls the trigger.
- Revealing what the server does not send, except what a server running Barohaka chooses to tell its owner
  (ADR-0010, ADR-0012). Everything else marks data the client already has.
- Changing game balance: damage, rotation speed, reload, spread or physics. The visor is the one exception, and it uses
  the game's own means: its enhanced vision adds to the game's spread stat (ADR-0016), and it is bought, found and
  given as the game's own gear is (ADR-0017).
- macOS, and installing into the game outside Linux: the installer is bash on a pristine copy of the Linux game. Windows
  players use the mod-list package (ADR-0013), whose Windows client is the Linux build retargeted to the Windows
  MonoGame.

## 4. Anti-goals (failure even if it works)

- Fighting the player's hand. The lock commands the weapon through the aim input; the cursor only eases toward a
  followed target, and the player's own movement always wins (ADR-0003, amended).
- Frame drops: the legacy mod lost a third to two thirds of the frame rate. Any feature that costs more than its budget is
  a bug, not a trade-off.
- Visual noise: permanent labels, boxes on everything, glow and gradients. Information appears when it is useful.
- Silent failure: a feature that stops working must say so in the console and in `barohaka` status.

## 5. Functional requirements

### Vision, client (works against a vanilla server unless noted)

| ID | Requirement |
|---|---|
| FR-A1 | While operating a turret or aiming a handheld firearm, hostile contacts within reach get corner brackets; reachable ones get a lead mark. |
| FR-A2 | The lock key (default Mouse4) switches the aimlock mode on and off. On, it follows the contact nearest the cursor, moves to another on its own when the cursor comes clearly nearer to it, and lets a target go when the player pulls away. The lock works only with smart vision on; "Aimlock always on" keeps it on by itself (off by default), the key then doing nothing. |
| FR-A3 | While locked, the barrel follows the lead point of the locked target, compensating the turret spring, the one-tick command delay and the network round trip. |
| FR-A4 | The lock steers through the aim input; the cursor only eases toward a followed target, and the player's movement wins (ADR-0003). |
| FR-A5 | The HUD shows readiness (reload, ammunition, power), obstruction (the own hull named apart), and out-of-range, outside-arc, too-close, outrun and unpredictable reasons. |
| FR-A6 | Hostility follows the game's own rule (`HumanAIController.IsFriendly`); provoked NPCs, and allies who strike the player (for a while after one blow, for the round when persistent, heavy, mutual or deliberate; care never counts), turn hostile; a reset forgives them. Submarines are hostile only with hostile crews, as the opposing team, or once one opens fire on the player's submarine (a turret's round whose line meets its hull, nothing else the round could be meant for on the way). |
| FR-A7 | Weak points: the aim goes to the point of a creature's body where its round does the most expected damage at the weapon's spread (misses cost extra), among the parts in sight. |
| FR-V1 | Smart vision (F; in the special edition Ctrl+L also cycles normal, full light, smart vision): amplified light, outlines of beings through the dark by relation, hazards, and the visor's readouts; off at every spawn. |
| FR-V2 | With smart vision: a handheld firearm's infrared aiming laser; tracers of rounds; grenade fuses, blast reach and the throw's predicted flight among the walls. |
| FR-V3 | With smart vision: armed detonators (time left, contents, blast reach), every mission's targets where they are, rebels of escort missions, and, in the special edition, the round's traitors (ADR-0012, needs Barohaka on the server). |
| FR-S1 | Sonar overlay: terrain, hulls, contacts, round trails and objectives on the sonar display, at its zoom (wider than the game's), only when powered; an encounter submarine shown where it is instead of guessed positions. |
| FR-M1 | Tactical map (M/N, wheel, drag): own position, hulls and rooms (water, fire), damage, crew, contacts, bodies, hazards, objectives; at a turret, the fire-control map with the predicted flight and the target's ghost. |
| FR-T1 | Threat arrows toward off-screen hostiles within 120 m (a mark over those in view), only while the map is open and not at a weapon; intruders in the player's own submarine stand out (full strength, a double chevron). |
| FR-C1 | Special edition: free camera (F4 key, optional and off by default) with submarine markers and a quick menu; character input suspended; everything restored on exit; a sonar station left on entry. |
| FR-C2 | With the free camera off, F4 opens the quick options in a window of their own (the same options by section); character input suspended while it is open, the game never paused. |
| FR-H1 | The public edition ships the Barohaka Tactical Visor (worn in the headset slot; sold as advanced military gear to crews the station trusts, rare loot, and a disembark perk outside the campaign, ADR-0017); every vision module runs only while the controlled character wears it, and the vision's key without it says so. The special edition has no headset; the mod list decides which copy runs (ADR-0014, ADR-0015). |
| FR-K1 | Every key the mod reads is set by pressing it (public: Settings › Mod Settings › Barohaka; special: its settings tab), as in the game's Controls tab (keys, mouse 3–5, Ctrl/Shift/Alt chords). A plain key works whatever modifiers are held (running, crouching); a press goes to the chord that needs most of the held modifiers. |

### Spawn (F3), host, special edition

| ID | Requirement |
|---|---|
| FR-F1 | Catalogue of every loaded item prefab with accent-insensitive multi-word search, categories, sources and favourites. |
| FR-F2 | Multiplayer spawns go through Barohaka's own `f3spawn` console command and the server's permissions (ADR-0011). |
| FR-F3 | Loadouts: save the character's whole equipment (worn, held, carried, nested contents) by name; view, rename, overwrite, delete; equip one, replacing the inventory but the ID card, prosthetics, genetic materials, restraints and mission items (multiplayer: `f3loadout`). |

### Common

| ID | Requirement |
|---|---|
| FR-G1 | Public: the keys and the marks' size and opacity in the game's Mod settings, everything else on F4. Special: a Barohaka tab in Settings with every option (Vision on, Spawn off by default). Apply saves, Cancel discards (ADR-0015). |
| FR-G2 | Every language the game ships, following the game's; English fallback; every text in `content/lang`. |
| FR-G3 | Console command `barohaka` reports each module's state and timing; `barohaka reset` retries failed modules. |

## 6. Non-functional requirements

| ID | Requirement |
|---|---|
| NFR-01 | **Frame budget.** Aim module: mean ≤ 0.15 ms, p95 ≤ 0.4 ms per tick with 10 hostile contacts on a mid-range CPU. No module may allocate on the per-frame path after warm-up, except bounded caches. |
| NFR-02 | **Accuracy.** Against the game's own integrator the solver's round passes within 5 cm of a moving target (unit tests, 400 random scenarios). |
| NFR-03 | **Compatibility check.** Every game member referenced is resolved at load; any missing member keeps Barohaka off with the names listed. |
| NFR-04 | **Isolation.** A failing module trips its own breaker; the others and the game continue. |
| NFR-05 | **Reversibility.** `barohaka restore` returns the game to the captured pristine files; install keeps snapshots and rolls back on failure. |
| NFR-06 | **No hard dependency.** The game starts normally if Barohaka's assemblies are missing or broken (guarded loader). |
| NFR-07 | **Vanilla interoperability.** As a client on a vanilla server, nothing Barohaka does is visible to the server beyond the player's normal aim input. |
