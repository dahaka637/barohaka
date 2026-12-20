# Changelog

## 3.4.0 (2026-12-19)

- The visor worn is enough for enhanced vision and the infrared laser: smart vision is now the night vision with its
  outlines and marks (and the tracers, grenades and intelligence drawn on them). The buff goes to everyone wearing an
  unbroken visor, players and bots alike, decided by the server.
- The quick options (F4) gain an Infrared laser choice: Both (the default, with smart vision on or off), Smart vision
  (only through it) or Off. The Hand weapon line option, a dashed barrel line for when the laser was off, is gone.
- Through smart vision the hand weapon crosshair gets a dark outline and the infrared laser a dark edge with a paler
  core, so both stand out from the night vision's bright green.
- A feature that keeps failing is never turned off for the session any more: it pauses, twice as long each time up to
  five minutes, comes back by itself, and starts clean each round. The Modules stopped after errors row is gone from
  the quick options.

## 3.3.0 (2026-12-19)

- The aimlock works with the visor worn, smart vision on or off. Its strip shows on or off with the lock's own key, and
  the ring where a target is taken shows while it searches either way. The infrared laser still comes with smart
  vision.
- A crewmate used as a shield no longer moves the aimlock off a target's head. Which parts of a target show was tested
  from your shoulder, so a body between it and the barrel hid the head and the lock took an arm; the game launches the
  round from the barrel past any body there (only a wall, a door or the level before the barrel sends it back), and the
  test now starts where the round does.

## 3.2.0 (2026-12-19)

- Works with the Real Sonar mod. Its pings, which that mod sends as an explosion as wide as the sonar's range from the
  navigation terminal, were drawn as a huge blast with an orange square over the submarine. On the map a ping is now one
  faint wave out to the sonar's range, fainter as the ping weakens and outside a directional ping's cone. It passes
  around the rooms it cannot reach and through the water it does, and that water glows a moment as the wave passes:
  water deep enough to swim in that reaches the sea through a breach, as Real Sonar decides it with its default
  settings. The sonar's own display keeps only the game's ping.
- Explosions on the map and the sonar: the core is a small round glow instead of a square, the rings are cut at the
  display's edge instead of spilling over it, and an explosion that harms nothing, such as the flash every turret fires
  with each shot, shows as a small impact ring instead of a blast around the turret.
- The infrared laser, and a hand weapon's dotted path in open water, leave from the barrel's muzzle, where the game
  spawns the round, and meet the shot where it lands.
- On the sonar and the map a creature keeps its real shape on a display half again as wide before turning into a mark,
  and hovering a being shows its name.
- A key pressed without the visor no longer shows a note: it does nothing.

## 3.1.0 (2026-12-17)

- The aim's red corner brackets and edge chevrons mark only hostiles, also with the aim set to all targets: a crewmate
  no longer looks like an enemy. With smart vision on the brackets give way to the vision's own boxes on people and
  creatures (a hostile submarine keeps them), and Enemy brackets in the quick options (F4) turns them off. The followed
  target keeps its amber brackets. The cross on a contact whose shot is blocked, and a submarine's hull ghost, are red
  only on hostiles and blue on anyone else.
- The infrared laser (and a held weapon's other lines) stays on the barrel through a fast turn. The game draws a held
  weapon between its last two physics steps and the laser stood at the newest, up to a tick ahead and stepping at 60 Hz
  on a faster screen; it is now carried each frame to where the weapon is drawn.
- The aimlock no longer moves your mouse: it steers only the weapon or the turret. It has one area around the cursor,
  set with a slider in the quick options (F4): a target inside it is locked, and let go when it leaves it (never while
  you fire). The area reaches the target's body and the whole path to its lead mark, so aiming ahead where the prediction
  says keeps the lock. While a target is followed, another passing under a still cursor does not take the lock; moving
  the mouse onto it does. A faint ring around the cursor shows the area while the lock searches.
- The quick options (F4) gain an Aimlock section: its key, set there as on the Mod settings page (the same setting),
  Aimlock always on, and the lock area apart for hand weapons and for turrets. A new Prediction reach choice sets how far
  the aim predicts and locks: the round's reach (as before, targets off screen through their marker at the edge) or the
  sight limit (only targets on screen; one that leaves it is let go after a moment).

## 3.0.0 (2026-12-17)

A rewrite. Everything 2.0.1 did, on a new foundation, with these changes for the player:

- Hostility is decided where the game decides it. The server (or, alone, your own game) reads the game's own verdicts,
  each NPC's combat objective and the blows the game confirms, and sends each player what it sees. An NPC that only
  aims at you is no longer marked hostile; one that comes at you is. A grudge from blows is certain with a weapon in
  hand and only presumed from a turret's round or a blast, so one stray hit is forgiven. Forgive in the quick options
  clears it, also on a server.
- What a creature is after comes from the same place. One after you or your submarine counts in the target suggestion as
  coming in at full speed even while it circles, its threat arrow is drawn at full strength, and smart vision puts a
  small chevron over it; one after something else no longer outranks it just by swimming your way.
- Every text on the HUD is laid out once per frame: none covers another or a panel. Labels that say the same thing close
  together join into one ("×4", distances as a span); the others step aside with a thin line to what they mark.
- The aimlock leads creatures as tracking filters do. A latched creature (stuck on a hull or a wall) is led by what it
  clings to, read from the game's own weld, so its flailing no longer swings the lead. A free creature is led at the
  velocity its own AI drives its body at, so the swing of its limbs as it swims no longer shakes the lead (replayed on 31
  recorded creatures, the error half a second ahead fell from 0.24 to 0.14 m at the median); where it is comes from two
  models at once, swimming and thrashing, so flailing is aimed at its middle, and an animal's acceleration is not
  extrapolated over the flight. Submarines are led as before.
- Sinking rounds (coilgun, railgun, flak) are solved more steadily: each tick's search starts from the last answer, keeps
  the target bracketed until it closes, and says out of range when no angle reaches it instead of giving up. The turret
  rides through a moment without a solution on the last lead and waits at the edge of its arc for a lead that left it,
  instead of stopping wherever the blink found it.
- Turrets handle better with smart vision on. The "Enhanced vision" buff also adds 25 to your weapons skill, as the
  captain's Deputy adds 20, and a turret takes its spring and top speed from that skill, on the server that fires as on
  your screen. At weapons 50 a flick overshoots 10 % instead of 14 %, settles in 1.1 s instead of 1.65 and turns at
  5.4 rad/s instead of 4.5; a starting crew member at 25 turns more than twice as fast. Like the Deputy's, the skill
  counts wherever the game reads it. The aimlock pulls the barrel onto the lead more firmly: a 20° correction settles in
  0.17 s instead of 0.27, still without overshooting.
- The same buff adds 20 to the helm skill, as the Deputy does: the smart sonar's eyes on the helm. The helm answers the
  stick faster (a crew member at helm 7.5 reaches full thrust from rest in 3.4 s instead of 5.5, a captain at 45 in
  0.8 s instead of 1.9) and the autopilot runs faster (64 % of full speed instead of 54 %, 83 % instead of 73 %).
- Bots use the visor. A bot wearing it has enhanced vision (it has no vision to switch on: worn is on), so it spreads
  less with hand weapons and handles turrets better. At a turret its aim becomes the aimlock's: the game's AI still
  chooses the target, the ammunition and when to fire, but the bot leads with the round's real flight and the
  submarine's motion, aims at weak points, reaches half again the turret's range and holds back a shot that would miss.
  The game's own turret AI leads linearly, capped at 10 m and scaled by skill (a crew member at weapons 20 applies 35 %
  of it), and guesses a heavy round's speed far too low. In a simulation of the game's own order with real rounds, a
  coilgun bot hit a creature crossing at 30 m with none of its rounds without the visor and with all of them with it.
  With a hand weapon it leads its enemy and aims at weak points too. Nothing of the game's AI is replaced, so mods that
  change it keep working.
- Arrows at the screen's edge toward hostiles off screen join into one with how many where they would cover one
  another: a pack off to one side was a smear of chevrons.
- Reloading between shots reads RELOADING 0.8 s. A shot blocked by an outpost, a wreck or another structure names it,
  instead of OWN HULL; a hand weapon blocked by a wall inside your own submarine just reads Blocked.
- The quick options gain a button that restarts modules stopped after errors (what `barohaka reset` does in the
  console), for players without a console on a server. Restarting now takes effect at once.
- Escape closes the quick options without opening the pause menu; a key being set on the settings page is cancelled by
  Escape without closing the Settings menu.
- The Mod settings page is built with the game's own widgets and is saved the moment you apply it, also from the main
  menu.
- The map panel and the aimlock's strip shrink to fit a short screen at the largest overlay size.
- Smart vision starts off with every new life and nothing of it is written to disk; the switch sounds travel with the
  mod as files. Turning it off in multiplayer puts back the server's line of sight, not your own setting.
- Quitting to the main menu mid-round turns everything off as a round end does: nothing of the vision or the HUD stays
  over the editors.
- The sonar's widening writes the game's zoom only for the moment it draws and always puts it back, so the server always
  gets the real zoom.
- The `barohaka` console command reports each module's state and timing. One journal file replaces the separate aim and
  throw logs and keeps only what a bug report needs: the versions, each round, modules turning on or off, and errors.

For developers: one plugin with no editions (the special edition's tools moved out), a pure core with 301 tests,
33 tests against the game's own assemblies and content, every game member the mod reads bound in one place and checked
on start, and features that never cite each other. See [the developer notes](docs/README.md).

## 2.0.1 (2026-12-16)

- The Barohaka headset lying on the floor looks as it does when worn (side view, earcup and visor), as the game's own
  headset does, not like its inventory icon.
- The map draws structures as floor plans: walls at their real thickness and slant in the colour of what the structure
  is to you, platforms and stairs as fine lines, dark rooms with the water in them, and every door and hatch by its state
  (closed as a light bar, open as a faint frame, broken in orange). Outposts, ruins, wrecks and other ships get theirs too,
  not just your submarine; zoomed out, each is its outline. Everything stays put on the submarine as it moves (it was
  redrawn ten times a second and trembled).
- Creatures and people on the map and the sonar show their real shape and pose, limb by limb with a thin edge in their
  colour, when they are big enough on screen to read; smaller ones keep their ring or dot.
- Zones on the sonar and the map: contamination and gas have spores drifting up inside them, currents have ripples
  running with the flow over their whole area, and webs are drawn hanging where the web is, as strands that sway a
  little (they were a small circle away from it). A current was drawn twice (the game gives it one zone for the
  submarine and one for divers).
- Faded colours on the sonar no longer come out brighter and paler than on the map.
- Damage on your submarine's map is drawn clean: each damaged wall section is painted over the wall from yellow through
  a strong orange to a burnt, almost black orange when it is gone, and a hole is a dark gap in that colour (the orange
  marks with blue crosses are gone). The doorless passages between rooms are no longer marked as breaches: only holes
  that damage opened are.
- Beings show their shape from much farther away; a small one keeps more of its colour so it still reads at a glance.
- On the fire-control map, the suggested or locked target's frame is four short, faint corners instead of a box.
- While dragging the map, the wheel zooms it wherever the mouse is.
- Closed doors (smart vision) and the map's doors leave out duct blocks and the sealed doors of outpost modules left
  unjoined, inside their walls: they are not doors you can pass.
- The target the aim guide suggests is chosen, not just the nearest to the cursor. With the cursor on no target it
  weighs how long a shot takes (turning the weapon onto it, the round's flight), how soon it reaches your submarine (or
  you, with a hand weapon) at the speed it comes, a blocked line of fire, how hurt it is and whether it is inside your
  submarine. A target you just let go is passed over for a few seconds, and the suggestion only moves to one clearly
  better. With the cursor on a target, the guide shows that one, as before: it is what the lock takes.
- With a round that ignores armor (Enhanced Armaments' depleted uranium railgun shell) the aimlock went for a
  mudraptor's tail. Its plates then count like the rest of the body and cover the head, so every point on it did the
  same damage, and the first one found won: the tip of the tail, the part a moving body is missed by first. Points
  that score alike now go to the middle of the body.
- The weapon's reload between shots reads as such: RELOADING (it said RELOAD, which reads as an order to reload, as if
  the weapon were empty), and the same in the languages where it was as ambiguous.
- At a turret, a round that explodes only on contact (the explosive coilgun bolt, the railgun's shells, the pulse laser)
  is no longer aimed between two monsters side by side to catch both in its blast: it passed between them and met
  nothing. It goes into the target's body, and the blast still takes those near it. The flak, which bursts by itself,
  is still aimed at the group's centre.
- Fewer marks on top of each other with smart vision on. The threat mark over a hostile's head (a triangle, a diamond
  for people) is no longer drawn there: the vision's brackets already mark every hostile in view, and the mark landed
  on a mission target's label. A mission target's label now keeps clear of the aimlock's words by the target (its
  state, distance, flight time, why it cannot be hit). The crosshair on a mission target has its fourth arm.
- Smart vision marks closed doors and hatches: a faint steel fill and a thin edge over the part of the panel that
  blocks, shrinking as it opens and gone when open, so a closed one is no longer mistaken for an open one. A broken door
  gets none. Off by default: Closed doors, in the quick options (F4) and the settings.
- The warning that a blast reaches you no longer speaks of your submarine: it shows inside any structure (an outpost,
  a wreck), so it now says the blast can damage the structure you are in.
- The aimlock holds a hand weapon steady. It aimed from where the muzzle was at each moment, and the game moves a held
  weapon by the hand, which trails and swings while the weapon turns: up close the aim chased that swing and the weapon
  kept going back and forth. It now aims the way you would with the mouse, from where the game measures your aim
  straight through the point, so it no longer jumps between the waist and the feet at one distance, or points at the
  feet with a shotgun.
- Up close it no longer jumps between parts of the body with you and the target standing still.
- It goes for the head whenever a round there does at least four fifths of the best part's damage (a helmet halves it):
  before, a bare waist won by a tenth. A head armor makes far worse still gives way to what is unprotected.
- It keeps the target through a burst. Someone your burst knocks down stays the target while you keep firing, until
  dead: before, the aimlock let go the moment they went down and jumped to someone else. At arm's length the wall
  behind the target no longer reads as blocking it. A moment without a shot, or the aim key reading as released, no
  longer lets it go.
- It no longer lets go of a target standing still while you hold the aim on it. It measured how far you pulled the mouse
  away by summing its movement every tick, less its own pull on the cursor, and what was left over added up into a
  release. Now it lets go only when you keep the cursor well off the target (about the width of a body away), never
  while you fire.
- The aim log says why a lock was lost: blocked, no shot, dead, down, removed or no longer seen.
- Every change of point is written to aim-log.txt with the damage on each part.
- In multiplayer the aimlock no longer switches itself off and on during automatic fire (the AIMLOCK ON strip blinking,
  the target let go), with a target or without. Weapons whose magazine makes each round as you fire (the assault rifle,
  SMG and HMG, the SCP mod's rifles) hold no round on your side between shots until the server sends the next one, and
  the aimlock took that for an empty weapon. It now reads the round from the magazine meanwhile. Single player never
  had it.
- The aim log says when the mode waits (switched off until it can work again) and why.

## 2.0.0 (2026-12-16)

- The Barohaka Tactical Visor: a smart combat visor worn in the headset slot. The vision and everything on F4 work only
  while you wear it. It has its own art: graphite earcup with the mod's reticle, dark visor glass, two straps (one over
  the forehead, one round the back of the head), antenna and mic.
- The visor is advanced military gear, sold to crews the station's faction trusts. From the start, each colony's and
  military outpost's armory has one for the whole campaign (3000 marks, 25 reputation); from the Europan Ridge on,
  military outposts' merchants keep it in stock (2250 marks, 40 reputation). Now and then one turns up in the security
  cabinet of a wreck, a pirate submarine or an abandoned outpost. In mission and PvP rounds, the host's "Barohaka
  Visors" perk (Armory, 3 points) puts one aboard for each player.
- Because the visor is an item, the mod is now synced in multiplayer. The server and every player need Barohaka, on
  the same version: a player without it is offered the Workshop item when joining. On a server without it, the game
  turns it off for that session. On the server the mod runs only the visor's enhanced vision (below).
- Options moved. The keys and the size and opacity of the marks are in Settings › Mod Settings › Barohaka (the
  Barohaka tab is gone); everything else is on F4. Keys are set by pressing them, as in the game's Controls tab, and
  Ctrl, Shift and Alt combinations work.
- Gone: the spawn menu (F3), the free camera, full light (F switches between normal and smart vision), marking
  traitors, the module timing overlay and the language choice (the mod follows the game's).
- The aimlock works only with smart vision on, and needs no switch: its key turns it on and off, or "Aimlock always on"
  (F4) keeps it on by itself. Network delay compensation and aiming at weak points are always on.
- Turret zoom: 1×, 1.25×, 1.5×, 2× and 4× over the turret's own view, upgrades included. New on F4: hand weapon zoom,
  1.25×, 1.5× (the default), 2× or 2.5× over how far the weapon already lets you aim (a scoped rifle reaches farther
  than a pistol).
- The aimlock aims at whatever part of a creature or person shows. With the head behind a wall or another creature it
  goes for the body, and a part whose centre is hidden is still aimed at by the edge that shows; the target is let go
  only when nothing of it can be hit. It aims where the round meets the body, so from below a hatch with only the feet
  showing it aims at the feet, not at the waist behind the ceiling. A creature showing just its flank through a breach
  can be aimed at too.
- Hand weapons aim more precisely. The game turns a held gun from your shoulders, not from its muzzle, so the lead mark
  missed by the gun's offset (several centimetres, a head's width up close); it now accounts for that, and for the gun's
  own turn, including the wobble of injured hands. The aimlock also makes up for the game easing the gun's turn, so it
  is on the target when the round leaves, not a few hundredths of a second behind. A harpoon fired from a dry room
  through a breach falls only while it is in the air and flies straight once in the water, and the aim follows it.
  Aiming at someone close and overhead no longer swings the weapon: the muzzle turns with the arm in the aim's
  solution, the character keeps the way it faces until the target is clearly on the other side, and a target within
  the barrel's reach is shot at point blank.
- With a hand weapon on a target, the aimlock moves to a better point of the body (from the chest to the head as it
  comes into view) in a fifth of a second, the way a hand would, instead of jumping there, when every shot on the way
  would still hit. When the point it held goes behind something, it still moves at once.
- The visor's labels no longer pile up. Things of the same kind close together (a nest's eggs, a mining mission's
  minerals, a pack of hostiles, grenades on the floor) share one label, such as "DESTROY Crawler Egg ×4" over "5–6 m",
  joined to each mark; grenades show the soonest time. Other labels that would cover each other move apart, with a
  thin line back to what they mark. Off screen, targets with the same name in the same direction keep their arrows and
  share one label.
- Enhanced vision: with smart vision on, the visor's wearer has the "Enhanced vision" buff, shown by the health bar to
  you alone (not in the health window, not to others, not on a health scanner). Among its effects, hand weapons spread
  a third as much, any weapon, modded ones too. It is the game's own spread stat, so it adds to your skill and talents the
  way they add to each other: a Commando crouching with enhanced vision steadies even more. It works in multiplayer, decided
  by the server like every hit: a server with Barohaka runs it.
- The threat arrows show only with the map open.
- Smart vision's switch sound plays the first time you turn it on (the first switch was silent).
- Hostile is red and neutral is blue on every display (smart vision outlines included); orange is gone. Wrecks keep
  their own dull red on the map and sonar.
- A neutral submarine (transports, patrols, the other encounter subs) stays neutral: the fire-control map no longer
  frames it and the aimlock no longer takes it. Someone aboard the mod judged hostile marks only that person. The
  submarine turns hostile when the game itself holds its crew hostile, or when it opens fire on yours (also in
  multiplayer, where the game never tells a client that an NPC crew turned on you). A round aimed at a creature on your
  hull doesn't count.
- Submarines on the map and sonar show their mission's name (for example "Incoming outpost assault"), so a submarine
  heading for your outpost reads as the enemy it is.
- Fixes from the release review:
  - With a hand weapon, after using a turret, the aim no longer keeps the turret's last target as its focus (the target
    under the cursor lost its weak point and drew a stray sight mark); the target followed by the aimlock is always the
    focus.
  - Smart vision turns off at the start of a round and after a respawn in the published mod too, as it already did in
    the owner's build; it no longer comes back on by itself, with the enhanced vision buff.
  - The visor's marks go off the moment smart vision does, not a quarter of a second later.
  - Labels are measured again when the game's text scale changes, so they no longer overlap or sit off centre.
  - If the vision stops on an error, the game's own lighting comes back while it is paused.
  - The game's sonar keeps its own guesses of an encounter submarine while Barohaka's sonar overlay is off or paused.
  - The map's range reads in your language's unit; in Mod Settings the F4 key is named "Quick options".
  - Less work per frame in the map, the sonar and the aim (no garbage on the hot paths).
- Built for Barotrauma 1.15.40.0.

## 1.1.0 (2026-12-15)

- Loads as a regular mod from the mod list (Steam Workshop, or the zip in Releases).

## 1.0.0 (2026-12-15)

- First release.
