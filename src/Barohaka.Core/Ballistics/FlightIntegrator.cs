using System.Numerics;

namespace Barohaka.Core.Ballistics;

/// <summary>Position and velocity of a round, world sim units, Y up.</summary>
public struct FlightState
{
    /// <summary>World position, sim units.</summary>
    public Vector2 Position;

    /// <summary>World velocity, sim/s.</summary>
    public Vector2 Velocity;

    /// <summary>Where a rope pulls back toward: the launch point, or the turret's pivot when the caller knows it.</summary>
    public Vector2 Origin;

    /// <summary>Velocity of <see cref="Origin"/>: the turret rides its submarine, and the rope's source with it.</summary>
    public Vector2 OriginVelocity;

    /// <summary>True once the rope has run out and snapped (it never pulls again).</summary>
    public bool RopeSnapped;

    /// <summary>Creates a state at launch.</summary>
    public FlightState(Vector2 position, Vector2 velocity)
    {
        Position = position;
        Velocity = velocity;
        Origin = position;
        OriginVelocity = Vector2.Zero;
        RopeSnapped = false;
    }

    /// <summary>True while the round still deals damage (<c>IsBullet</c> stays set).</summary>
    public readonly bool IsLive => Velocity.LengthSquared() >= GamePhysics.DeactivationSpeedSquared;
}

/// <summary>
/// Steps a round exactly as the game does, one fixed tick at a time: per-axis clamp (<c>Item.UpdateTransform</c>), water
/// forces (<c>Item.ApplyWaterForces</c>), then Farseer's semi-implicit Euler (<c>Island.Solve</c>). Allocation-free.
/// </summary>
public static class FlightIntegrator
{
    /// <summary>Velocity a round leaves the barrel with, following <c>Projectile.DoLaunch</c> and <c>Turret.Launch</c>.</summary>
    /// <param name="model">The round.</param>
    /// <param name="direction">Unit launch direction.</param>
    /// <param name="carrierVelocity">Velocity of the launching submarine, sim/s (ignored unless the model inherits it).</param>
    public static Vector2 LaunchVelocity(in ShotModel model, Vector2 direction, Vector2 carrierVelocity)
    {
        Vector2 own = direction * model.EffectiveLaunchSpeed;
        if (!model.InheritsCarrierVelocity)
        {
            return own;
        }
        Vector2 inherited = carrierVelocity + own;
        return inherited.LengthSquared() < GamePhysics.CarrierInheritSpeedSquared ? inherited : own;
    }

    /// <summary>Advances <paramref name="state"/> by one game tick.</summary>
    /// <param name="state">The round; updated in place.</param>
    /// <param name="model">The round's physics.</param>
    /// <param name="submergedFraction">0 in dry air, 1 fully underwater (outside hulls the game uses 1).</param>
    public static void Step(ref FlightState state, in ShotModel model, float submergedFraction)
    {
        const float dt = GamePhysics.TickSeconds;
        Vector2 v = state.Velocity;

        if (MathF.Abs(v.X) > GamePhysics.AxisSpeedLimit || MathF.Abs(v.Y) > GamePhysics.AxisSpeedLimit)
        {
            v = new Vector2(Math.Clamp(v.X, -GamePhysics.AxisSpeedLimit, GamePhysics.AxisSpeedLimit),
                Math.Clamp(v.Y, -GamePhysics.AxisSpeedLimit, GamePhysics.AxisSpeedLimit));
        }

        // Accelerations (force / mass); the game's mass cancels out of every term.
        Vector2 acceleration = new(0f, GamePhysics.Gravity * model.GravityScale);
        if (submergedFraction > 0f)
        {
            float speedSquared = v.LengthSquared();
            bool moving = speedSquared > 0.001f;
            if (moving)
            {
                float speed = MathF.Sqrt(speedSquared);
                float drag = speedSquared * model.WaterDrag * 10f / model.Density;
                if (speedSquared >= GamePhysics.DeactivationSpeedSquared)
                {
                    drag *= GamePhysics.BulletDragFactor;
                }
                acceleration -= v / speed * drag;
            }
            if (moving || model.Density <= GamePhysics.DefaultDensity)
            {
                float lift = -GamePhysics.Gravity * model.GravityScale * MathF.Min(submergedFraction, 1f) * 10f / model.Density;
                acceleration += ClampForceDelta(v, new Vector2(0f, lift));
            }
        }

        if (model.HasRope && !state.RopeSnapped)
        {
            // Rope.Update: snap past MaxLength, otherwise pull toward the source (taken as the launch point).
            Vector2 outward = state.Position - state.Origin;
            float lengthSquared = outward.LengthSquared();
            if (lengthSquared > model.RopeLength * model.RopeLength)
            {
                state.RopeSnapped = true;
            }
            else
            {
                // At the muzzle the round is still beside the source, along the barrel: pull against the velocity.
                Vector2 away = lengthSquared > 1e-6f ? outward / MathF.Sqrt(lengthSquared)
                    : v.LengthSquared() > 1e-9f ? Vector2.Normalize(v) : Vector2.Zero;
                acceleration -= away * model.RopePull;
            }
        }

        v += acceleration * dt;
        v *= model.DampingFactor;
        Vector2 translation = v * dt;
        if (translation.LengthSquared() > GamePhysics.MaxTranslationPerTick * GamePhysics.MaxTranslationPerTick)
        {
            v *= GamePhysics.MaxTranslationPerTick / translation.Length();
        }
        state.Velocity = v;
        state.Position += v * dt;
        state.Origin += state.OriginVelocity * dt;
    }

    /// <summary>
    /// How submerged the water's forces take a round to be on its next step, where <paramref name="medium"/> tells the
    /// water or air at a point: <c>Item.Update</c> applies them by the flag it set the tick before, from where the round
    /// was then, and inside a room only while it is below the surface where it is now (<c>Item.ApplyWaterForces</c>).
    /// So both its last two positions count, the second the round's <paramref name="position"/> now;
    /// <paramref name="previous"/> carries the first between calls (at launch the medium at the muzzle).
    /// </summary>
    public static float SubmergedOnStep(Func<Vector2, float> medium, Vector2 position, ref float previous)
    {
        float here = medium(position);
        float seen = MathF.Min(previous, here);
        previous = here;
        return seen;
    }

    // PhysicsBody.ApplyForce(force, maxVelocity = 64): limits the velocity change a force may cause near the cap.
    private static Vector2 ClampForceDelta(Vector2 velocity, Vector2 acceleration)
    {
        Vector2 delta = acceleration * GamePhysics.TickSeconds;
        Vector2 next = velocity + delta;
        if (next.LengthSquared() <= GamePhysics.ForceSpeedLimit * GamePhysics.ForceSpeedLimit)
        {
            return acceleration;
        }
        float speed = velocity.Length();
        if (Vector2.Dot(velocity, acceleration) > 0f)
        {
            return Mathematics.Vectors.ClampLength(delta, MathF.Max(GamePhysics.ForceSpeedLimit - speed, 0f)) / GamePhysics.TickSeconds;
        }
        if (Vector2.Dot(next, acceleration) > 0f)
        {
            return Mathematics.Vectors.ClampLength(delta, GamePhysics.ForceSpeedLimit + speed) / GamePhysics.TickSeconds;
        }
        return acceleration;
    }
}
