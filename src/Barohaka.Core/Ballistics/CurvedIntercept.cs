using System.Numerics;
using Barohaka.Core.Mathematics;

namespace Barohaka.Core.Ballistics;

/// <summary>
/// The launch angle of a curved flight (a sinking round, a round in air, one crossing between them): each guess is flown
/// with the exact integrator and judged by its signed miss at the closest approach. The search starts from the previous
/// solution's angle when it agrees with the straight seed (seeded itself with the previous flight time), steps by the
/// secant until two misses straddle zero, then keeps that bracket with the Illinois rule (Dowell and Jarratt 1971),
/// falling back to bisection when a step does not halve the miss (Dekker), so it always closes. A guess the round cannot reach is stepped back toward the best one. At the cap the best
/// guess is taken when its round still passes within the accepted miss. A bracket that closes on a jump of the closest
/// approach is left once for a fresh search from the best guess (the root may lie just past the jump); a search that
/// never straddled the target, or closed on a jump again, finds no angle that hits: out of range. Pure, allocation-free,
/// bounded.
/// </summary>
internal static class CurvedIntercept
{
    /// <summary>How far the previous angle may be from the straight seed and still be trusted, radians.</summary>
    public const float WarmAgreement = 0.35f;

    /// <summary>A bracket this narrow that still misses straddles a jump of the closest approach, not a root, radians.</summary>
    public const float Collapsed = 1e-4f;

    /// <summary>
    /// Largest secant step, radians: on a nearly flat miss (a target far beyond reach) the secant would throw the round the
    /// other way round, where it passes the target on one side or the other a hundred metres off.
    /// </summary>
    public const float MaxStep = 0.5f;

    public static AimSolution Solve(in AimRequest request)
    {
        float seedTime = request.WarmFlightTime > 0f
            ? request.WarmFlightTime
            : Vector2.Distance(request.Launcher.Pivot, request.Target.Position) / request.Shot.EffectiveLaunchSpeed;
        if (!InterceptSolver.TryAimThrough(request, request.Target.At(request.TimeOffset + seedTime), out float seed, out _, out _))
        {
            return AimSolution.Fail(AimStatus.Outrun, 1);
        }
        float start = float.IsFinite(request.WarmAngle) && MathF.Abs(Angle.Delta(seed, request.WarmAngle)) < WarmAgreement ? request.WarmAngle : seed;

        // The search runs on the offset from the start, so the angle's wrap never cuts a step.
        float offset = 0f, previous = float.NaN, previousMiss = float.NaN;
        bool bracketed = false, escaped = false;
        float low = 0f, lowMiss = 0f, high = 0f, highMiss = 0f, lowSeen = 0f, highSeen = 0f;
        float reach = MathF.Max(Vector2.Distance(request.Launcher.Pivot, request.Target.Position), 1f);
        int kept = 0;
        Approach best = default;
        float bestOffset = 0f;
        for (int iteration = 1; iteration <= InterceptSolver.MaxAngleIterations; iteration++)
        {
            float angle = Angle.Wrap(start + offset);
            Approach approach = Simulate(request, angle);
            if (!approach.Reached)
            {
                if (iteration == 1)
                {
                    return AimSolution.Fail(AimStatus.OutOfRange, 1);
                }
                offset = (offset + bestOffset) / 2f; // overshot past the round's reach: back toward the best guess
                continue;
            }
            float miss = approach.SignedMiss;
            if (!best.Reached || MathF.Abs(miss) < MathF.Abs(best.SignedMiss))
            {
                (best, bestOffset) = (approach, offset);
            }
            if (MathF.Abs(miss) < InterceptSolver.CurvedMissTolerance)
            {
                return Hit(request, angle, approach, iteration);
            }
            float next;
            if (bracketed)
            {
                // Illinois: the new guess replaces the end of its own sign; an end kept twice has its miss halved.
                if (MathF.Sign(miss) == MathF.Sign(highMiss))
                {
                    (high, highMiss, highSeen) = (offset, miss, miss);
                    lowMiss *= kept == -1 ? 0.5f : 1f;
                    kept = -1;
                }
                else
                {
                    (low, lowMiss, lowSeen) = (offset, miss, miss);
                    highMiss *= kept == 1 ? 0.5f : 1f;
                    kept = 1;
                }
                if (Jump(low, lowSeen, high, highSeen, reach))
                {
                    if (escaped)
                    {
                        break;
                    }
                    // Closed on a jump of the closest approach; the root may lie just past it (a bracket formed across the
                    // jump, not across the root): search on once from the best guess, unbracketed.
                    (escaped, bracketed) = (true, false);
                    float span = MathF.Max(Vector2.Distance(request.Launcher.Pivot, best.TargetPoint), 1f);
                    (previous, previousMiss, offset) = (float.NaN, float.NaN, bestOffset + Math.Clamp(best.SignedMiss / span, -0.1f, 0.1f));
                    continue;
                }
                // Safeguarded (Dekker): a step that did not halve the miss is followed by bisection, which halves the
                // bracket for certain: a bracket around a jump of the closest approach closes in a few steps.
                next = MathF.Abs(miss) > 0.5f * MathF.Abs(previousMiss)
                    ? (low + high) / 2f
                    : (low * highMiss - high * lowMiss) / (highMiss - lowMiss);
            }
            else if (float.IsFinite(previousMiss) && MathF.Sign(miss) != MathF.Sign(previousMiss))
            {
                (bracketed, low, lowMiss, high, highMiss, lowSeen, highSeen) = (true, previous, previousMiss, offset, miss, previousMiss, miss);
                next = (low * highMiss - high * lowMiss) / (highMiss - lowMiss);
            }
            else if (float.IsFinite(previousMiss) && MathF.Abs(miss - previousMiss) > 1e-6f)
            {
                next = offset - Math.Clamp(miss * (offset - previous) / (miss - previousMiss), -MaxStep, MaxStep);
            }
            else
            {
                // First step: the miss subtends roughly miss / distance radians.
                float distance = MathF.Max(Vector2.Distance(request.Launcher.Pivot, approach.TargetPoint), 1f);
                next = offset + Math.Clamp(miss / distance, -0.1f, 0.1f);
            }
            (previous, previousMiss, offset) = (offset, miss, next);
        }
        if (best.Reached && MathF.Abs(best.SignedMiss) <= request.AcceptMiss)
        {
            return Hit(request, Angle.Wrap(start + bestOffset), best, InterceptSolver.MaxAngleIterations);
        }
        // No guess ever passed on either side of the target (the miss has a floor above zero: the round sinks or slows too
        // much to get there), or the two sides meet in a jump of the closest approach with no angle between them that
        // meets it: no angle hits, which is out of range, not a search that failed.
        // A search that already left one jump and still did not close has met the jump again, as far as twelve steps tell.
        bool unreachable = !bracketed || escaped || Jump(low, lowSeen, high, highSeen, reach);
        return AimSolution.Fail(unreachable ? AimStatus.OutOfRange : AimStatus.NoConvergence, InterceptSolver.MaxAngleIterations);
    }

    /// <summary>
    /// A bracket around a jump of the closest approach rather than a root: closed to nothing, or still missing at both ends
    /// by far more than a root allows (near one the miss is about the distance times the bracket's width, in radians).
    /// </summary>
    private static bool Jump(float low, float lowMiss, float high, float highMiss, float reach)
    {
        float width = MathF.Abs(high - low);
        return width < Collapsed || MathF.Min(MathF.Abs(lowMiss), MathF.Abs(highMiss)) > 4f * reach * width + 1f;
    }

    private static AimSolution Hit(in AimRequest request, float angle, in Approach approach, int iterations) =>
        new(AimStatus.Hit, angle, approach.Time, request.Launcher.MuzzleAt(angle), approach.TargetPoint, iterations);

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
