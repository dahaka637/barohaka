using System.Numerics;
using Barohaka.Core.Mathematics;

namespace Barohaka.Core.Ballistics;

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
                : CurvedIntercept.Solve(request);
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
    internal static bool TryAimThrough(in AimRequest request, Vector2 aimPoint, out float angle, out Vector2 muzzle, out float speed)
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
}
