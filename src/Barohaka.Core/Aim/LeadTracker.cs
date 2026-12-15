using Barohaka.Core.Ballistics;
using Barohaka.Core.Mathematics;

namespace Barohaka.Core.Aim;

/// <summary>
/// Follows how fast a target's solution angle turns, so the barrel can lead the lead. Smoothed; limited to the turret's
/// top speed; reset when there is no solution or when the solution jumps (the lead flipped side, the target crossed behind
/// something) rather than reading the jump as motion. Time is passed in.
/// </summary>
public sealed class LeadTracker
{
    /// <summary>Smoothing of the rate, per second.</summary>
    public const float Smoothing = 12f;

    /// <summary>Largest change of the solution angle between solves still read as motion, radians.</summary>
    public const float MaxStep = 0.15f;

    private float lastAngle;
    private double lastTime = double.NaN;

    /// <summary>Smoothed angular rate of the solution, rad/s.</summary>
    public float Rate { get; private set; }

    /// <summary>Feeds a new solution at <paramref name="now"/>; <paramref name="maxSpeed"/> bounds the rate, rad/s.</summary>
    public void Observe(in AimSolution solution, double now, float maxSpeed)
    {
        if (!solution.IsHit)
        {
            Reset();
            return;
        }
        if (!double.IsNaN(lastTime) && now > lastTime)
        {
            float step = Angle.Delta(lastAngle, solution.Angle);
            if (MathF.Abs(step) <= MaxStep)
            {
                float dt = (float)(now - lastTime);
                float rate = Math.Clamp(step / dt, -maxSpeed, maxSpeed);
                Rate += (rate - Rate) * (1f - MathF.Exp(-Smoothing * dt));
            }
            else
            {
                Rate = 0f;
            }
        }
        lastAngle = solution.Angle;
        lastTime = now;
    }

    /// <summary>Forgets the history.</summary>
    public void Reset()
    {
        Rate = 0f;
        lastTime = double.NaN;
    }
}
