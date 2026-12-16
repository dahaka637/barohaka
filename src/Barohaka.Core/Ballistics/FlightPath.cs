using System.Numerics;

namespace Barohaka.Core.Ballistics;

/// <summary>The path a round would fly if fired now, sampled for drawing (the fire-control map).</summary>
public static class FlightPath
{
    /// <summary>
    /// Writes the launch point, then the round's position every <paramref name="ticksPerPoint"/> game ticks, until it
    /// stops dealing damage, the horizon passes or <paramref name="points"/> is full; the last point is where it stopped.
    /// Same physics as the solver (<see cref="FlightIntegrator"/>, rope anchored at the pivot). Hitscan: muzzle and ray end.
    /// </summary>
    /// <param name="model">The round.</param>
    /// <param name="launcher">The weapon.</param>
    /// <param name="angle">World launch angle.</param>
    /// <param name="submergedFraction">1 underwater, 0 in dry air.</param>
    /// <param name="horizonSeconds">Longest flight sampled.</param>
    /// <param name="ticksPerPoint">Game ticks between points.</param>
    /// <param name="points">Output points, world sim units.</param>
    /// <param name="times">Optional: seconds since launch of each point (same length as <paramref name="points"/>, or empty).</param>
    /// <param name="medium">Optional: how submerged the round is at a point, replacing <paramref name="submergedFraction"/>
    /// when the flight passes between water and air (<see cref="AimRequest.Medium"/>).</param>
    /// <returns>Points written.</returns>
    public static int Sample(in ShotModel model, in Launcher launcher, float angle, float submergedFraction, float horizonSeconds,
        int ticksPerPoint, Span<Vector2> points, Span<float> times = default, Func<Vector2, float>? medium = null)
    {
        bool timed = times.Length >= points.Length;
        if (points.Length < 2 || !model.IsValid)
        {
            return 0;
        }
        var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        Vector2 muzzle = launcher.MuzzleAt(angle);
        points[0] = muzzle;
        if (timed)
        {
            times[0] = 0f;
        }
        if (model.Hitscan)
        {
            points[1] = muzzle + direction * model.HitscanRange;
            if (timed)
            {
                times[1] = 0f;
            }
            return 2;
        }
        var state = new FlightState(muzzle, FlightIntegrator.LaunchVelocity(model, direction, launcher.CarrierVelocity))
        {
            Origin = launcher.Pivot,
            OriginVelocity = launcher.CarrierVelocity,
        };
        float flag = medium?.Invoke(muzzle) ?? submergedFraction;
        int count = 1;
        int ticks = (int)(horizonSeconds / GamePhysics.TickSeconds);
        int every = Math.Max(1, ticksPerPoint);
        for (int tick = 1; tick <= ticks && count < points.Length; tick++)
        {
            FlightIntegrator.Step(ref state, model, medium is null ? submergedFraction : FlightIntegrator.SubmergedOnStep(medium, state.Position, ref flag));
            if (!state.IsLive || tick == ticks || count == points.Length - 1 || tick % every == 0)
            {
                if (timed)
                {
                    times[count] = tick * GamePhysics.TickSeconds;
                }
                points[count++] = state.Position;
                if (!state.IsLive || tick == ticks || count == points.Length)
                {
                    break;
                }
            }
        }
        return count;
    }
}
