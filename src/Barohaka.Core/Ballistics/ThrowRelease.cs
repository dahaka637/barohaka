using System.Numerics;

namespace Barohaka.Core.Ballistics;

/// <summary>How a thrown item leaves the hand: its direction, speed and starting point (<c>Throwable.Update</c>, <c>Holdable.Drop</c>).</summary>
public static class ThrowRelease
{
    /// <summary>
    /// How far along the aim the server puts a remote player's cursor, display units: a multiplayer client sends only
    /// the aim's angle (<c>Character</c>'s network input), measured from its aim source.
    /// </summary>
    public const float ServerCursorDistance = 500f;

    /// <summary>The velocity a throw leaves the hand with: along its direction, weaker when aimed down, at most the item speed limit.</summary>
    /// <param name="direction">Unit throw direction (<see cref="Direction"/>).</param>
    /// <param name="throwForce">The item's <c>ThrowForce</c>.</param>
    public static Vector2 LaunchVelocity(Vector2 direction, float throwForce)
    {
        float down = Vector2.Dot(-Vector2.UnitY, direction);
        float force = down > 0f ? throwForce * (1f - down * GamePhysics.ThrowDownwardLoss) : throwForce;
        return Mathematics.Vectors.ClampLength(direction * (force * GamePhysics.ThrowImpulseFactor), GamePhysics.MaxThrowSpeed);
    }

    /// <summary>
    /// The unit direction of a throw: from the body's centre toward the cursor, as the game that runs the throw knows the
    /// cursor. A server runs a remote player's throw with the cursor it rebuilt from the aim's angle alone, at
    /// <see cref="ServerCursorDistance"/> from <paramref name="aimSource"/>, so the throw goes there instead: higher than
    /// the cursor when it is farther, lower when nearer (the aim source is above the body's centre). Zero if undefined.
    /// </summary>
    /// <param name="body">The thrower's body centre (its collider), display units.</param>
    /// <param name="aimSource">Where the thrower's aim is measured from (<c>AimRefPosition</c>), display units.</param>
    /// <param name="cursor">The cursor, display units, in the same space.</param>
    /// <param name="remote">True when a server runs the throw (the player is a multiplayer client).</param>
    public static Vector2 Direction(Vector2 body, Vector2 aimSource, Vector2 cursor, bool remote)
    {
        Vector2 target = cursor;
        if (remote)
        {
            Vector2 aim = cursor - aimSource;
            if (aim.LengthSquared() < 1e-6f)
            {
                return Vector2.Zero;
            }
            target = aimSource + Vector2.Normalize(aim) * ServerCursorDistance;
        }
        Vector2 toward = target - body;
        return toward.LengthSquared() < 1e-6f ? Vector2.Zero : Vector2.Normalize(toward);
    }

    /// <summary>Where the item is set as it leaves the hand: past the hand along the arm, half the hand's offset from the upper arm across and 1/2.5 of it up (<c>Holdable.Drop</c>).</summary>
    public static Vector2 DropPoint(Vector2 hand, Vector2 upperArm) =>
        hand + new Vector2((hand.X - upperArm.X) / 2f, (hand.Y - upperArm.Y) / 2.5f);

    /// <summary>A vector in the torso's frame, as if facing right (a body facing left is its mirror image).</summary>
    public static Vector2 ToTorsoFrame(Vector2 vector, float torso, float dir)
    {
        Vector2 local = Mathematics.Angle.Rotate(vector, -torso);
        return new Vector2(local.X * dir, local.Y);
    }

    /// <summary>Back from the torso's frame (<see cref="ToTorsoFrame"/>).</summary>
    public static Vector2 FromTorsoFrame(Vector2 framed, float torso, float dir) => Mathematics.Angle.Rotate(new Vector2(framed.X * dir, framed.Y), torso);
}
