using System.Numerics;
using Barohaka.Core.Ballistics;

namespace Barohaka.Core.Aim;

/// <summary>Where a locked barrel should point (world angle φ) and how fast that reference moves.</summary>
public readonly record struct Steering(float Angle, float Rate);

/// <summary>
/// Where a locked barrel should point (docs/03 §6): on the lead, extrapolated by its rate over the solution's age. While
/// the lock waits for a solution it keeps steering (<see cref="Hold"/>), so a blink of the solution does not stop the
/// barrel that will be needed again a moment later.
/// </summary>
public static class SteeringReference
{
    /// <param name="solution">Latest solution for the locked target; a hit (the lock steers only then).</param>
    /// <param name="rate">Its angular rate (<see cref="LeadTracker.Rate"/>), rad/s.</param>
    /// <param name="ageSeconds">Time since that solution plus the command delay.</param>
    public static Steering Choose(in AimSolution solution, float rate, float ageSeconds) =>
        new(solution.Angle + rate * ageSeconds, rate);

    /// <summary>
    /// The reference whatever the latest solution: on a hit, the lead; outside the arc, toward it (the barrel's controller
    /// stops at the arc's edge, where the lead will come back in); without one, the last lead carried on by its fading rate
    /// for <see cref="LeadTracker.Grace"/>; then none, and the barrel is left alone. A shot blocked by a hull, a wreck or
    /// rock gets none: the barrel goes back to the player rather than into the obstacle.
    /// </summary>
    /// <param name="latest">The locked target's latest solution, whatever its status.</param>
    /// <param name="blocked">Its line of fire is blocked.</param>
    /// <param name="solvedAt">When it was solved, seconds.</param>
    /// <param name="lead">The target's lead rate and last hit.</param>
    /// <param name="now">Now, seconds.</param>
    /// <param name="delay">The command delay added to every age, seconds.</param>
    public static Steering? Hold(in AimSolution latest, bool blocked, double solvedAt, LeadTracker lead, double now, float delay)
    {
        if (blocked)
        {
            return null;
        }
        if (latest.IsHit || latest.Status == AimStatus.OutsideArc)
        {
            return Choose(latest, lead.Rate, (float)(now - solvedAt) + delay);
        }
        double since = now - lead.LastHitAt;
        return since <= LeadTracker.Grace ? new Steering(lead.LastAngle + lead.Rate * ((float)since + delay), lead.Rate) : null;
    }
}
