using System.Numerics;

namespace Barohaka.Core.Ballistics;

/// <summary>Where a flight path meets a moving hull, and whether in the central band of the hull the shot sees.</summary>
/// <param name="Hit">The path meets the hull.</param>
/// <param name="Segment">Index of the path point that ends the segment where it meets it.</param>
/// <param name="Point">World point of the meeting, at that time.</param>
/// <param name="Time">Seconds since launch.</param>
/// <param name="Central">Within the central <see cref="HullHitTest.CentralShare"/> of the hull's extent across the shot.</param>
public readonly record struct HullHit(bool Hit, int Segment, Vector2 Point, float Time, bool Central);

/// <summary>
/// Tests a sampled flight path against a hull moving at constant velocity: each segment is taken into the hull's frame
/// (each end shifted back by the hull's travel at that end's time), so a crossing or approaching hull is met where it
/// will be, not where it is now. Pure and allocation-free.
/// </summary>
public static class HullHitTest
{
    /// <summary>Share of the hull's width across the shot that counts as its centre.</summary>
    public const float CentralShare = 0.35f;

    /// <param name="path">Path points, world.</param>
    /// <param name="times">Seconds since launch of each point.</param>
    /// <param name="hull">Hull polygon relative to <paramref name="position"/>.</param>
    /// <param name="position">Where the hull is now (time 0).</param>
    /// <param name="velocity">Its velocity.</param>
    public static HullHit Find(ReadOnlySpan<Vector2> path, ReadOnlySpan<float> times, ReadOnlySpan<Vector2> hull, Vector2 position, Vector2 velocity)
    {
        if (hull.Length < 3 || path.Length < 2 || times.Length < path.Length)
        {
            return default;
        }
        for (int i = 1; i < path.Length; i++)
        {
            Vector2 a = path[i - 1] - velocity * times[i - 1] - position;
            Vector2 b = path[i] - velocity * times[i] - position;
            float nearest = float.MaxValue;
            for (int v = 0; v < hull.Length; v++)
            {
                if (Intersect(a, b, hull[v], hull[(v + 1) % hull.Length], out float u) && u < nearest)
                {
                    nearest = u;
                }
            }
            if (nearest > 1f)
            {
                continue;
            }
            Vector2 local = a + (b - a) * nearest;
            float time = times[i - 1] + (times[i] - times[i - 1]) * nearest;
            return new HullHit(true, i, local + position + velocity * time, time, IsCentral(hull, local, b - a));
        }
        return default;
    }

    /// <summary>True when <paramref name="local"/> projects into the middle band of the hull across <paramref name="direction"/>.</summary>
    public static bool IsCentral(ReadOnlySpan<Vector2> hull, Vector2 local, Vector2 direction)
    {
        if (direction.LengthSquared() < 1e-12f)
        {
            return false;
        }
        Vector2 across = Vector2.Normalize(new Vector2(-direction.Y, direction.X));
        float min = float.MaxValue, max = float.MinValue;
        foreach (Vector2 vertex in hull)
        {
            float along = Vector2.Dot(vertex, across);
            min = MathF.Min(min, along);
            max = MathF.Max(max, along);
        }
        float middle = (min + max) / 2f;
        return MathF.Abs(Vector2.Dot(local, across) - middle) <= (max - min) * CentralShare / 2f;
    }

    /// <summary>Segment p→q against segment c→d: true with p + (q − p)·u on both.</summary>
    private static bool Intersect(Vector2 p, Vector2 q, Vector2 c, Vector2 d, out float u)
    {
        Vector2 r = q - p, e = d - c;
        float denominator = r.X * e.Y - r.Y * e.X;
        u = 0f;
        if (MathF.Abs(denominator) < 1e-9f)
        {
            return false;
        }
        Vector2 w = c - p;
        u = (w.X * e.Y - w.Y * e.X) / denominator;
        float t = (w.X * r.Y - w.Y * r.X) / denominator;
        return u is >= 0f and <= 1f && t is >= 0f and <= 1f;
    }
}
