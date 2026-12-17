# ADR-0023 — Smart vision paints the light map's characters itself

- **Status:** Accepted (2026-12-17). Proof P3 of the 3.0 rewrite, failed.
- **Context:** The game's light map first draws the level's own light, then fills every visible room with the room's
  ambient light (black unless the map maker set one), then paints each character inside a room in that same light and
  every item it holds black (`LightManager.RenderLightMap`, its local `DrawCharacters`, 1.15.40.0). Smart vision lights
  the rooms, so a character left in the room's black would stand dark in a lit room. The 2.0.x painted the rooms from a
  postfix on `GetVisibleHulls` and the characters from a prefix on the local function. P3 asked whether raising each
  visible room's `AmbientLight` for the length of `RenderLightMap` could replace that prefix.
- **Finding:** it cannot keep the picture. Raised room light would light the limbs, but the game paints held items with
  `Color.Black` whatever the room's light, so a held weapon or tool would show as a black shape in a lit room; the 2.0.x
  paints them in the vision's light. Writing the rooms' `AmbientLight` also touches data the game saves with the
  submarine, which a throw between the two writes would leave changed.
- **Decision:** the character pass stays a prefix on the local `DrawCharacters`, and the rooms' fill a postfix on
  `GetVisibleHulls` that paints them into the light map's open batch and hands the game no rooms to fill. Both go through
  the runtime's `WorldPainting`, which reaches the painter through the feature host: with smart vision off, paused by
  its breaker or throwing, the game draws its own way. No room's data is written.
- **Consequences:** one hook on a compiler-named local function (`<RenderLightMap>g__DrawCharacters`), found by its
  prefix and checked by the game tests on every game version (`HooksAndBindings_TargetsResolve`).
