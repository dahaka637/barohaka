# 07 — Roadmap

> Informative. What is done, what comes next and why. Each item goes through the change process of docs/05 §8.

## Done (1.0)

- **Aim:** prediction and lock for every vanilla turret and handheld firearm, weak points, area aim for bursting rounds,
  the fire-control map with the predicted flight and the target hull's ghost, obstruction with the own hull named apart,
  turret zoom, network round-trip compensation.
- **Smart vision:** amplified light with the device's grain, outlines through the dark by relation, hazards, the visor's
  panel; infrared aiming laser, tracers, grenade fuses and throw prediction among the walls; intel: armed detonators,
  every mission's targets, rebels and traitors.
- **Hostility:** the game's rule, provoked NPCs, and allies who strike the player (cooldown, lasting when persistent,
  heavy, mutual or deliberate; care never counts; reset from the free camera's menu).
- **Map and sonar:** terrain, rooms, water, fire, damage, doors, crew, contacts, bodies, hazards, objectives, round
  trails; wheel zoom, drag, fade under threats; sonar overlay wider than the game's, encounter submarines shown as they are.
- **Free camera** with submarine markers and a quick menu; **threat arrows**.
- **F3:** item catalogue and loadouts, through the mod's own server commands.
- **Engineering:** guarded loader and installer (baseline, stage, snapshots, restore, migration from the former name),
  verified bindings, breakers, profiler, four test levels, translations into every language the game ships.

## Done (2.0)

- **Mod list (1.1):** Barohaka as a mod in the game's mod list, Linux and Windows (ADR-0013).
- **The visor and two editions:** the public edition's vision comes from the Barohaka Tactical Visor (ADR-0014,
  ADR-0015), whose enhanced vision the server part decides (ADR-0016); it is obtained as the game's own advanced
  military gear: the armory and the military merchant, rare loot, a disembark perk (ADR-0017). Its options are in the
  game's Mod settings and the F4 menu; the special edition keeps the training tools.
- **Aim:** whatever part of a body shows is aimed at, by the surface the round meets; a held weapon turns about the
  shoulder; the lead mark lies on the cursor's line; with a hand weapon the aim eases between points of the same body;
  hand weapon zoom.
- **Labels:** one board per frame, so no label covers another; labels saying the same thing close together join.

## Next

Found in the 1.0 review and left for later on purpose (each is safe as it is; none blocks play):

1. **Terrain level of detail** for very wide map and sonar views (one chord per edge, cells as boxes when tiny).
2. **Scenario coverage** for smart vision, the visor's intel, loadouts and hostility between allies (today covered by
   unit tests and play).

Ideas discussed and not scheduled (2026-12-16): a bot wearing the visor gets enhanced vision; an arrow back to the
submarine while diving; a marker shared between visor wearers; host rules for the aimlock on a server; a card with the
keys the first time the visor is worn; the visor vulnerable to EMP (whether content alone can do it is not known).

## Not planned

- Firing for the player (docs/01 §3).
- macOS, and the installed copy outside Linux (docs/01 §3); Windows runs the mod-list package (ADR-0013).
- Any feature that needs the server to send what it does not already send, except what a server running Barohaka
  tells its owner and trusted players (ADR-0010, ADR-0012).
