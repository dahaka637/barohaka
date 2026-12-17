# ADR-0025 — The visor on bots: the game's AI chooses, the visor aims

- **Status:** Accepted (2026-12-17). Extends ADR-0016 (enhanced vision) to bots.
- **Context:** A bot can wear the visor, and equipping a crew with it is expensive, so it has to be worth it: a bot at a
  turret should aim as well as the player's aimlock, without breaking mods that change the AI. What the game does
  (1.15.40.0):
  - `Turret.CrewAIOperate` (the bot's operate objective, every AI update) chooses the target among characters and
    `Item.TurretTargetItems` by priority and distance up to 100 m, fires only within `AIRange ×` the round's
    `OffsetOnSelectedMultiplier` (35 m by default) and forgets a target past it. It aims at the nearest limb and leads
    linearly (collider velocity × distance / round speed, no gravity, no drag, not the own submarine's motion, capped at
    10 m), scaled by the operator's degree of success: a crew member with weapons 20 applies 35 % of that lead
    (the raw degree of success, (skill − 50 + 100) / 200; only the spring takes its square). The speed it leads with is
    the launch impulse over the round's mass, clamped to 20..64 sim/s: a railgun shell (impulse 80, 4.8 kg) is taken for
    20 m/s when it leaves at 60.8. It puts
    the cursor on that point and, when `IsPointingTowards` (the barrel within `MaxAngleOffset`, 10°, twice that while
    winding up), checks the line along the barrel (`CanShoot`: nothing of its own or friendly in the way) and asks for
    the shot (`SetInput(Shoot)`). Someone inside another submarine it cannot see is aimed at somewhere in their room.
  - `AICharacter.Update` runs `Character.Update` first (its `Control` uses the selected item with last tick's inputs),
    then the AI, which starts with `ClearInputs` and runs the objective. The periscope (`Controller.SecondaryUse`) sends
    the turret the rotation it worked out at its last use and only then reads the cursor anew, and the turret's spring
    runs after every character (`MapEntity.UpdateAll`). So what the AI asks in tick N reaches the periscope in N+1 and the
    spring in the update of N+2: two commands are in flight when the AI decides (the player's lock, whose cursor is set
    before its own `Control`, has one). A held `Shoot` reaches `TryLaunch` at the next use, which releases a round only if
    the reload is over and the charge full after the turret's update in between (the update adds the tick, times
    `1 + TurretChargeSpeed`, while the trigger was held, and takes it away otherwise). Clearing `Shoot` right after the
    game asked for it takes that use back.
  - `AIObjectiveCombat.Attack` puts a bot's cursor on its enemy's centre, no lead, with a wobble for NPCs whose
    `AimAccuracy` is below 1 (pirates, outpost security), and fires within 45°. `RangedWeapon.GetSpread` reads the user's
    skill and `RangedSpreadReduction`.
  - `Character.IsBot`: not a player, AI on. The AI runs only where the game decides (the server; the game itself alone).
    The server offers plugins Harmony as the client does.
- **Decision:**
  1. **The buff.** A bot wearing the visor has enhanced vision: it has no smart vision to switch on, so worn is on
     (`VisorRules.EnhancedVision(…, bot)`). Through the game's own stats it spreads less with hand weapons and has 25
     more weapons skill, which also raises the lead the game's own turret AI already scales by skill.
  2. **Nothing of the game's AI is replaced.** Around `Turret.CrewAIOperate` for a bot with the buff, a prefix opens a
     scope and a finalizer always closes it. Inside: a transpiler makes every read of `AIRange` ask for the operator's
     range (`AIRange × 1.5` in the scope; the turret's own value, from its content or another mod, stays the base); a
     prefix of `IsPointingTowards` gives the game's check a point along the solved shot when the target is a character
     in open water (a creature, a diver) and the round can be modelled; a postfix, when the game reached that check,
     replaces the cursor with the barrel controller's command, predicted through the two commands in flight
     (`CommandsInFlight`, the reference two ticks ahead), and takes back a shot the game asked for when a round would
     leave with it (`GunneryRules.RoundLeaves`, the charge and reload predicted past the next update) and the barrel it
     would leave with is off the solution by more than the target covers at its distance (`GunneryRules.FireWindow`), the
     line is blocked or there is no hit. A use that releases no round (winding up, reloading) is never taken back:
     letting go would only lose the charge. When the game leaves its aiming step (no target for now), its own cursor is
     put back where it left it. The longer range is the operator's: targets the visor leaves to the game (crew inside a
     submarine, target items, ice) are engaged from as far, with the game's own aim.
     After `AIObjectiveCombat.Attack`, a postfix moves a buffed bot's cursor onto the solved shot at its enemy, turned by
     whatever wobble the game added. The weapon turns to a bot's cursor a tick later than to a player's (the held item
     follows the cursor copied in `Control`), so the bot's shot is solved a tick further ahead and its cursor points
     straight at the angle, not driven past it as the player's is. The game keeps choosing the target, the ammunition, the power, the movement, the
     speech, the friendly-fire check and when to fire.
  3. **One solving path.** The readers of weapon, round and body, the line of fire and their bindings live in the shared
     part; what solving needs of a shooter is a `FireControl`, and `ContactSolver`, `WeakPoints` and `HeldPointing` are
     the player's own code, now shared: a bot aims exactly as the player's lock does (the intercept with the real flight,
     the creature tracker, the weak point, the inverted spring, the pending command).
  4. **Where it runs.** The server hosts the gunnery with its own Harmony; the player's game hosts it too and every call
     checks the game runs the AI (alone), so a multiplayer client never does anything. `GunneryHooks.Current` is the one
     static way in for the patches.
  5. **Failure.** Every body is caught: a failure closes the scope (the rest of the call is the game's alone) and counts
     against a circuit breaker; open, the AI runs untouched until the next round. Patches that cannot go in leave the
     gunnery off and the rest of the mod, the buff included, running.
  6. **The journal.** Each target a bot's turret worked writes one line (a pause of half a second in the game's aiming
     ends it): the gun, the target, how long, the rounds the game asked for and how many were held back and why (no hit,
     the line blocked, the barrel off), the share of ticks with a solution and with the line blocked, how long the barrel
     took to come onto the target, its error from then on, and the lead's error where the target really was. Removed
     for the 3.0.0 release with the other development diagnostics (ADR-0020); the gunnery's per-minute cost went with it.
- **Alternatives:** replacing `CrewAIOperate` (total control, but it erases any other mod there and the game's ammunition,
  power and speech would have to be copied); transpiling the aim point (built across several passes of the IL: brittle
  with every version and with other transpilers); mutating `AIRange` around the call (shared state another mod could
  read or set mid-call); a much larger skill bonus only (the game's lead stays linear and capped; it cannot lead a
  creature or a sinking round).
- **Consequences:** (+) a bot with the visor leads with the real flight, aims at weak points, reaches half again as far
  and wastes no ammunition on a shot that would miss; (+) other AI mods compose: one that adds to these methods runs
  alongside, one that skips them leaves the gunnery idle; (+) the game tests apply the patches to the real methods on
  both sides and check the transpiler; (−) a bot fires fewer shots at a target that is in the window only for moments
  (a small creature far off); (−) what it does in play is validated by the journal, not by a test; (−) in multiplayer
  a held-back shot still reaches the clients as the trigger held that tick (the server sends the input it queued), so
  a charged turret may show a moment of spin-up there; (−) alone, the game smooths a bot's cursor for moves under
  about 0.6° (`NetConfig.InterpolateCursorPositionError`), a lag of a few ticks on a hand weapon's finest corrections.
- **Review (2026-12-17):** an independent review found the bot's turret commands two ticks in flight, not one (the
  controller swung 2° on a still target and 4.5° on a crossing one in simulation; `CommandsInFlightTests` hold it under
  0.05°), the charge judged a tick early (the completing round slipped through), the hand weapon's tick of delay, the
  visor's command left on the cursor when the game paused its aim, and the journal counting ticks for shots. All fixed
  as above.
- **Validation (2026-12-17), offline:**
  - *A simulation of the game's order* (`tests/Barohaka.Tests/Simulation`): the bot's use of the periscope, the AI, the
    turret's update and physics, tick by tick, with the vanilla coilgun, railgun and chaingun and their rounds as the
    content defines them, flown by the mod's own flight model; the game's own aim (`CrewAIOperate`'s formula), the same
    with the buff's skill, and the visor's through the mod's own core. Coilgun, bots at weapons 20 and 65: a creature
    crossing at 30 m, circling, crossing fast, or seen from a moving submarine, 0–29 % of the game's rounds strike and
    90–100 % of the visor's; still or closing, 78–92 % against 96–98 %; at 48 m the game never fires and the visor strikes
    with all. The railgun strikes with every round it fires; the chaingun, spraying 9.5°, hits moving creatures several
    times as often. A zigzag turning every 1.2 s defeats every aim (the game 2–13 %, the visor 27–36 %). The tests hold these relations, and fail
    when either of the review's timing defects is put back.
  - *Recorded creatures:* the journal's traces of 31 free creatures (the main limb and the collider, 60 Hz) show the
    limbs swinging about the collider (0.93 m/s at the median, 2.3 m/s at the 90th percentile, about 2 Hz); led by the
    tracker's estimate, that swing reached the lead and cost a swinging creature half its hits in the simulation.
    Replayed through the tracker, leading by the collider's velocity (what the creature's AI drives) cut the error
    0.5 s ahead from 0.24 to 0.14 m at the median and from 2.8 to 2.6 m at the 90th percentile; `CreatureTracker.LeadVelocity`
    now takes it, for the player's lock as for the bots'.
  - *Against the game's own types,* on the client's build and the dedicated server's: a bot without the buff engages at
    the turret's own range, its pointing check measures the game's point and its cursor stays the game's.
  - *Cost:* the visor's aim step (solve, plan, veto) takes 2–40 µs a tick in the simulation and allocates nothing; in play
    the gunnery writes what it cost the game's ticks (mean, 95th percentile, worst, bytes) to the journal once a minute.
