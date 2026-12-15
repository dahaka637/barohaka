using System.Numerics;
using Barohaka.Core.Mathematics;

namespace Barohaka.Core.Targeting;

/// <summary>
/// Estimates a target's acceleration from the velocities the game reports, smoothed so that network jitter and animation
/// do not read as manoeuvres. One instance per tracked target; time is passed in.
/// </summary>
public sealed class MotionEstimator
{
    /// <summary>Smoothing time constant, seconds.</summary>
    public const float TimeConstant = 0.3f;

    /// <summary>Largest acceleration believed, sim/s²; more is a teleport, a collision or a correction packet.</summary>
    public const float MaxAcceleration = 15f;

    /// <summary>Gap after which history is discarded, seconds.</summary>
    public const float MaxGap = 0.5f;

    private Vector2 lastVelocity;
    private double lastTime = double.NaN;

    /// <summary>Current smoothed acceleration, sim/s².</summary>
    public Vector2 Acceleration { get; private set; }

    /// <summary>Feeds the velocity observed at <paramref name="now"/>.</summary>
    public void Observe(Vector2 velocity, double now)
    {
        if (!Vectors.IsFinite(velocity))
        {
            return;
        }
        double dt = now - lastTime;
        if (double.IsNaN(lastTime) || dt > MaxGap || dt < 0)
        {
            Acceleration = Vector2.Zero;
        }
        else if (dt > 1e-4)
        {
            Vector2 sample = Vectors.ClampLength((velocity - lastVelocity) / (float)dt, MaxAcceleration);
            float blend = 1f - MathF.Exp(-(float)dt / TimeConstant);
            Acceleration = Vector2.Lerp(Acceleration, sample, blend);
        }
        else
        {
            return;
        }
        lastVelocity = velocity;
        lastTime = now;
    }

    /// <summary>Forgets the history (target changed).</summary>
    public void Reset()
    {
        Acceleration = Vector2.Zero;
        lastTime = double.NaN;
    }
}
