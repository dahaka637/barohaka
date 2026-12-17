using System.Diagnostics;
using System.Numerics;
using Barohaka.Core.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.Core.Mathematics;
using Barohaka.Core.Targeting;
using Barohaka.Tests.Fixtures;

namespace Barohaka.Tests.Simulation;

/// <summary>
/// A vanilla turret and its round as the game's content defines them (1.15.40.0, Content/Items/Weapons): the turret's and
/// the round's launch impulse, the round's density and mass (density × body area), its spread, the reload, the charge, the
/// AI's angle tolerance and the high-skill top speed (every vanilla turret's spring runs 2..50 stiffness, 0.5..10 damping).
/// </summary>
internal sealed record Gun(string Name, ShotModel Round, float RoundMass, float TurretImpulse, float SpreadDegrees, float Reload,
    float MaxCharge, float MaxAngleOffsetDegrees, float TopSpeed, float FiringRotationModifier = 0f, float MuzzleMetres = 1f, float Range = 35f)
{
    public static readonly Gun Coilgun = new("coilgun", new ShotModel(80f, Density: 20f), 0.85f, 80f, 0f, 0.25f, 0f, 10f, 8f);
    public static readonly Gun Railgun = new("railgun", new ShotModel(80f, Density: 30f), 4.8375f, 80f, 0f, 5f, 0f, 5f, 8f);
    public static readonly Gun Chaingun = new("chaingun", new ShotModel(100f, Density: 10f), 0.153f, 100f, 9.5f, 0.1f, 1f, 30f, 5f, FiringRotationModifier: 0.6f);

    /// <summary>The spring for a degree of success, as Turret.Update lerps it (unclamped).</summary>
    public TurretDynamics Dynamics(float degree) =>
        new(2f + 48f * degree, 0.5f + 9.5f * degree, 1f + (TopSpeed - 1f) * degree, -MathF.PI, MathF.PI);

    /// <summary>The game's AI's guess of the round's speed for its lead (TryDetermineProjectileSpeed): impulse over mass, 20..64.</summary>
    public float GameSpeedGuess => Math.Clamp(TurretImpulse / RoundMass, 20f, 64f);
}

/// <summary>
/// A target's path (world sim units, the turret starts at the origin), its size, and how far its main limb swings as it
/// swims, metres at about 2 Hz: the journal's traces of real creatures (31 free ones, 2026-12-17) put the limb's speed
/// off the collider's at 0.93 m/s for the median creature (0.075 m) and 2.3 m/s at the 90th percentile (0.18 m).
/// </summary>
internal sealed record Scenario(string Name, Func<float, Vector2> Path, float HitRadius = 1f, Vector2 Carrier = default, float Seconds = 12f,
    float Wiggle = Scenario.MedianWiggle)
{
    public const float MedianWiggle = 0.075f, RoughWiggle = 0.18f;

    public Vector2 Velocity(float t) => (Path(t + 0.005f) - Path(t - 0.005f)) / 0.01f;
}

internal enum Gunner : byte { Game, GameWithBuff, Visor }

/// <summary>What one run gave: rounds fired, rounds that struck, when the first did, and what the visor's AI step cost.</summary>
internal readonly record struct SimResult(int Fired, int Hits, float FirstHit, int AiTicks, double AiMilliseconds, long AiBytes)
{
    public float HitShare => Fired == 0 ? 0f : Hits / (float)Fired;
}

/// <summary>
/// A bot at a turret, flown tick by tick in the game's order (AICharacter.Update, then the items, then physics): the bot's
/// use of the periscope (it sends the turret the rotation it read at its last use, reads the cursor anew, and the turret
/// fires if the trigger was held: charge full, reload over); the AI (the game's Turret.CrewAIOperate aim, or the visor's
/// through the mod's own core); the turret's update (reload, charge, the spring); the rounds and the target moving. A round
/// strikes when its path passes within the target's radius.
/// </summary>
internal static class TurretAiSim
{
    private const float Dt = 1f / 60f;

    public static SimResult Run(Gun gun, Scenario scenario, Gunner gunner, float skill, uint seed = 7)
    {
        var random = new Lcg(seed);
        float degree = (skill - 50f + 100f) / 200f; // ItemComponent.DegreeOfSuccess: the game's lead scales by it as it is
        TurretDynamics spring = gun.Dynamics(degree < 0.5f ? degree * degree : degree); // the spring by its square below one half
        float range = gunner == Gunner.Visor ? GunneryRules.EffectiveRange(gun.Range, buffed: true) : gun.Range;
        var barrel = new BarrelState(0f, 0f);
        float periscope = 0f, cursor = 0f, reload = 0f, charge = 0f;
        bool shoot = false, trying = false, windingUp = false;
        var flight = new CommandsInFlight();
        var lead = new LeadTracker();
        var tracker = new CreatureTracker();
        AimSolution previous = default;
        var rounds = new List<FlightState>();
        int fired = 0, hits = 0, aiTicks = 0;
        float firstHit = -1f;
        double aiMs = 0;
        long aiBytes = 0;
        for (int tick = 0; tick < (int)(scenario.Seconds * 60f); tick++)
        {
            float t = tick * Dt;
            Vector2 pivot = scenario.Carrier * t;
            // The bot's use of the periscope.
            float turretTarget = periscope;
            periscope = cursor;
            if (shoot)
            {
                trying = true;
                if ((gun.MaxCharge <= 0f || charge >= gun.MaxCharge) && reload <= 0f)
                {
                    float angle = -barrel.Rotation + MathF.PI / 180f * gun.SpreadDegrees * (random.Next() - 0.5f);
                    Vector2 muzzle = pivot + Angle.Rotate(new Vector2(gun.MuzzleMetres, 0f), -barrel.Rotation);
                    rounds.Add(new FlightState(muzzle, FlightIntegrator.LaunchVelocity(gun.Round, Angle.Direction(angle), scenario.Carrier)));
                    reload = gun.Reload;
                    fired++;
                }
            }
            // The AI.
            shoot = false;
            Vector2 target = scenario.Path(t), velocity = scenario.Velocity(t);
            float distance = Vector2.Distance(target, pivot);
            float tolerance = MathF.PI / 180f * gun.MaxAngleOffsetDegrees * (gun.MaxCharge > 0f && windingUp && gun.FiringRotationModifier > 0f ? 2f : 1f);
            if (distance <= range)
            {
                // Turret.CrewAIOperate: the lead along the collider's velocity for the distance over its speed guess, at most
                // 10 m, scaled by the degree of success.
                Vector2 led = velocity * (distance / gun.GameSpeedGuess);
                led = led.Length() > 10f ? Vector2.Normalize(led) * 10f : led;
                Vector2 gamePoint = target + led * degree;
                if (gunner != Gunner.Visor)
                {
                    cursor = Native(gamePoint - pivot);
                    shoot = MathF.Abs(Angle.Delta(-barrel.Rotation, Angle.Of(gamePoint - pivot))) <= tolerance;
                }
                else
                {
                    long started = Stopwatch.GetTimestamp(), bytes = GC.GetAllocatedBytesForCurrentThread();
                    // A creature's body wiggles as it swims: the tracker reads the main limb, not the collider.
                    Vector2 wiggle = scenario.Wiggle * new Vector2(MathF.Sin(12.6f * t), MathF.Cos(10.7f * t));
                    Vector2 wiggleRate = scenario.Wiggle * new Vector2(12.6f * MathF.Cos(12.6f * t), -10.7f * MathF.Sin(10.7f * t));
                    tracker.Observe(target + wiggle, velocity + wiggleRate, t);
                    var motion = new TargetMotion(target + wiggle + tracker.Offset, tracker.LeadVelocity(false, default, velocity), Vector2.Zero); // the collider: the path
                    bool warm = previous.IsHit || previous.Status == AimStatus.OutsideArc;
                    AimSolution solution = InterceptSolver.Solve(new AimRequest(new Launcher(pivot, new Vector2(gun.MuzzleMetres, 0f), scenario.Carrier, AngleArc.Full),
                        gun.Round, motion, AimRules.CommandDelaySeconds, 12f, WarmFlightTime: warm ? previous.FlightTime : -1f,
                        WarmAngle: warm ? previous.Angle : float.NaN, AcceptMiss: scenario.HitRadius * 0.5f));
                    previous = solution;
                    lead.Observe(solution, t, spring.MaxSpeed);
                    // TurretGunner.Steer, through the same core calls.
                    var (planned, nextShot) = flight.Plan(spring, barrel, SteeringReference.Hold(solution, false, t, lead, t, CommandsInFlight.DelaySeconds));
                    cursor = planned ?? Native(gamePoint - pivot);
                    flight.Push(cursor);
                    float pointedAt = solution.IsHit ? solution.Angle : Angle.Of(gamePoint - pivot);
                    bool gameFires = MathF.Abs(Angle.Delta(-barrel.Rotation, pointedAt)) <= tolerance;
                    bool roundLeaves = GunneryRules.RoundLeaves(reload, charge, gun.MaxCharge, trying, 1f, Dt);
                    float? error = solution.IsHit ? Angle.Delta(-nextShot.Rotation, solution.Angle) : null;
                    float window = GunneryRules.FireWindow(Vector2.Distance(solution.Muzzle, solution.Impact), scenario.HitRadius, 0f,
                        MathF.PI / 180f * gun.MaxAngleOffsetDegrees);
                    shoot = gameFires && !GunneryRules.Veto(gameFires, roundLeaves, solution.IsHit, false, error ?? MathF.PI, window);
                    aiMs += Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    aiBytes += GC.GetAllocatedBytesForCurrentThread() - bytes;
                    aiTicks++;
                }
            }
            else if (gunner == Gunner.Visor)
            {
                flight.Push(cursor); // the game left its aiming step: its cursor stays
            }
            // The turret's update.
            reload -= Dt;
            float before = charge;
            charge = gun.MaxCharge > 0f ? Math.Clamp(charge + (trying ? Dt : -Dt), 0f, gun.MaxCharge) : 0f;
            windingUp = charge > 0f && charge >= before;
            trying = false;
            barrel = spring.Step(barrel, turretTarget);
            // The rounds fly; the target moves on.
            Vector2 next = scenario.Path(t + Dt);
            for (int i = rounds.Count - 1; i >= 0; i--)
            {
                FlightState round = rounds[i];
                Vector2 from = round.Position;
                FlightIntegrator.Step(ref round, gun.Round, 1f);
                if (Closest(from, round.Position, next) <= scenario.HitRadius)
                {
                    hits++;
                    firstHit = firstHit < 0f ? t + Dt : firstHit;
                    rounds.RemoveAt(i);
                }
                else if (!round.IsLive || Vector2.Distance(round.Position, pivot) > 150f)
                {
                    rounds.RemoveAt(i);
                }
                else
                {
                    rounds[i] = round;
                }
            }
        }
        return new SimResult(fired, hits, firstHit, aiTicks, aiMs, aiBytes);
    }

    /// <summary>The native angle (the turret's BarrelRotation, Y down) of a world direction.</summary>
    private static float Native(Vector2 direction) => -MathF.Atan2(direction.Y, direction.X);

    private static float Closest(Vector2 a, Vector2 b, Vector2 p)
    {
        Vector2 ab = b - a;
        float along = ab.LengthSquared() < 1e-9f ? 0f : Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0f, 1f);
        return Vector2.Distance(a + ab * along, p);
    }
}
