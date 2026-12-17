using System.Numerics;

namespace Barohaka.Core.Mathematics;

/// <summary>Angle helpers in radians. Conventions match XNA's <c>MathHelper.WrapAngle</c>.</summary>
public static class Angle
{
    /// <summary>A full turn, 2π.</summary>
    public const float Tau = MathF.PI * 2f;

    /// <summary>Wraps an angle into [-π, π], as <c>MathHelper.WrapAngle</c> does.</summary>
    public static float Wrap(float radians)
    {
        if (radians > -MathF.PI && radians <= MathF.PI)
        {
            return radians;
        }
        radians %= Tau;
        if (radians <= -MathF.PI)
        {
            return radians + Tau;
        }
        if (radians > MathF.PI)
        {
            return radians - Tau;
        }
        return radians;
    }

    /// <summary>Signed shortest rotation from <paramref name="from"/> to <paramref name="to"/>, in [-π, π].</summary>
    public static float Delta(float from, float to) => Wrap(to - from);

    /// <summary>
    /// The turn from <paramref name="from"/> to the shorter arc between <paramref name="a"/> and <paramref name="b"/>: 0 on
    /// it, else the signed <see cref="Delta"/> to its nearer end.
    /// </summary>
    public static float ToSpan(float from, float a, float b)
    {
        float toA = Delta(from, a), toB = Delta(from, b);
        if (MathF.Sign(toA) != MathF.Sign(toB) && MathF.Abs(toA) + MathF.Abs(toB) <= MathF.PI)
        {
            return 0f; // between them, on the shorter arc
        }
        return MathF.Abs(toA) <= MathF.Abs(toB) ? toA : toB;
    }

    /// <summary>Angle of a direction vector (Y up), in [-π, π].</summary>
    public static float Of(Vector2 direction) => MathF.Atan2(direction.Y, direction.X);

    /// <summary>Unit vector for an angle (Y up).</summary>
    public static Vector2 Direction(float radians) => new(MathF.Cos(radians), MathF.Sin(radians));

    /// <summary>Rotates a vector counter-clockwise by <paramref name="radians"/>.</summary>
    public static Vector2 Rotate(Vector2 v, float radians)
    {
        float c = MathF.Cos(radians), s = MathF.Sin(radians);
        return new Vector2(v.X * c - v.Y * s, v.X * s + v.Y * c);
    }
}
