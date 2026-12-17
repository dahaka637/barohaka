using System.Numerics;

namespace Barohaka.Core.Aim;

/// <summary>
/// How a held weapon turns toward where its user aims (<c>AnimController.DoHoldItem</c>, after the physics step): the
/// item's rotation moves to <c>SmoothStep(rotation, target, deltaTime·25)</c> of the way, both wrapped to [0, 2π), and
/// snaps to the target when the two are more than π apart (or the user turned around). At 60 fps that is 38 % of the
/// remaining angle a tick, so a barrel following a moving aim trails it by about 28 ms of its turning. The round a
/// trigger fires leaves along the rotation set the tick before. Inverted for one tick, the barrel stands on the wanted
/// angle when the next round leaves (docs/03-aim-model.md §8).
/// </summary>
public static class HeldAim
{
    /// <summary>
    /// How far the commanded rotation may lead the wanted one, radians: what a target crossing at 5 rad/s needs, and no
    /// wild swing on a jump of the solution.
    /// </summary>
    public const float MaxLead = 0.15f;

    /// <summary>
    /// How far the cursor may be on the other side of the character's collider before the game turns the character to face
    /// it, display units (<c>Character.Control</c>: 40, from the collider's position).
    /// </summary>
    public const float FacingBand = 40f;

    /// <summary>
    /// How far past straight up or down (radians, 15°) the wanted direction may lean to the other side before the character
    /// is let turn to it: aiming at someone overhead, the character keeps the way it faces instead of turning every time
    /// the direction crosses the vertical (its weapon changes hands, and the solution with it).
    /// </summary>
    public const float FacingSlack = 0.2618f;

    /// <summary>
    /// How far a target is kept from the wrap at 0 and 2π, radians: the cursor round trip (the aim source's move within
    /// the tick, the 16-bit angle sent in multiplayer, which rounds any angle just under 0 to 0) must not carry it across,
    /// where the game would jump to it.
    /// </summary>
    public const float WrapMargin = 2e-3f;

    private const float TwoPi = 2f * MathF.PI;

    /// <summary>The share of the remaining angle the item turns in one tick of <paramref name="deltaTime"/> seconds (<c>MathHelper.SmoothStep</c>).</summary>
    public static float Gain(float deltaTime)
    {
        float x = Math.Clamp(deltaTime * 25f, 0f, 1f);
        return x * x * (3f - 2f * x);
    }

    /// <summary>The item's rotation after one tick turning from <paramref name="rotation"/> toward <paramref name="target"/>, as the game does it.</summary>
    public static float Next(float rotation, float target, float gain)
    {
        float from = WrapTwoPi(rotation), to = WrapTwoPi(target);
        return MathF.Abs(to - from) > MathF.PI ? to : from + (to - from) * gain;
    }

    /// <summary>
    /// The target rotation that brings the item from <paramref name="rotation"/> to <paramref name="wanted"/> in one tick:
    /// <paramref name="wanted"/> itself when the game would snap there anyway; otherwise the step scaled up by the gain's
    /// inverse, kept within <see cref="MaxLead"/> of the wanted rotation and short of a snap (the game compares the wrapped
    /// angles: a target past 0 or 2π, or more than π away, would be jumped to, overshooting).
    /// </summary>
    public static float Target(float rotation, float wanted, float gain)
    {
        float from = WrapTwoPi(rotation), to = WrapTwoPi(wanted);
        float step = to - from;
        if (!(gain > 0f && gain < 1f) || !float.IsFinite(step) || MathF.Abs(step) > MathF.PI)
        {
            return wanted;
        }
        float lead = Math.Clamp(step / gain - step, -MaxLead, MaxLead);
        float target = from + step + lead;
        // Short of a snap: within π of the rotation, and on the same side of the wrap, with a margin.
        float limit = MathF.PI - WrapMargin;
        target = Math.Clamp(target, from - limit, from + limit);
        if (target < WrapMargin || target > TwoPi - WrapMargin)
        {
            // Kept the margin short of the wrap (or on the wanted angle, when that lies within it): still no worse than the
            // game's own easing, and never past the wanted angle.
            target = Math.Clamp(target, MathF.Min(WrapMargin, to), MathF.Max(TwoPi - WrapMargin, to));
        }
        return target + (wanted - to);
    }

    /// <summary>
    /// Whether the character should keep facing <paramref name="facing"/> (1 right, -1 left) for the wanted aim direction
    /// <paramref name="angle"/> (world, radians): unless it leans more than <see cref="FacingSlack"/> past the vertical to
    /// the other side.
    /// </summary>
    public static bool KeepsFacing(float angle, int facing) => facing * MathF.Cos(angle) > -MathF.Sin(FacingSlack);

    /// <summary>
    /// How far along the direction <paramref name="angle"/> from the aim source to put the cursor, display units, so the
    /// game turns the character as wanted: <paramref name="far"/>, unless the character is to keep facing
    /// <paramref name="facing"/> while the direction points to the other side; then near enough that the cursor stays
    /// within half the game's band (<see cref="FacingBand"/>) of the collider, <paramref name="sourceOffsetX"/> being
    /// the aim source's horizontal offset from it. The direction itself is the same at any distance.
    /// </summary>
    public static float CursorReach(float angle, int facing, bool keepFacing, float sourceOffsetX, float far)
    {
        float across = facing * MathF.Cos(angle);              // toward the facing side
        if (!keepFacing || across >= 0f)
        {
            return far;
        }
        float room = facing * sourceOffsetX + FacingBand * 0.5f; // how far to the other side the cursor may go
        // No room (the aim source itself past half the band): no cursor on that line keeps the facing reliably.
        return room < 1f ? far : MathF.Min(far, room / -across);
    }

    /// <summary>
    /// Where to mark a held weapon's lead: on the cursor's line, from <paramref name="origin"/> (the aim source, where the
    /// game measures the cursor's direction from) along <paramref name="direction"/>, at the point nearest the round's
    /// <paramref name="impact"/>. The distance is the impact's from the origin: the muzzle is a weapon's length ahead of
    /// the aim source, and measured from the muzzle the mark fell that much short of the target.
    /// </summary>
    public static System.Numerics.Vector2 Mark(System.Numerics.Vector2 origin, float direction, System.Numerics.Vector2 impact)
    {
        var along = new System.Numerics.Vector2(MathF.Cos(direction), MathF.Sin(direction));
        return origin + along * MathF.Max(System.Numerics.Vector2.Dot(impact - origin, along), 0f);
    }

    /// <summary>The angle wrapped to [0, 2π) (<c>MathUtils.WrapAngleTwoPi</c>).</summary>
    public static float WrapTwoPi(float radians)
    {
        if (!float.IsFinite(radians))
        {
            return 0f;
        }
        float wrapped = radians % TwoPi;
        return wrapped < 0f ? wrapped + TwoPi : wrapped;
    }

    /// <summary>
    /// The angle a client sends so the server's rebuilt cursor lies on <paramref name="wanted"/> from where the aim source
    /// will be: the server rebuilds the cursor <paramref name="serverDistance"/> along the angle from where the source was
    /// before its physics step, and turns the weapon from where it is after, <paramref name="step"/> later (display units).
    /// Solves |step + t·d| = distance along the wanted direction d; the wanted angle itself when there is no such point.
    /// </summary>
    public static float AngleToSend(float wanted, Vector2 step, float serverDistance)
    {
        var direction = new Vector2(MathF.Cos(wanted), MathF.Sin(wanted));
        float along = Vector2.Dot(step, direction);
        float reach = along * along - step.LengthSquared() + serverDistance * serverDistance;
        if (reach <= 0f)
        {
            return wanted;
        }
        Vector2 sent = step + direction * (MathF.Sqrt(reach) - along);
        return MathF.Atan2(sent.Y, sent.X);
    }

    /// <summary>
    /// The game draws a held weapon between the last two physics steps (<c>PhysicsBody.UpdateDrawPosition</c>), up to a
    /// tick behind the pose the aim read; <paramref name="point"/> of a line built from that pose (body at
    /// <paramref name="from"/>, rotation <paramref name="fromAngle"/>) carried rigidly to where the body is drawn, so the
    /// line stays on the barrel at any frame rate. Left as it is across a turn of a radian or more (the facing flipped) or a
    /// jump of a metre (a teleport, the server's correction), where the drawn pose is no small step of the body's.
    /// </summary>
    public static Vector2 Carry(Vector2 point, Vector2 from, float fromAngle, Vector2 to, float toAngle)
    {
        float turn = Mathematics.Angle.Delta(fromAngle, toAngle);
        if (MathF.Abs(turn) >= 1f || Vector2.DistanceSquared(from, to) >= 100f * 100f)
        {
            return point;
        }
        return to + Mathematics.Angle.Rotate(point - from, turn);
    }
}
