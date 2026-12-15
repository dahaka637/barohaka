using System.Numerics;

namespace Barohaka.Core.Mathematics;

/// <summary>Small vector helpers the BCL does not provide.</summary>
public static class Vectors
{
    /// <summary>True when both components are finite numbers.</summary>
    public static bool IsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);

    /// <summary>Clamps the length of <paramref name="v"/> to <paramref name="max"/>, keeping its direction.</summary>
    public static Vector2 ClampLength(Vector2 v, float max)
    {
        float lengthSquared = v.LengthSquared();
        return lengthSquared > max * max ? v * (max / MathF.Sqrt(lengthSquared)) : v;
    }

    /// <summary>2D cross product (z component of the 3D cross product).</summary>
    public static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    /// <summary>Distance from <paramref name="point"/> to the segment [a, b].</summary>
    public static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lengthSquared = ab.LengthSquared();
        float t = lengthSquared <= 0f ? 0f : Math.Clamp(Vector2.Dot(point - a, ab) / lengthSquared, 0f, 1f);
        return Vector2.Distance(point, a + ab * t);
    }

    /// <summary>
    /// Closest approach of two points moving linearly over the same interval: a goes a0→a1 while b goes b0→b1.
    /// Returns the smallest distance and the fraction of the interval (0..1) where it happens.
    /// </summary>
    public static float ClosestApproach(Vector2 a0, Vector2 a1, Vector2 b0, Vector2 b1, out float fraction)
    {
        Vector2 start = b0 - a0;
        Vector2 drift = (b1 - b0) - (a1 - a0);
        float driftSquared = drift.LengthSquared();
        fraction = driftSquared <= 1e-12f ? 0f : Math.Clamp(-Vector2.Dot(start, drift) / driftSquared, 0f, 1f);
        return (start + drift * fraction).Length();
    }
}
