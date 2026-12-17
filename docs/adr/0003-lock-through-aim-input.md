# ADR-0003 — Lock through the character's aim input, never the mouse

- **Status:** Accepted (2026-12-14).
- **Context:** The legacy "magnet" moved the OS cursor, counted pixels of player pull to release, and blended forces; it
  fought the player's hand and accumulated thresholds. In the game, a turret follows the operating character's
  `CursorPosition`; the client sends only the resulting angle (`intAim`), and the server rebuilds the cursor from it.
- **Decision:** While locked, a postfix on `Character.UpdateLocalCursor` sets the local character's `CursorPosition` on the
  ray from the barrel pivot at the commanded angle — exactly what the game's own AI gunners do. The OS cursor, the
  player's crosshair and `PlayerInput` are never touched. The command comes from `BarrelController` (03 §5).
- **Alternatives:** moving the mouse (fights the player, breaks on menus); rotating the barrel directly (desyncs with the
  server, which simulates the turret itself); a soft magnet (cannot be precise by construction).
- **Amendment (2026-12-14):** a lock steers until the player releases it or the target is lost. Without a reachable lead the
  barrel waits on the best reachable angle; handing the barrel back to the player's cursor made it swing away and back
  when a target briefly left the arc (seen in the scenario).
- **Amendment (0.4.16, at the player's request):** while the aimlock follows a target, the player's cursor also eases
  gently toward the target's marker (at most a few pixels a tick, and never while a menu is open), so the hand keeps up
  with a moving target instead of drifting off it. The barrel is still steered only through the aim input above; the
  player's own movement always wins; the target is let go when the cursor stays well off it (03 §6), never by summing the mouse's travel, which the ease made unreliable. The anti-goal stays:
  the lock never fights the player's hand.
- **Amendment (0.4.24):** handheld firearms get the same lock, through the same aim input.
- **Amendment (2026-12-16, recording 0.4.13):** the first amendment's waiting on the best reachable angle no longer
  holds. With no shot at the followed target the barrel is the player's again, and the target is dropped after 0.25 s
  (`AimAssist.LostGrace`, 03 §6).
- **Amendment (2026-12-17, at the player's request):** the 0.4.16 ease is gone: nothing moves the mouse while the lock
  follows. The lock has one area around the cursor, the player's setting (quick options, a slider): a target inside it
  is taken, one out of it for 0.15 s is let go (never while firing; a 10 % margin keeps its edge from flickering). The
  area is measured to the target's body or anywhere on the path from it to its lead mark, and its angle to the arc
  between the two, so aiming where the prediction says keeps the target. A switch to another target needs the player's
  hand to move: one passing a resting cursor takes nothing.
- **Consequences:** (+) works against a vanilla server: the server sees ordinary aim input; (+) precise by design;
  (−) the player's crosshair and the barrel diverge while locked — the HUD shows the barrel line and the lock state.
