using System.Numerics;
using Barohaka.Core.Mathematics;

namespace Barohaka.Core.Ballistics;

/// <summary>Everything needed to aim one shot at one moving target.</summary>
/// <param name="Launcher">The weapon.</param>
/// <param name="Shot">The round.</param>
/// <param name="Target">The target's predicted motion, starting now.</param>
/// <param name="TimeOffset">Seconds between "now" and the moment the round leaves the barrel (network latency).</param>
/// <param name="HorizonSeconds">Longest flight considered.</param>
/// <param name="SubmergedFraction">1 underwater (outside hulls), 0 in dry air.</param>
/// <param name="WarmFlightTime">Flight time of the previous solution for this target, or a negative value for none.</param>
/// <param name="BurstReach">A round with a time fuse (the flak bolt) bursts at the horizon and throws fragments on, this
/// far beyond the burst point, sim units; 0 for rounds that do not.</param>
/// <param name="Medium">When the flight passes between water and air: how submerged a round is at a point (world sim
/// units), 0 in dry air to 1 underwater, as the game decides it each tick (with its one-tick delay,
/// <see cref="FlightIntegrator.SubmergedOnStep"/>); it replaces <paramref name="SubmergedFraction"/> and the flight is
/// simulated. Null when the whole flight is in one medium.</param>
public readonly record struct AimRequest(
    Launcher Launcher,
    ShotModel Shot,
    TargetMotion Target,
    float TimeOffset,
    float HorizonSeconds,
    float SubmergedFraction = 1f,
    float WarmFlightTime = -1f,
    float BurstReach = 0f,
    Func<Vector2, float>? Medium = null);

/// <summary>
/// Finds the launch angle whose round meets a moving target. Straight underwater flights (the common case) reduce to a
/// fixed point on flight time over a one-dimensional speed profile; curved flights search the angle with the exact
/// integrator. Pure, allocation-free and bounded: every loop has a fixed iteration cap (docs/03-aim-model.md §4).
/// </summary>
public static class InterceptSolver
{
    /// <summary>Flight-time agreement that ends the iteration, seconds.</summary>
    public const float TimeTolerance = 5e-4f;

    /// <summary>Miss distance accepted for curved flights, sim units (2 px).</summary>
    public const float CurvedMissTolerance = 0.02f;

    /// <summary>Iteration cap of the flight-time fixed point.</summary>
    public const int MaxTimeIterations = 16;

    /// <summary>Iteration cap of the angle search for curved flights.</summary>
    public const int MaxAngleIterations = 12;

    /// <summary>Muzzle refinements per aim (the spawn point moves with the barrel).</summary>
    private const int MuzzleRefinements = 3;

    /// <summary>Clearance beyond the barrel length a target needs to be shootable, sim units.</summary>
    public const float MuzzleClearance = 0.5f;

    /// <summary>Solves <paramref name="request"/>.</summary>
    public static AimSolution Solve(in AimRequest request)
    {
        if (!request.Shot.IsValid || !Vectors.IsFinite(request.Target.Position) || !Vectors.IsFinite(request.Target.Velocity)
            || !Vectors.IsFinite(request.Launcher.Pivot) || !(request.HorizonSeconds > 0f))
        {
            return AimSolution.Fail(AimStatus.Invalid);
        }
        float barrelLength = request.Launcher.MuzzleOffset.Length();
        Vector2 now = request.Target.At(request.TimeOffset);
        if (Vector2.Distance(request.Launcher.Pivot, now) < barrelLength + MuzzleClearance)
        {
            if (!request.Launcher.StrikesWithinReach)
            {
                return AimSolution.Fail(AimStatus.TooClose);
            }
            // Point blank: the barrel straight at it from the pivot; the round meets it on its way out.
            float angle = Angle.Of(now - request.Launcher.Pivot);
            return request.Launcher.Arc.Contains(angle)
                ? new AimSolution(AimStatus.Hit, angle, 0f, request.Launcher.MuzzleAt(angle), now, 1)
                : AimSolution.Fail(AimStatus.OutsideArc);
        }
        AimSolution solution = request.Shot.Hitscan
            ? SolveHitscan(request)
            : request.Medium is null && request.SubmergedFraction >= 1f && request.Shot.IsStraightUnderwater
                ? SolveStraight(request)
                : SolveCurved(request);
        if (solution.Status == AimStatus.OutOfRange && request.BurstReach > 0f && !request.Shot.Hitscan)
        {
            solution = SolveBurst(request);
        }
        if (solution.IsHit && !request.Launcher.Arc.Contains(solution.Angle))
        {
            return solution with { Status = AimStatus.OutsideArc };
        }
        return solution;
    }

    /// <summary>
    /// A target beyond the bolt's fuse: the bolt bursts at the horizon and its fragments fly on along its line. Aim at
    /// where the target will be at the burst, and accept it when the burst point is within the fragments' reach of it.
    /// The fragments' own flight time is not added: the lead is slightly short for far targets.
    /// </summary>
    private static AimSolution SolveBurst(in AimRequest request)
    {
        float time = request.HorizonSeconds;
        Vector2 aimPoint = request.Target.At(time + request.TimeOffset);
        if (!TryAimThrough(request, aimPoint, out float angle, out Vector2 muzzle, out _))
        {
            return AimSolution.Fail(AimStatus.Outrun, 1);
        }
        var state = new FlightState(muzzle, FlightIntegrator.LaunchVelocity(request.Shot, Angle.Direction(angle), request.Launcher.CarrierVelocity))
        {
            Origin = request.Launcher.Pivot,
            OriginVelocity = request.Launcher.CarrierVelocity,
        };
        int ticks = (int)(time / GamePhysics.TickSeconds);
        float flag = request.Medium?.Invoke(muzzle) ?? request.SubmergedFraction;
        for (int tick = 0; tick < ticks && state.IsLive; tick++)
        {
            FlightIntegrator.Step(ref state, request.Shot,
                request.Medium is { } medium ? FlightIntegrator.SubmergedOnStep(medium, state.Position, ref flag) : request.SubmergedFraction);
        }
        return Vector2.Distance(state.Position, aimPoint) <= request.BurstReach
            ? new AimSolution(AimStatus.Hit, angle, time, muzzle, aimPoint, 1)
            : AimSolution.Fail(AimStatus.OutOfRange, 1);
    }

    private static AimSolution SolveHitscan(in AimRequest request)
    {
        Vector2 aimPoint = request.Target.At(request.TimeOffset);
        if (!TryAimThrough(request, aimPoint, out float angle, out Vector2 muzzle, out _))
        {
            return AimSolution.Fail(AimStatus.Invalid);
        }
        if (Vector2.Distance(muzzle, aimPoint) > MathF.Min(request.Shot.HitscanRange, GamePhysics.MaxHitscanRange))
        {
            return AimSolution.Fail(AimStatus.OutOfRange, 1);
        }
        return new AimSolution(AimStatus.Hit, angle, 0f, muzzle, aimPoint, 1);
    }

    private static AimSolution SolveStraight(in AimRequest request)
    {
        float time = request.WarmFlightTime >= 0f
            ? request.WarmFlightTime
            : Vector2.Distance(request.Launcher.Pivot, request.Target.Position) / request.Shot.EffectiveLaunchSpeed;

        // Secant on g(t) = flightTime(aimPoint(t)) - t, falling back to plain fixed-point steps.
        float previousTime = float.NaN, previousResidual = float.NaN;
        bool alwaysLate = true;
        for (int iteration = 1; iteration <= MaxTimeIterations; iteration++)
        {
            Vector2 aimPoint = request.Target.At(time + request.TimeOffset);
            if (!TryAimThrough(request, aimPoint, out float angle, out Vector2 muzzle, out float speed))
            {
                return AimSolution.Fail(AimStatus.Outrun, iteration);
            }
            float distance = Vector2.Distance(muzzle, aimPoint);
            if (!StraightFlight.TryTimeToDistance(speed, request.Shot, distance, request.HorizonSeconds, out float flightTime))
            {
                return AimSolution.Fail(AimStatus.OutOfRange, iteration);
            }
            float residual = flightTime - time;
            if (MathF.Abs(residual) < TimeTolerance)
            {
                return new AimSolution(AimStatus.Hit, angle, flightTime, muzzle, aimPoint, iteration);
            }
            alwaysLate &= residual > 0f;
            float next = flightTime;
            if (float.IsFinite(previousResidual) && MathF.Abs(residual - previousResidual) > 1e-7f)
            {
                float secant = time - residual * (time - previousTime) / (residual - previousResidual);
                if (float.IsFinite(secant) && secant >= 0f && secant <= request.HorizonSeconds)
                {
                    next = secant;
                }
            }
            previousTime = time;
            previousResidual = residual;
            time = next;
        }
        // A round that always arrives later than assumed is chasing a target that outpaces its decaying speed.
        return AimSolution.Fail(alwaysLate ? AimStatus.OutOfRange : AimStatus.NoConvergence, MaxTimeIterations);
    }

    /// <summary>
    /// Launch angle whose round (with the carrier's velocity added, as the game does) moves straight toward
    /// <paramref name="aimPoint"/>. Outputs the muzzle position and the speed the round actually travels at.
    /// </summary>
    private static bool TryAimThrough(in AimRequest request, Vector2 aimPoint, out float angle, out Vector2 muzzle, out float speed)
    {
        Launcher launcher = request.Launcher;
        float ownSpeed = request.Shot.EffectiveLaunchSpeed;
        angle = Angle.Of(aimPoint - launcher.Pivot);
        muzzle = launcher.MuzzleAt(angle);
        speed = ownSpeed;
        for (int refinement = 0; refinement < MuzzleRefinements; refinement++)
        {
            Vector2 toTarget = aimPoint - muzzle;
            float length = toTarget.Length();
            if (length < 1e-4f)
            {
                return true;
            }
            Vector2 travel = toTarget / length;
            Vector2 launchDirection = travel;
            speed = ownSpeed;
            if (request.Shot.InheritsCarrierVelocity && !request.Shot.Hitscan)
            {
                // Solve |λ·travel - carrier| = ownSpeed for λ > 0: the round's own push plus the carrier's velocity
                // must point along the travel direction.
                Vector2 carrier = launcher.CarrierVelocity;
                float along = Vector2.Dot(travel, carrier);
                float discriminant = along * along - carrier.LengthSquared() + ownSpeed * ownSpeed;
                if (discriminant < 0f)
                {
                    return false;
                }
                float lambda = along + MathF.Sqrt(discriminant);
                if (lambda <= 0f)
                {
                    return false;
                }
                if (lambda * lambda < GamePhysics.CarrierInheritSpeedSquared)
                {
                    launchDirection = (travel * lambda - carrier) / ownSpeed;
                    speed = lambda;
                }
            }
            angle = Angle.Of(launchDirection);
            muzzle = launcher.MuzzleAt(angle);
        }
        return true;
    }

    private static AimSolution SolveCurved(in AimRequest request)
    {
        // Seed with the straight-line answer, then correct the angle by the signed miss of a full simulation.
        Vector2 aimPoint = request.Target.At(request.TimeOffset
            + Vector2.Distance(request.Launcher.Pivot, request.Target.Position) / request.Shot.EffectiveLaunchSpeed);
        if (!TryAimThrough(request, aimPoint, out float angle, out _, out _))
        {
            return AimSolution.Fail(AimStatus.Outrun, 1);
        }

        float previousAngle = float.NaN, previousMiss = float.NaN;
        const float probeStep = 0.01f;
        for (int iteration = 1; iteration <= MaxAngleIterations; iteration++)
        {
            Approach approach = Simulate(request, angle);
            if (!approach.Reached)
            {
                return AimSolution.Fail(AimStatus.OutOfRange, iteration);
            }
            if (MathF.Abs(approach.SignedMiss) < CurvedMissTolerance)
            {
                return new AimSolution(AimStatus.Hit, angle, approach.Time, request.Launcher.MuzzleAt(angle), approach.TargetPoint, iteration);
            }
            float next;
            if (float.IsFinite(previousMiss) && MathF.Abs(approach.SignedMiss - previousMiss) > 1e-6f)
            {
                next = angle - approach.SignedMiss * Angle.Delta(previousAngle, angle) / (approach.SignedMiss - previousMiss);
            }
            else
            {
                // First step: the miss subtends roughly miss / distance radians.
                float distance = MathF.Max(Vector2.Distance(request.Launcher.Pivot, approach.TargetPoint), 1f);
                next = angle + Math.Clamp(approach.SignedMiss / distance, -probeStep * 10f, probeStep * 10f);
            }
            previousAngle = angle;
            previousMiss = approach.SignedMiss;
            angle = Angle.Wrap(next);
        }
        return AimSolution.Fail(AimStatus.NoConvergence, MaxAngleIterations);
    }

    private readonly record struct Approach(bool Reached, float Time, float SignedMiss, Vector2 TargetPoint);

    /// <summary>
    /// Flies a round at <paramref name="angle"/> and finds its closest approach to the target. The miss is signed:
    /// positive when the target is to the left of the round's path (a larger angle would close it).
    /// </summary>
    private static Approach Simulate(in AimRequest request, float angle)
    {
        Vector2 direction = Angle.Direction(angle);
        var state = new FlightState(request.Launcher.MuzzleAt(angle),
            FlightIntegrator.LaunchVelocity(request.Shot, direction, request.Launcher.CarrierVelocity))
        {
            // A rope pulls toward the turret's pivot (Rope.GetSourcePos), which travels with the submarine.
            Origin = request.Launcher.Pivot,
            OriginVelocity = request.Launcher.CarrierVelocity,
        };
        int maxTicks = (int)MathF.Ceiling(request.HorizonSeconds / GamePhysics.TickSeconds);
        float flag = request.Medium?.Invoke(state.Position) ?? request.SubmergedFraction;
        float bestDistance = float.MaxValue;
        Approach best = default;
        for (int tick = 1; tick <= maxTicks; tick++)
        {
            Vector2 previous = state.Position;
            FlightIntegrator.Step(ref state, request.Shot,
                request.Medium is { } medium ? FlightIntegrator.SubmergedOnStep(medium, previous, ref flag) : request.SubmergedFraction);
            float startTime = (tick - 1) * GamePhysics.TickSeconds;
            Vector2 targetStart = request.Target.At(startTime + request.TimeOffset);
            Vector2 targetEnd = request.Target.At(startTime + GamePhysics.TickSeconds + request.TimeOffset);
            float distance = Vectors.ClosestApproach(previous, state.Position, targetStart, targetEnd, out float fraction);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                Vector2 round = Vector2.Lerp(previous, state.Position, fraction);
                Vector2 target = Vector2.Lerp(targetStart, targetEnd, fraction);
                float side = Vectors.Cross(state.Position - previous, target - round);
                best = new Approach(true, startTime + fraction * GamePhysics.TickSeconds, MathF.CopySign(distance, side), target);
            }
            else if (distance > bestDistance * 1.5f + 1f)
            {
                break;
            }
            if (!state.IsLive)
            {
                break;
            }
        }
        // A closest approach at the very end of a dying flight is not a hit; the round fell short.
        return best.Reached && MathF.Abs(best.SignedMiss) > 5f && !state.IsLive ? best with { Reached = false } : best;
    }
}
