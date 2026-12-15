using Barohaka.Core.Mathematics;

namespace Barohaka.Core.Aim;

/// <summary>Rotation of a barrel: angle and angular velocity, in the turret's own convention (its <c>BarrelRotation</c>).</summary>
/// <param name="Rotation">Barrel angle, radians.</param>
/// <param name="AngularVelocity">Radians per second.</param>
public readonly record struct BarrelState(float Rotation, float AngularVelocity);

/// <summary>
/// The spring that turns a turret toward its commanded angle, as <c>Turret.Update</c> runs it every fixed tick:
/// <c>ω += (error·stiffness − ω·damping)·dt</c>, clamped to the maximum speed, then the angle integrates and bounces off
/// its limits. Parameters are the skill-interpolated values the game computes for the current operator.
/// </summary>
/// <param name="Stiffness">Spring stiffness for this operator (<c>SpringStiffnessLow/HighSkill</c> lerped).</param>
/// <param name="Damping">Spring damping for this operator.</param>
/// <param name="MaxSpeed">Rotation speed cap, rad/s (including the charging modifier, when charging).</param>
/// <param name="MinRotation">Lower rotation limit, radians.</param>
/// <param name="MaxRotation">Upper rotation limit, radians.</param>
public readonly record struct TurretDynamics(float Stiffness, float Damping, float MaxSpeed, float MinRotation, float MaxRotation)
{
    /// <summary>Fixed tick the game integrates the spring with, seconds.</summary>
    public const float Tick = 1f / 60f;

    /// <summary>True when the limits leave no freedom (a fixed weapon).</summary>
    public bool IsFixed => MathF.Abs(MaxRotation - MinRotation) < 1e-4f;

    /// <summary>True when the barrel can spin all the way around.</summary>
    public bool IsUnlimited => MaxRotation - MinRotation >= Angle.Tau;

    /// <summary>Middle of the limits.</summary>
    public float Center => (MinRotation + MaxRotation) / 2f;

    /// <summary>Half of the range between the limits.</summary>
    public float HalfRange => (MaxRotation - MinRotation) / 2f;

    /// <summary>The commanded angle the game would actually chase after clamping it to the limits.</summary>
    public float ClampTarget(float target)
    {
        float fromCenter = Angle.Wrap(target - Center);
        return MathF.Abs(fromCenter) > HalfRange ? (fromCenter < 0f ? MinRotation : MaxRotation) : target;
    }

    /// <summary>The error the spring sees, with the game's rule for going around the limits rather than through them.</summary>
    public float Error(float rotation, float target)
    {
        float error = Angle.Wrap(target - rotation);
        if (!IsUnlimited)
        {
            float fromCenter = Angle.Wrap(rotation - Center);
            float toMax = Angle.Wrap(target - MaxRotation);
            float toMin = Angle.Wrap(target - MinRotation);
            if (MathF.Abs(toMax) < MathF.Abs(toMin) && fromCenter < 0f && error < 0f)
            {
                error += Angle.Tau;
            }
            else if (MathF.Abs(toMax) > MathF.Abs(toMin) && fromCenter > 0f && error > 0f)
            {
                error -= Angle.Tau;
            }
        }
        return error;
    }

    /// <summary>Advances the barrel by one tick toward <paramref name="target"/>, exactly as <c>Turret.Update</c>.</summary>
    public BarrelState Step(BarrelState state, float target)
    {
        if (IsFixed)
        {
            return state;
        }
        target = ClampTarget(target);
        float error = Error(state.Rotation, target);
        float velocity = state.AngularVelocity + (error * Stiffness - state.AngularVelocity * Damping) * Tick;
        velocity = Math.Clamp(velocity, -MaxSpeed, MaxSpeed);
        float rotation = state.Rotation + velocity * Tick;
        float fromCenter = Angle.Wrap(rotation - Center);
        if (fromCenter < -HalfRange)
        {
            rotation = MinRotation;
            velocity *= -0.5f;
        }
        else if (fromCenter > HalfRange)
        {
            rotation = MaxRotation;
            velocity *= -0.5f;
        }
        return new BarrelState(rotation, velocity);
    }
}
