# 04 — Visual language

> **Normative.** How Barohaka looks and speaks. The goal is an instrument, not a light show: thin, exact, mostly silent,
> and unmistakable when it matters.

## 1. Principles

1. **Quiet by default.** A contact gets corner brackets and, if reachable, one ring. Numbers appear on hover or on lock.
2. **One meaning, one colour.** Colour encodes relationship or state, never decoration.
3. **Lines, not fills.** Strokes of 1.6 px at 1080p (scaled with the game's HUD scale and the player's overlay scale),
   with a one-pixel dark underlay so they read over bright water, flares and explosions.
4. **Motion only for events.** Acquire, lose and "on target" animate briefly; nothing pulses forever.
5. **No chrome.** No glows, gradients, drop-shadow boxes, emoji or decorative icons.

## 2. Palette (`Rendering/Theme`)

| Role | Colour | Use |
|---|---|---|
| Ink | `#E9E4D6` warm bone | neutral marks, lead rings, numbers |
| Hostile | `#FF3B30` signal red | hostile brackets, blocked marks, critical states |
| Lock | `#FFB81C` amber | everything about the locked target |
| Friendly | `#59D6A4` sea green | own crew and allies (maps, sonar) |
| Neutral | `#60B0FF` sky blue | traders, encounter submarines, outposts: never a warm colour, so never read as hostile |
| Wreck | `#A84C42` dull red | neutral wrecks' hulls (and their names on hover) on the map and the sonar overlay, fainter than other hulls: quieter than a hostile ship |
| Steel | `#8FA1AE` steel | terrain lines on the maps, trails of rounds fired by neither side |
| Hazard | `#D7F25A` acid | environmental hazards |

Smart vision has a palette of its own, a night-vision device's: the picture in mint phosphor, and outlines of beings in
red (hostile), sky blue (neutral), green (ally) and grey (dead), the same meanings as the maps, brighter than the HUD's so they read through the
amplified dark. The visor's marks keep one meaning each: magenta for a rebel or traitor (neither friend nor plain
enemy), red for an armed detonator, and for mission targets gold (to fetch or collect), the hostile red (to destroy or kill),
sea green (to rescue) and cyan (to scan or switch on). The infrared aiming laser is blue-green, gold while the lock
follows a target, red over someone on the own side.

Faded marks are premultiplied (`colour * alpha`), matching the game's alpha-blend batch. Opacity steps: 1.0 locked,
0.95 hovered, 0.8 reachable, 0.4 unreachable, 0.22 barrel line.

## 3. Shapes

| Element | Shape |
|---|---|
| Contact | four L-corners around its physical extent, leg = 45 % of the short side, clamped 6–22 px |
| Lead point | ring, radius 7 px; dashed leader from the target's aim point (dash 4, gap 4) |
| On target | solid 5 px dot inside the lead ring (locked target only) |
| Blocked | small × in hostile red at the lead point |
| Barrel line | dashed ink line (dash 10, gap 8) from the muzzle, up to the locked target or 120 m |
| Off-screen | chevron at the screen edge, 30 px margin, pointing at the contact |

### Menus

The free camera's quick menu and the F3 window are drawn by the mod, not with the game's widgets, so they read as the
rest of the HUD:

| Element | Look |
|---|---|
| Window | dark plate (shadow at 92 %), hairline edge and L-corners in the crew's green; the screen behind dimmed |
| Section heading | small capitals in green, a hairline running to the right |
| List, card | sunken well (shadow at 45 %) with faint ink corners; the chosen row amber with a 2 px bar on its left |
| Button | faint plate and corners: ink for plain, amber for the main action, red for a destructive one; a button waiting for its second click pulses amber |
| Filter | its value and a chevron, amber while it filters; its choices open in a pop-up list under it |
| Tag | a slot or a source: its word in the tag's colour on a tinted plate with a bar on its left (cyan worn, amber hands, ink inventory, green source) |
| Hint | after the mouse rests 0.45 s: wrapped text on a dark plate by the cursor |

Every text is measured and shortened with an ellipsis to its room (long ones wrap); buttons take their width from
their longest label, so a label never spills out of its button.

## 4. Motion

| Event | Animation |
|---|---|
| Lock acquired/switched | brackets contract from 1.8× to 1× in 0.2 s (cubic ease-out); one ring expands from the lead point and fades in 0.35 s |
| No target / lock lost | text near the cursor fades out over 0.9 s |
| Locked target hit (its vitality drops) | brackets flash to ink and tighten by 12 %, back to amber in 0.25 s |

## 5. Text

- Game fonts (`GUIStyle.SmallFont` for labels, `MonospacedFont` for diagnostics), so the overlay inherits the player's
  text scale and language support.
- Labels are short words in capitals for states (FOLLOWING, NO SHOT) and plain units for numbers (312 m, 1.4 s).
- Per-frame strings come from `TextCache`; no allocation per frame after warm-up.

### Labels on the world

The visor's labels pinned to things (mission targets, hazards, hostiles' distances, suspects, detonators, armed
grenades' times, names under the cursor) are laid out together each frame (`Rendering/Callouts`; the rules in
`Core/Geometry/Labels`):

- **No label covers another.** The frame's labels share one board, laid out in turn: the vision's hazard tags, names
  and distances, then the intel's detonators, suspects and targets. A label stays where it belongs when it can, else it
  moves away from what it marks (up for a label over its mark, down for one under it) just far enough to clear every
  label in its way, 2 px apart, with a thin leader back to its mark; the armed grenades' times, drawn over the game's
  HUD, come last. Labels over their marks are laid out lowest first (under them, highest first), so a moved label goes
  the way its mark lies and never crosses the one it cleared.
- **The same thing close together is said once.** Labels that say the same (the same kind of target, name and place;
  the same hazard; hostiles' distances; the same suspicion; the same name under the cursor; grenades all within the
  blast's reach of the player, or all out of it) and come within 2 px of each other become one, with how many (`×4`) and
  the distances from the nearest to the farthest (`5–6 m`); grenades show the soonest time. A label covering the mark of
  another of the same (two minerals one over the other) joins it too. Over separate marks (pins, heads, grenades' signs)
  a comb joins them: a bar 6 px over the highest, a tooth down to each. Hazards keep one tag, on the highest zone;
  hostiles one distance, under them all. A group holds until its labels are 16 px apart, so it does not flicker as its
  members move about the edge.
- Off screen, a mission target's arrows for the same name lying the same way keep each its chevron and share one set of
  words between them (the six nearest are shown), and armed grenades' share the soonest time. The words of arrows that
  would still meet move apart into the screen (down at the top edge, up elsewhere), on the same board.
- The aim's own readouts (lock, lead, pipper, a throw's path) are not laid out with them: they follow the cursor and
  the target, and must not move.

## 6. Language

- The game's language is followed (checked every second, so a change applies in play): each of its 13 languages maps
  to one of the 12 files (both Spanish variants to `es`, `Texts.GameLanguages`); any other language, and any key a file
  lacks, falls back to English.
- Every user-facing text lives in `content/lang/<code>.json`; the unit tests fail if a language lacks a key.
- Tone: direct and short. Technical details stay in the console, never in the HUD.
