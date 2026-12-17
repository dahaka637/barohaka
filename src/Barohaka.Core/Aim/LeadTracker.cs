using Barohaka.Core.Ballistics;
using Barohaka.Core.Mathematics;

namespace Barohaka.Core.Aim;

/// <summary>
/// Follows how fast a target's solution angle turns, so the barrel can lead the lead. Smoothed; limited to the turret's
/// top speed; reset when the solution jumps (the lead flipped side, the target crossed behind something) rather than
/// reading the jump as motion. A blink without a solution keeps the last lead and lets the rate fade, as a director's
/// regenerative tracking rides through a brief loss; past <see cref="Grace"/> it is forgotten. Time is passed in.
/// </summary>
public sealed class LeadTracker
{
    /// <summary>Smoothing of the rate, per second.</summary>
    public const float Smoothing = 12f;

    /// <summary>Largest change of the solution angle between solves still read as motion, radians.</summary>
    public const float MaxStep = 0.15f;

    /// <summary>How long a blink is ridden through, seconds: as long as the lock waits for a solution.</summary>
    public const double Grace = Targeting.AimAssist.LostGrace;

    /// <summary>Time constant of the rate's fade during a blink, seconds.</summary>
    public const float GraceFade = 0.2f;

    private float lastAngle;
    private double lastTime = double.NaN, fadedAt;

    /// <summary>The last solution's angle that hit, radians.</summary>
    public float LastAngle => lastAngle;

    /// <summary>When it was solved, NaN with none (or forgotten).</summary>
    public double LastHitAt => lastTime;

    /// <summary>Smoothed angular rate of the solution, rad/s.</summary>
    public float Rate { get; private set; }

    /// <summary>Feeds a new solution at <paramref name="now"/>; <paramref name="maxSpeed"/> bounds the rate, rad/s.</summary>
    public void Observe(in AimSolution solution, double now, float maxSpeed)
    {
        if (!solution.IsHit)
        {
            if (double.IsNaN(lastTime) || now - lastTime > Grace)
            {
                Reset();
            }
            else if (now > fadedAt)
            {
                Rate *= MathF.Exp(-(float)(now - fadedAt) / GraceFade);
                fadedAt = now;
            }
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
        lastTime = fadedAt = now;
    }

    /// <summary>Forgets the history.</summary>
    public void Reset()
    {
        Rate = 0f;
        lastTime = double.NaN;
    }
}
