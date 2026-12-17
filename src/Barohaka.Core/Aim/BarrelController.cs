using Barohaka.Core.Mathematics;

namespace Barohaka.Core.Aim;

/// <summary>
/// Chooses the angle to command so the barrel follows a moving reference without the spring's lag or overshoot.
/// It inverts <see cref="TurretDynamics.Step"/>: from the desired angular velocity for the next tick it solves the error
/// the spring must see, and commands <c>rotation + error</c>. The desired velocity is the reference's own rate plus a
/// proportional pull toward it, saturated below the turret's top speed (docs/03-aim-model.md §5).
/// </summary>
public static class BarrelController
{
    /// <summary>
    /// Pull toward the reference, 1/s: a position error decays with a 1/<c>Gain</c> time constant (40 ms, 42 % of the error
    /// a tick; a 20° correction settles to half a degree in 0.17 s). Since the step is inverted exactly, a firmer pull barely
    /// changes how much of the lead's own jitter reaches the barrel (simulated: 0.40° at 14, 0.41° at 25).
    /// </summary>
    public const float Gain = 25f;

    /// <summary>Fraction of the top speed the controller asks for, leaving room to brake.</summary>
    public const float SpeedMargin = 0.97f;

    /// <summary>Fraction of the ideal braking speed used, covering the discrete step and the one-tick command delay.</summary>
    public const float BrakingMargin = 0.8f;

    /// <summary>Largest error the controller commands, short of π so the game never wraps it the other way.</summary>
    public const float MaxCommandError = MathF.PI * 0.95f;

    /// <summary>
    /// The angle to command so the barrel, starting at <paramref name="state"/>, tracks a reference that is at
    /// <paramref name="reference"/> at that same instant and moves at <paramref name="referenceRate"/> rad/s.
    /// </summary>
    public static float Command(in TurretDynamics dynamics, BarrelState state, float reference, float referenceRate)
    {
        if (dynamics.IsFixed || dynamics.Stiffness <= 1e-4f)
        {
            return reference;
        }
        float maxSpeed = dynamics.MaxSpeed * SpeedMargin;
        float positionError;
        if (dynamics.IsUnlimited)
        {
            positionError = Angle.Wrap(reference - state.Rotation);
        }
        else
        {
            // On a limited arc the way to the reference is through the arc, never across the gap: take the reference's
            // representation inside the arc and subtract directly (the barrel itself stays inside [min, max]).
            float inside = Math.Clamp(dynamics.Center + Angle.Wrap(reference - dynamics.Center), dynamics.MinRotation, dynamics.MaxRotation);
            positionError = inside - state.Rotation;
        }

        // Braking-aware pull: never ask for more speed than can still be shed before the reference. The braking deceleration
        // comes from the largest error the controller can command against the motion — on a limited arc, only as far as the
        // limit behind the barrel (damping helps braking too, but is left out as margin).
        float brakingError = dynamics.IsUnlimited ? MaxCommandError
            : MathF.Min(MaxCommandError, positionError > 0f ? state.Rotation - dynamics.MinRotation : dynamics.MaxRotation - state.Rotation);
        float brakingAcceleration = MathF.Max(dynamics.Stiffness * brakingError, 1e-3f);
        float brakingSpeed = BrakingMargin * MathF.Sqrt(2f * brakingAcceleration * MathF.Abs(positionError));
        float pull = MathF.CopySign(MathF.Min(MathF.Abs(positionError) * Gain, brakingSpeed), positionError);
        float desired = Math.Clamp(referenceRate + pull, -maxSpeed, maxSpeed);

        float error = ((desired - state.AngularVelocity) / TurretDynamics.Tick + state.AngularVelocity * dynamics.Damping) / dynamics.Stiffness;
        if (dynamics.IsUnlimited)
        {
            return Angle.Wrap(state.Rotation + Math.Clamp(error, -MaxCommandError, MaxCommandError));
        }
        // With limits, the barrel lives in [min, max] (the game bounces it there), so the command is kept on the same side of
        // the arc, unwrapped. A wrapped command past a limit is clamped by the game to the nearest limit by angle, which can be
        // the opposite one: the barrel would swing the wrong way (seen in the in-game scenario, docs/06 §3).
        return state.Rotation + Math.Clamp(error, dynamics.MinRotation - state.Rotation, dynamics.MaxRotation - state.Rotation);
    }

    /// <summary>
    /// Predicts the barrel after the commands already sent but not yet applied (the game applies a command one tick
    /// late), so <see cref="Command"/> can be computed for the moment the new command takes effect.
    /// </summary>
    public static BarrelState Predict(in TurretDynamics dynamics, BarrelState state, ReadOnlySpan<float> pendingCommands)
    {
        foreach (float command in pendingCommands)
        {
            state = dynamics.Step(state, command);
        }
        return state;
    }
}
