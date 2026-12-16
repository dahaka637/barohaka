# Changelog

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
