using System.Numerics;

namespace Barohaka.Core.Ballistics;

/// <summary>Outcome of an aiming attempt. Anything but <see cref="Hit"/> means "do not steer to this".</summary>
public enum AimStatus : byte
{
    /// <summary>Not computed yet.</summary>
    None,

    /// <summary>A launch angle that meets the target.</summary>
    Hit,

    /// <summary>The meeting point lies beyond the round's reach or the prediction horizon.</summary>
    OutOfRange,

    /// <summary>The angle exists but the barrel cannot turn there.</summary>
    OutsideArc,

    /// <summary>The submarine outruns its own round in that direction.</summary>
    Outrun,

    /// <summary>The target is within the barrel's own length of the pivot: every muzzle position is already past it.</summary>
    TooClose,

    /// <summary>The iteration did not settle (target much faster than the round, or degenerate input).</summary>
    NoConvergence,

    /// <summary>Invalid input (non-finite numbers, zero speed).</summary>
    Invalid,
}

/// <summary>A launch angle and where it meets the target.</summary>
/// <param name="Status">Whether this is usable.</param>
/// <param name="Angle">World launch angle, radians, Y up.</param>
/// <param name="FlightTime">Seconds from launch to impact (excluding any latency offset).</param>
/// <param name="Muzzle">Spawn point at that angle, sim units.</param>
/// <param name="Impact">Predicted meeting point, sim units.</param>
/// <param name="Iterations">Iterations spent, for diagnostics.</param>
public readonly record struct AimSolution(AimStatus Status, float Angle, float FlightTime, Vector2 Muzzle, Vector2 Impact, int Iterations)
{
    /// <summary>True when the solution can be steered to.</summary>
    public bool IsHit => Status == AimStatus.Hit;

    /// <summary>A failed solution with a reason.</summary>
    public static AimSolution Fail(AimStatus status, int iterations = 0) => new(status, 0f, 0f, default, default, iterations);
}
