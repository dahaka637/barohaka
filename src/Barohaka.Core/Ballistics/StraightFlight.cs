namespace Barohaka.Core.Ballistics;

/// <summary>
/// Distance along a straight underwater flight, for rounds where buoyancy cancels gravity
/// (<see cref="ShotModel.IsStraightUnderwater"/>). The speed then obeys one-dimensional drag and damping, so distance
/// depends only on the launch speed, never on the direction. Stepped tick by tick to match the game's discrete
/// integration exactly. Roped rounds never fly straight.
/// </summary>
public static class StraightFlight
{
    /// <summary>
    /// Time, in seconds, a round of <paramref name="shot"/> launched at <paramref name="launchSpeed"/> needs to cover
    /// <paramref name="distance"/>, interpolated within the tick. Returns false when it stops dealing damage, or the horizon
    /// passes, first.
    /// </summary>
    public static bool TryTimeToDistance(float launchSpeed, in ShotModel shot, float distance, float horizonSeconds, out float seconds)
    {
        const float dt = GamePhysics.TickSeconds;
        seconds = 0f;
        if (distance <= 0f)
        {
            return true;
        }
        float speed = launchSpeed;
        float travelled = 0f;
        int maxTicks = (int)MathF.Ceiling(horizonSeconds / dt);
        for (int tick = 1; tick <= maxTicks; tick++)
        {
            if (speed * speed < GamePhysics.DeactivationSpeedSquared)
            {
                return false;
            }
            speed = Advance(speed, shot);
            float step = speed * dt;
            if (travelled + step >= distance)
            {
                seconds = (tick - 1 + (distance - travelled) / step) * dt;
                return true;
            }
            travelled += step;
        }
        return false;
    }

    /// <summary>Greatest distance the round covers while it still deals damage, or before the horizon, sim units.</summary>
    public static float Reach(float launchSpeed, in ShotModel shot, float horizonSeconds)
    {
        const float dt = GamePhysics.TickSeconds;
        float speed = launchSpeed;
        float travelled = 0f;
        int maxTicks = (int)MathF.Ceiling(horizonSeconds / dt);
        for (int tick = 0; tick < maxTicks && speed * speed >= GamePhysics.DeactivationSpeedSquared; tick++)
        {
            speed = Advance(speed, shot);
            travelled += speed * dt;
        }
        return travelled;
    }

    /// <summary>One tick of speed: drag, then damping (<c>Island.Solve</c>).</summary>
    private static float Advance(float speed, in ShotModel shot) =>
        (speed - shot.SubmergedDragK * speed * speed * GamePhysics.TickSeconds) * shot.DampingFactor;
}
