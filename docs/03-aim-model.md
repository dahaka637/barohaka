# 03 — Aim model

> **Normative.** How Barohaka predicts, solves and steers. Every constant cites the game code it mirrors (Barotrauma
> 1.15.40.0). A change to the game's physics or turret code requires updating this document, the code and the tests.

## 1. Units and conventions

- **Sim units:** 1 sim = 1 m = 100 display px (`ConvertUnits.SetDisplayUnitToSimUnitRatio(100f)`).
- **World angle φ:** radians, Y up, counter-clockwise from +X. Ballistics use φ.
- **Turret angle:** `Turret.BarrelRotation` (and the controller's `targetRotation`) is the screen-space angle, **−φ**.
  The spring model works in this native convention so its wrap and limit rules match the game exactly.
- **Tick:** 1/60 s, the fixed step of `GameScreen.Update` and `World.Step`.

## 2. Weapon geometry (`WeaponProbe`)

- Pivot (display): `(item.WorldRect.X + TransformedBarrelPos.X, item.WorldRect.Y − TransformedBarrelPos.Y)` — the point
  `Controller.SecondaryUse` measures the cursor angle from.
- Muzzle: `pivot + Rotate((−FiringOffset.Y, −FiringOffset.X)·item.Scale, φ)` (`Turret.GetBarrelFiringPosition`).
- Arc: `RotationLimits` (degrees, native) → centre `−(min+max)/2`, half width `(max−min)/2` in φ.
- Launch speed: `projectile.LaunchImpulse + turret.LaunchImpulse`, capped at 60.8 (`Projectile.DoLaunch`, `ApplyLinearImpulse(…, 60.8f)`).
- Carrier velocity: added only if `|v_sub + v_round|² < 3686.4` (`Turret.Launch`).
- Spring: skill `s = DegreeOfSuccess(operator)`, squared if below 0.5; stiffness, damping and top speed lerp between the
  low- and high-skill values (vanilla: 2→50, 0.5→10, 1→8 rad/s). Charged weapons turn slower as the charge builds: top
  speed × `lerp(1, FiringRotationSpeedModifier, 1 − cos(charge/maxCharge·π/2))` (the chaingun: 60 % while firing).
- The round (`RoundTemplate`): the loaded projectile when there is one. Ammunition boxes (coilgun, pulse laser) make
  their round only when the trigger is pulled (`SpawnItem` on use), so a fresh box — and a pulse laser between every shot
  — has none: the round is then read from the item definition the box may contain, with the attribute names and
  defaults the game uses (`Projectile` serialized properties, `Item`/`PhysicsBody` body reading, `Rope`, and the
  `Attack` built by the game's own constructor). The scenario compares both sources for seven round types (0
  differences) and runs the Barsuk's pulse laser.

## 3. Flight model (`FlightIntegrator`)

Per tick, in order, mirroring `Item.UpdateTransform`, `Item.ApplyWaterForces` and Farseer `Island.Solve`:
1. Clamp each velocity axis to ±64.
2. Underwater (fraction f): drag `a = −v̂·|v|²·0.1·10/ρ`, times 0.1 while the round is live (`IsBullet`); buoyancy
   `+9.82·gs·f·10/ρ` upward, through `ApplyForce`'s 64 sim/s clamp.
3. Harpoons (`Rope` on the round): until the rope is longer than its `MaxLength` (then it snaps for good), a pull of
   `ProjectilePullForce / mass` toward the launch point (`Rope.Update`; the coilgun harpoon: 5 N on 0.8 kg, 6.25 sim/s²
   over 80 m). On a straight path that pull is straight against the velocity, so `StraightFlight` keeps it exactly.
4. `v += dt·(g·gs + a)`, then Farseer's damping `v ·= 1 − dt·d` (`LinearDamping`, 0.1 for items unless their XML
   sets `lineardamping`; read from the round's body); translation per step capped at 2 sim; `p += dt·v`.
5. The round is dead below 5 sim/s (`Projectile.Update` drops `IsBullet`).

With the default density ρ = 10, buoyancy cancels gravity exactly: underwater rounds fly **straight**, decelerating as
`v' = −0.01·v² − 0.1·v`. `StraightFlight` steps that one-dimensional profile tick by tick (exact against the integrator;
tests). The damping term was missing before 0.4: at 60 m/s it is 6 m/s² more deceleration, metres of lead at 50 m.
The singleplayer scenario checks the model against a real railgun harpoon in flight, tick by tick.

## 4. Solver (`InterceptSolver`)

Inputs: launcher, shot, target motion (position, velocity, estimated acceleration saturating after 1.5 s), time offset
(round trip + one tick), horizon 12 s.

- **Straight (common case):** for a flight time t, the aim point is the target at `t + offset`. `TryAimThrough` finds the
  launch direction whose round, *with the carrier velocity added*, travels straight at the aim point: solve
  `|λ·travel − carrier| = ownSpeed` for λ, falling back to no inheritance when `λ² ≥ 3686.4`; the muzzle is refined three
  times because it rotates with the barrel. The profile gives the new t. A secant step on `g(t) = flight(t) − t` converges
  in 1–4 iterations (≤ 16 cap); warm start from the previous solution makes it 1–2.
- **Curved (dense rounds, dry air):** secant on φ over the signed closest approach of a full simulation (≤ 12 iterations).
- **Hitscan:** straight line at the latency-shifted position, within `min(HitScanMaxRange, 50000 px)`.
- **Failures are cheap and named:** `TooClose` (inside the barrel's length plus 0.5 m: every muzzle position is already
  past it), `OutOfRange` (beyond the dying round's reach, or a target that outpaces it), `OutsideArc`, `Outrun`,
  `NoConvergence`, `Invalid`. The legacy mod's 4–6 ms "no solution" searches are structurally impossible.

## 5. Barrel controller (`BarrelController`)

The turret spring (`Turret.Update`): `ω += (e·k − ω·c)·dt`, clamp `|ω| ≤ ω_max`, `θ += ω·dt`, bounce at limits
(`TurretDynamics.Step`). Low-skill springs are underdamped (they overshoot); any spring lags a moving target by `ω·c/k`.

The controller inverts one step. Desired velocity `ω_d = ṙ + pull`, where `pull = sign(e)·min(K·|e|, √(2·a_max·|e|))`,
K = 14 s⁻¹ and `a_max` the spring's largest acceleration (so it brakes in time); `ω_d` saturates at 97 % of the top speed.
The commanded error is `e_cmd = ((ω_d − ω)/dt + ω·c)/k`. On a full circle it is clamped below π and wrapped. **On a
limited arc it is clamped to `[min − θ, max − θ]` and never wrapped**: the barrel lives inside its limits, and a wrapped
command past one limit is clamped by the game to the limit nearest by angle, which can be the opposite one (the scenario
caught the barrel slamming between limits). The braking speed uses the error actually available behind the barrel on a
limited arc, times a 0.8 margin for the discrete step. Because the controller sends the previous tick's angle first, the
state used is `Predict(state, [pending])`. The solution's angular rate is smoothed, limited to the turret's top speed and
reset when the solution jumps by more than 0.15 rad between solves (the lead flipped side, the target crossed behind
something).

Results (unit tests): no overshoot on either spring or on a limited arc; settling near the physical floor of
`distance / top speed`; tracking error under 0.002 rad at 0.4 rad/s where the naive cursor lags by more than 0.05 rad.
In game (scenario, railgun with a low-skill spring against crawlers): median 0.003–0.008 rad, p90 0.010–0.027 rad.

## 6. Lock (`AimAssist`, Core)

A mode, not a lock per press. Its key switches it on and off; with "Aimlock always on" it is on whenever it can work and
the key does nothing. It works only in smart vision with a weapon it guides (a turret, or a held firearm whose round is
modelled); without one a mode left on pauses and resumes by itself once it can (`AimModule`).

Score of a candidate = `max(screenDistance/120 px, |angle|/0.2443 rad)` at 1080p reference: 0 on the cursor, 1 at the
capture zone's edge; infinite outside it or without a solution (no shot reaches it, or nothing of it can be hit).
- On, no target → each tick, take the lowest finite score.
- Following → switch when another candidate scores under 0.45 **and** under 0.6× the followed one.
- The player's mouse travel 80 px away from the followed target lets it go (*Released*); it is not taken again until it
  has left the capture zone and 0.3 s have passed.
- No solution → *Waiting* ("NO SHOT"): the barrel is left to the player's cursor and the target kept for `LostGrace`
  (0.25 s), then dropped. Gone, dead or no longer hostile → lost. Either way the mode stays on and searches again.

Steering writes `Character.CursorPosition = pivot + dir(−command)·max(600, distance to the target) − Submarine.Position`
in the cursor postfix at a turret (a held weapon's: §8); the server rebuilds the same angle from `intAim`. While a
target is followed the OS cursor eases toward its marker (`PullCursor`: at most 4 px a tick at 60 fps, never with a
menu open or the window unfocused); the player's own movement wins, and the eased part is not counted as pulling away
(ADR-0003, amended).

## 7. Obstruction

A ray from the muzzle to the meeting point, cast as a round flies (`AimModule.RoundCast`, categories level + wall +
character). The game keeps each submarine's inside in a physics space of its own, where its walls stand section by
section: a destroyed section has no body (the whole-wall stand-in it leaves for repairs is category 9, which rounds do
not meet). A submarine's outer body in the world's space is no wall in itself: a round touching it strikes the wall
standing there, or flies on through the breach (`Projectile.ShouldIgnoreSubmarineCollision`); only the fittings of
another submarine's hull (an item's outer fixture, not an open hatch's) stop it there. So the ray is cast in the world's
space for terrain, bodies in open water and such fittings, and in the own space of every submarine it passes for its
walls, doors and those aboard; the nearest of all is met. A turret's own walls are cast apart (`OwnHullHit`) and named
the own hull. A submarine aimed at is hit by its walls; a body within the round's blast of the aim point does not save
the target; anything else blocks. Locked target: every 0.05 s; others: every 0.2 s. The barrel's drawn path and the
handheld line of fire are cut the same way.

## 8. Handheld weapons

While the character aims a held `RangedWeapon`, the same solver predicts its shots and the aimlock steers it (§6):

- The round leaves from `TransformedBarrelPos + item.body.SimPosition` along the item body's rotation (minus π when the
  body faces left), as `RangedWeapon.Use` fires; launch speed is `projectile.LaunchImpulse + weapon.LaunchImpulse`.
- Most of the game's firearms fire hitscan rounds (`Projectile.Launch` casts the ray at once, `DoHitscan`): the revolver,
  SMG and machine pistol, assault rifle, rifle, shotguns, HMG, hand cannon, scrap cannon, nuclear gun and alien
  pistol. Their lead is only the tick until the round leaves (and the network's delay in multiplayer, where the server
  fires): no flight time, and the HUD shows none. The harpoons, grenades, syringes, stun darts and the depleted fuel
  talent rounds fly, and only those are led by their flight. Read from the round itself (`hitscan`,
  `hitscanmaxrange`), so a modded weapon is modelled as it fires.
- The weapon turns with the arm, about the shoulder (`DoHoldItem` places it from the shoulder's anchor), its muzzle
  with it. The solver turns the muzzle about the aim source, its offset read each tick from where it is
  (`Launcher(aim source, muzzle offset, StrikesWithinReach)`): solved from the muzzle as a fixed point instead, every new
  angle moved the muzzle and so the next solution, and with a long weapon close up (a grenade launcher at a husk on the
  ladder 2 m overhead) the corrections overshot and the weapon swung (unit test: a 0.95 m arm settles at 1.6 m, where
  the fixed muzzle still swings after half a second). Its round meets whatever lies between the aim source and the
  muzzle (`Projectile.Shoot` casts from one to the other), so a target within the barrel's reach is shot at point
  blank, the barrel straight at it, never "too close".
- Inside a submarine the physics runs in that submarine's space, so the round inherits its motion: the solve runs in the
  submarine's frame (target velocity minus the submarine's) and the muzzle's world position adds `Submarine.SimPosition`.
- Water or air is decided where the round is, every tick, as the game does for any item (`Item.IsInWater`): outside
  every room it is in the sea, inside one underwater below that room's water surface (`RoundMedium`). Underwater the usual
  model applies; in dry air there is no buoyancy, so rounds fall (curved solve). When the line to a target passes between
  the two (from a dry room through a breach at a creature outside, into a flooded room, up out of the water), the solver
  simulates the round through both, the drawn line of fire too. `Item.Update` applies the water's forces by the flag it
  set the tick before, and inside a room only below the surface where the round is now, so a step counts as underwater
  only when the round's last two positions both were (`FlightIntegrator.SubmergedOnStep`; without that tick, a harpoon
  into the water over a one-second flight lands 0.13 m off). The round
  leaves with the launch impulse alone: `Item.Drop` resets the round's body before `Projectile.DoLaunch`, so the
  shooter's own motion is not inherited (inside a submarine its motion is, through its physics space).
- The game turns a held weapon toward the cursor's direction measured from the character's aim source
  (`AnimController.AimSourceSimPos`, near the shoulders), not from the muzzle (`AnimController.DoHoldItem`), plus the
  weapon's own turn: its `AimAngle`, the turn it eases out of when equipped (`Holdable.GetEquipRotationOffset`, 90° over
  0.15 s by default, taken a tick on as `Holdable.Update` advances its timer before using it) and the
  wobble of injured or encumbered hands (`GetAimWobble`, Perlin noise of a time the server shares through the input
  ids; up to ±0.6 rad with a hand fully damaged). The rotation then eases toward that, `SmoothStep(rotation, target,
  dt·25)` (38 % of the remaining angle a tick at 60 fps; a snap when the wrapped angles are more than π apart), after the
  physics step, and the next trigger pull fires along it. In multiplayer the client sends the cursor's angle from the
  same aim source and the server rebuilds the cursor 5 m along it. So the lead mark of a held weapon lies on the
  direction from the aim source that fires along the solved angle (the round's own line passes it by the weapon's
  offset from the aim source; the old mark on the round's line missed by that offset), and the aimlock puts the
  character's cursor 30 m out on the direction that brings the barrel onto the solved angle in one tick (`HeldAim`:
  the easing inverted, the lead kept within 0.15 rad, what a target crossing at 5 rad/s needs, and 2 mrad short of the
  wrap, where the game would jump), from where
  the aim source will be after the physics step, less the weapon's own turn. The client sends the next tick the angle
  from where the aim source is then; the server rebuilds the cursor 5 m along it from where its aim source is before its
  own physics step and turns the weapon from where it is after, so in multiplayer the angle sent is the one whose
  rebuilt cursor lies on the wanted direction (moving across the line of fire at 4 m/s, about 0.01 rad otherwise).
- The game turns the character to face the cursor once it is 40 px past its collider (`Character.Control`), and the
  weapon changes hands with it. Aiming at someone overhead, a cursor far along a direction a hair past the vertical
  turned it every tick, the solution flipping with the hands. The character now keeps the way it faces until the
  wanted direction leans more than 15° past the vertical to the other side (`HeldAim.KeepsFacing`); until then the
  cursor goes only so far along the direction that it stays within half the band (`HeldAim.CursorReach`; the direction
  is the same at any distance), and on a turn the rotation is sent without lead (the game sets it outright).
- Targets are characters within 80 m in the same physics space (the same submarine, or open water both), and those
  across a hull (outside the submarine, or inside one from outside) while a ray from the muzzle to their body's centre,
  or else to one of four points spread over their body where rounds would strike it (`WeakPointSelector.Surface`), meets
  no wall, door or terrain: through a breach or an open hatch, a flank showing is enough. Behind a whole hull they are
  no target. A round passing from one space to another keeps its speed and only its position is moved
  (`Item.UpdateTransform`): a target across a hull is solved in open water's frame (no submarine's motion), where the
  round flies most of its way, unless the two submarines are docked and move together.
- The spread the solver and the weak-point choice use is the game's (`RangedWeapon.GetSpread`), read from the
  character, so it includes the visor's enhanced vision while the special vision is on (ADR-0016): a buff adding 2.0 to
  `RangedSpreadReduction`, the stat the spread is divided by, summed with the user's talents and anything else; the
  skill's part comes first. Decided where the game decides hits (the server in multiplayer, which receives the player's
  vision through the game's plugin networking), so the shot, the game's crosshair and the aim's model agree.

## 9. Weapon zoom

`Aim.WeaponZoom` (1×, 1.25×, 1.5×, 2×, 4×; 1×, the game's own, by default) divides the camera's farthest zoom while a
turret is operated: the game zooms between its default and `MinZoom` as the cursor moves away from the centre, so a
lower limit shows farther water; the turret's camera offset is raised so the zoom-out reaches the limit at the screen's
edge (`TurretZoom`). `Aim.HandZoom` (1×, 1.25×, 1.5×, 2×, 2.5×; 1.5× by default) multiplies the game's aim offset for a
hand weapon being aimed (scopes included), so the view reaches that much farther toward the cursor and zooms out with
it. The limit and the offset have a single owner (`ZoomLimit`): modules request one, the lowest limit applies, the
offset is changed only for the camera's move (`Camera.MoveCamera` prefix, put back in the postfix), and the game's
values return when no request remains.

## 10. Weak points

The lead of the target in focus points at the part the loaded round hurts most, among those a round reaches, instead
of the main limb. The focus is the followed target (§6); without one, the fire-control guide at a turret, and the target
nearest the cursor with a handheld weapon, so a rifle's ring lands beside a pirate's vest rather than on it. Every 0.1 s, for that target only:

- **Damage per part** (`WeakPointProbe`, game side) follows `Limb.AddDamage`: for each of the round's afflictions,
  weighted by the vitality it takes (stuns weigh nothing), the product of the limb's and its worn items' damage
  modifiers that match it and whose armor sector faces the shot (the game's own `SectorHit`, fed the way
  `Character.DamageLimb` feeds it: the impact reflected through the limb's centre, so the sector is compared with the
  direction from the limb back toward the shooter), deflecting armor softened by the attack's penetration, the chance the
  affliction lands (its probability cut by each matching modifier's probability multiplier), times the health config's
  per-limb vitality multiplier for limb-specific afflictions. The scenario checks this against `DamageLimb` itself on a
  hammerhead, whose head is armored over half a turn. Rounds without direct afflictions (explosive shells, beams) count
  every part x1: the choice then weighs only where rounds land and what is in sight.
- **Geometry** (`WeakPointSelector`, core): each collidable limb becomes a capsule from its physics shape. Every round
  crosses the target along nearly the same direction, so the body is read as a profile across the shot: at each offset
  (256 cells at most, 5 mm at finest), the part a round meets first there and what it does (an armor plate in front of
  a head counts).
- **Scatter**: where rounds aimed at one point land across the shot at the target's distance. The weapon's spread and
  the round's are each uniform, as the game draws them (`Projectile.GetSpreadFromPool`, values evenly spread over ±½ the
  angle), so their sum is a trapezoid; the weapon's is the user's (`RangedWeapon.GetSpread`: from `Spread` toward
  `UnskilledSpread` by the square of the skill shortfall, less the spread-reduction talent, plus the dual-wield
  penalty). A normal error is added for what the prediction cannot know: σ = 0.08 m + 0.003·distance + 0.1·flight
  time·target speed.
- **Choice**: the scatter laid over the profile gives, for every aim point on the body, the expected damage of a round
  and the chance it strikes the body at all; the point scores the expected damage less 30% of it per share of rounds
  that miss (misses waste ammunition and time). A precise shot takes the weak spot (a person's head is x2); as the spread
  at that distance grows the point slides to where more rounds land (the neck and upper chest catch head and torso),
  and with a wild weapon to the centre of mass.
- **Aim point**: where a round aimed at an offset strikes the body, a little inside its surface (at most 5 cm, half
  the part's radius), not the part's centre behind it. A close or steep shot sees those two in different directions:
  from below a hatch, the waist straight above a foot that shows is seen past the ceiling's edge, and a round aimed at
  it would meet the foot (or the ceiling) on its way. Between parts (a round there passes beside the body) it is the
  holding part's centre's depth.
- **Line of fire**: the ray from the muzzle to an aim point, carried to where it will be when the round arrives, is cast
  as the obstruction check casts it (walls, doors, terrain, others' bodies; the target's own body is reached). It is
  tested at 16 aim points spread evenly across the profile, each offset taking the verdict of the nearest; rounds
  landing where a wall stands count as misses, and only an offset in sight is an aim point. The point chosen is tested
  itself before it is taken, up to three times (an obstacle narrower than the spacing of the tests), after which only a
  tested point is taken; the current point is tested again at each choice and kept only while it shows, so a test point
  moving with the body does not flip it. So a hidden head gives way to the chest, a part whose centre is behind a door
  frame is aimed at by its edge that shows, and from below a hatch the foot that shows is aimed at, not the waist. With
  nothing in sight the aim stays on the body's centre.
- **Stickiness**: a point elsewhere on the body takes over only when it scores 10% better; meanwhile the best point
  within 15 cm of the current one is followed (1% better at least, no drifting on noise). A point gone out of sight is
  not kept. The point is held by the part it lies on, kept while still on it (within 5 cm of its surface), as that
  part's centre plus a shift across and along the shot. When the target goes out of reach the aim returns to the body
  for 1 s before choosing again, and a change of holding part restarts the lead's rate estimate (the step in aim point
  is not motion).

The scanner then aims at the main limb plus the chosen point's offset from it (its part's centre and shift), with the
body's velocity, so prediction, steering and the HUD's dashed leader follow it; a diamond marks it on the head, a ring
elsewhere, amber when locked, with the hit chance beside it (red below even odds). The offset is smoothed (τ = 0.15 s) so
the swimming animation's wiggle does not shake the lead, while the body's own motion is not delayed. A new point (on
another part, or more than 20 cm away on the same one) is taken at once, but for one case: a handheld weapon already on
the body moving to a better point while the old one still shows, every round aimed on the way between striking the body
in sight. Each offset between them is read as the choice reads it (by the nearest of the tests over the body), and on a
way longer than 15 cm its quarters are tested themselves too. An obstacle narrower than the tests' spacing can still lie
across the way; the block check (every 0.05 s) then finds the aim's line meeting it, and the aim steps to a point in
sight. The point aimed at steps at once and the aim covers the step in 0.2 s along a minimum-jerk path, the profile of a
hand's reach (`AimGlide`: it starts and stops gently, fastest halfway), short of the point by what remains of the move
while the body is followed as before; a shot fired meanwhile still strikes it. A move begun while another is under way
adds to it, the way a hand corrects a reach in flight: the aim neither jumps nor stops halfway. A point left because it
went out of sight, across a gap or past something in the way, and every change at a turret, is still a step. Measured in
the scenario: `weakPoint` in the report.

A target is blocked only when no part of it can be reached. When the ray to its aim point meets something, the focus
chooses its point again at once among the parts in sight (the aim moves there from the next tick; the lock keeps the
target meanwhile), and the aim takes that point at once, unsmoothed, where its part is now; any other creature or
person counts as shootable while one of eight points where rounds would strike it is in sight, so a body half behind
cover can be locked, and the choice then moves the aim onto what shows.

## 11. Known limits

- Charge-up and scripted rounds are modelled as plain projectiles (the solver reports what physics says). The rope pulls
  toward the launch point, not the moving turret; the difference is the submarine's travel during the flight.
- A turret with several loaders of different ammunition models the round of the loader it will use next; after a shot
  the lead may show the previous loader's round for up to 0.25 s (the look-up runs four times a second). Multiplayer
  clients never see the server's loader rotation, so there the first working loader's round is assumed.
- A round definition with a density range is modelled at the range's middle; each item draws its own density.
- Weak points assume the body keeps its shape during the flight (a turning creature brings other parts forward) and
  ignore damage resistances from active afflictions and talents.
- The line of fire to a part is a straight ray, as the obstruction check: a round that sinks or rises on its way is
  not followed around an obstacle's edge. Each choice casts up to 20 rays, and a hidden aim point up to eight more.
- Between the obstruction checks (every 0.05 s for the focus) the eased aim point can trail its part into cover by a
  few centimetres; the next check takes it back onto the point chosen.
- A submarine's acceleration is estimated from velocity samples; violent manoeuvres after the shot cannot be predicted.
- A held weapon: the muzzle swings with the arm, so after a large turn its first round leaves a little off the solved
  muzzle (the solve follows it from the next tick). Near the barrel's rotation wrapping through 0 (aiming level, facing
  right) the eased turn's lead is cut short of the wrap, which the game would jump to: a tick of the game's own lag.
  Water currents in a flooding room (`Hull.ApplyFlowForces`) are not modelled, nor the harpoon rope's source moving
  with a swimming shooter.
