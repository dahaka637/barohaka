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

## Next

Found in the 1.0 review and left for later on purpose (each is safe as it is; none blocks play):

1. **Terrain level of detail** for very wide map and sonar views (one chord per edge, cells as boxes when tiny).
2. **Scenario coverage** for smart vision, the visor's intel, loadouts and hostility between allies (today covered by
   unit tests and play).

## Not planned

- Firing for the player (docs/01 §3).
- macOS, and the installed copy outside Linux (docs/01 §3); Windows runs the mod-list package (ADR-0013).
- Any feature that needs the server to send what it does not already send, except what a server running Barohaka
  tells its owner and trusted players (ADR-0010, ADR-0012).
