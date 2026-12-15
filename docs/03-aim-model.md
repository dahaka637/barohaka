# 03 — Aim model

> **Normative.** How Barohaka predicts, solves and steers. Every constant cites the game code it mirrors (Barotrauma
> 1.15.38.1). A change to the game's physics or turret code requires updating this document, the code and the tests.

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

One button. Score of a candidate = `min(screenDistance/220 px, angle/0.35 rad)` at 1080p reference, +0.6 if no shot
reaches it; outside the area → not lockable.
- Idle + press → lock the best candidate, or "No target".
- Locked + press → switch if another candidate scores under 0.45 **and** under 0.6× the current one; otherwise release.
- Target gone, dead or no longer hostile → lost.
- No reachable lead → *Holding*: the barrel keeps following the target on the best reachable angle — the solution's angle
  clamped to the arc when the target is outside it, the barrel's own angle when the target is too close (at the pivot its
  bearing spins with every small move, and the barrel used to whip after it), otherwise the target's bearing — and
  resumes tracking the lead as soon as a shot reaches. Only the player (or the target's loss) ends a lock. An obstructed lead is still followed; the HUD
  shows the obstruction and firing stays the player's decision.

Steering writes `Character.CursorPosition = pivot + dir(−command)·600 − Submarine.Position` in the cursor postfix; the
server rebuilds the same angle from `intAim`. The OS cursor and the player's crosshair are untouched (ADR-0003).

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

While the character aims a held `RangedWeapon`, the same solver predicts its shots (no lock):

- The round leaves from `TransformedBarrelPos + item.body.SimPosition` along the item body's rotation (minus π when the
  body faces left), as `RangedWeapon.Use` fires; launch speed is `projectile.LaunchImpulse + weapon.LaunchImpulse`.
- Inside a submarine the physics runs in that submarine's space, so the round inherits its motion: the solve runs in the
  submarine's frame (target velocity minus the submarine's) and the muzzle's world position adds `Submarine.SimPosition`.
- In a dry room there is no buoyancy, so rounds fall (curved solve); underwater the usual model applies.
- Targets are characters within 80 m in the same physics space (the same submarine, or open water both), and those
  across a hull (outside the submarine, or inside one from outside) while a ray from the muzzle to their body's centre
  meets no wall, door or terrain: through a breach or an open hatch. Behind a whole hull they are no target. A round
  passing from one space to another keeps its speed and only its position is moved (`Item.UpdateTransform`): a target
  across a hull is solved in open water's frame (no submarine's motion), where the round flies most of its way, unless
  the two submarines are docked and move together.

## 9. Turret zoom

`Aim.WeaponZoom` (1.5×–8×) divides the camera's zoom-out limit while a turret is operated: the game zooms between its
default and `MinZoom` as the cursor moves away from the centre, so a lower limit shows farther water. The limit has a
single owner (`ZoomLimit`): modules request one, the lowest applies, and the game's value returns when none remains.

## 10. Weak points

With `Aim.WeakPoints` on, the lead of the target in focus points at the part the loaded round hurts most instead of the
main limb. The focus is the locked target at a turret, and the target nearest the cursor with a handheld weapon (which
has no lock), so a rifle's ring lands beside a pirate's vest rather than on it. Every 0.1 s, for that target only:

- **Damage per part** (`WeakPointProbe`, game side) follows `Limb.AddDamage`: for each of the round's afflictions,
  weighted by the vitality it takes (stuns weigh nothing), the product of the limb's and its worn items' damage
  modifiers that match it and whose armor sector faces the shot (the game's own `SectorHit`, fed the way
  `Character.DamageLimb` feeds it: the impact reflected through the limb's centre, so the sector is compared with the
  direction from the limb back toward the shooter), deflecting armor softened by the attack's penetration, the chance the
  affliction lands (its probability cut by each matching modifier's probability multiplier), times the health config's
  per-limb vitality multiplier for limb-specific afflictions. The scenario checks this against `DamageLimb` itself on a
  hammerhead, whose head is armored over half a turn. Rounds without direct afflictions (explosive shells) keep the main
  limb.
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
- **Stickiness**: a point elsewhere on the body takes over only when it scores 10% better; meanwhile the best point
  within 15 cm of the current one is followed (1% better at least, no drifting on noise). The point is held by the part
  it lies on (kept while still on it), as that part's centre plus a shift across the shot. When the target goes out of
  reach the aim returns to the body for 1 s before choosing again, and a change of holding part restarts the lead's rate
  estimate (the step in aim point is not motion).

The scanner then aims at the main limb plus the chosen point's offset from it (its part's centre and shift), with the
body's velocity, so prediction, steering and the HUD's dashed leader follow it; a diamond marks it on the head, a ring
elsewhere, amber when locked, with the hit chance beside it (red below even odds). The offset is smoothed (τ = 0.15 s) so
the swimming animation's wiggle does not shake the lead, while the body's own motion is not delayed. Measured in the
scenario: `weakPoint` in the report.

## 11. Known limits

- Charge-up and scripted rounds are modelled as plain projectiles (the solver reports what physics says). The rope pulls
  toward the launch point, not the moving turret; the difference is the submarine's travel during the flight.
- A turret with several loaders of different ammunition models the round of the loader it will use next; after a shot
  the lead may show the previous loader's round for up to 0.25 s (the look-up runs four times a second). Multiplayer
  clients never see the server's loader rotation, so there the first working loader's round is assumed.
- A round definition with a density range is modelled at the range's middle; each item draws its own density.
- Weak points assume the body keeps its shape during the flight (a turning creature brings other parts forward) and
  ignore damage resistances from active afflictions and talents.
- A submarine's acceleration is estimated from velocity samples; violent manoeuvres after the shot cannot be predicted.
