using System.Numerics;

namespace Barohaka.Core.Ballistics;

/// <summary>Where a target will be: constant acceleration that saturates after <see cref="AccelerationHorizon"/>.</summary>
/// <param name="Position">World position now, sim units.</param>
/// <param name="Velocity">Velocity relative to the frame the round flies in (the world, or the submarine it is fired inside), sim/s.</param>
/// <param name="Acceleration">World acceleration, sim/s². Estimated, so trusted only for a short horizon.</param>
public readonly record struct TargetMotion(Vector2 Position, Vector2 Velocity, Vector2 Acceleration)
{
    /// <summary>Seconds after which the estimated acceleration stops changing the velocity.</summary>
    public const float AccelerationHorizon = 1.5f;

    /// <summary>Predicted position after <paramref name="seconds"/>.</summary>
    public Vector2 At(float seconds)
    {
        float accelerating = MathF.Min(seconds, AccelerationHorizon);
        return Position + Velocity * seconds
            + Acceleration * (0.5f * accelerating * accelerating + accelerating * (seconds - accelerating));
    }

}
