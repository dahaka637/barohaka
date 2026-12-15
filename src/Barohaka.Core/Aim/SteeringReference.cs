using System.Numerics;
using Barohaka.Core.Ballistics;

namespace Barohaka.Core.Aim;

/// <summary>Where a locked barrel should point (world angle φ) and how fast that reference moves.</summary>
public readonly record struct Steering(float Angle, float Rate);

/// <summary>
/// The lock's choice of reference (docs/03 §6): on the lead when a shot reaches (extrapolated by its rate over the
/// solution's age, obstructed or not); otherwise on the reachable angle nearest the target — the arc limit when the lead
/// is outside the arc, the target's bearing for any other reason — waiting there to resume. A target too close to shoot
/// sits at the pivot, where its bearing spins with every small move: the barrel then stays where it is.
/// </summary>
public static class SteeringReference
{
    /// <param name="solution">Latest solution for the locked target.</param>
    /// <param name="rate">Its angular rate (<see cref="LeadTracker.Rate"/>), rad/s.</param>
    /// <param name="ageSeconds">Time since that solution plus the command delay.</param>
    /// <param name="pivot">Weapon pivot, world units.</param>
    /// <param name="target">Target position, same units.</param>
    /// <param name="arc">Angles the barrel can reach.</param>
    /// <param name="barrel">The barrel's current (or predicted) world angle.</param>
    public static Steering Choose(in AimSolution solution, float rate, float ageSeconds, Vector2 pivot, Vector2 target, AngleArc arc, float barrel)
    {
        if (solution.IsHit)
        {
            return new Steering(solution.Angle + rate * ageSeconds, rate);
        }
        float angle = solution.Status switch
        {
            AimStatus.OutsideArc => solution.Angle,
            AimStatus.TooClose => barrel,
            _ => Mathematics.Angle.Of(target - pivot),
        };
        return new Steering(arc.Clamp(angle), 0f);
    }
}
