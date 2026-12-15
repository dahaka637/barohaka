using System.Numerics;

namespace Barohaka.Core.Geometry;

/// <summary>Clips line segments to the shapes the overlays draw into. Allocation-free.</summary>
public static class Clip
{
    /// <summary>Clips [a, b] to the axis-aligned rectangle [min, max] (Liang–Barsky). False when nothing remains.</summary>
    public static bool ToRect(ref Vector2 a, ref Vector2 b, Vector2 min, Vector2 max)
    {
        float t0 = 0f, t1 = 1f;
        Vector2 d = b - a;
        if (!Edge(-d.X, a.X - min.X, ref t0, ref t1) || !Edge(d.X, max.X - a.X, ref t0, ref t1)
            || !Edge(-d.Y, a.Y - min.Y, ref t0, ref t1) || !Edge(d.Y, max.Y - a.Y, ref t0, ref t1))
        {
            return false;
        }
        Vector2 start = a;
        b = start + d * t1;
        a = start + d * t0;
        return true;
    }

    private static bool Edge(float p, float q, ref float t0, ref float t1)
    {
        if (p == 0f)
        {
            return q >= 0f;
        }
        float r = q / p;
        if (p < 0f)
        {
            if (r > t1)
            {
                return false;
            }
            if (r > t0)
            {
                t0 = r;
            }
        }
        else
        {
            if (r < t0)
            {
                return false;
            }
            if (r < t1)
            {
                t1 = r;
            }
        }
        return true;
    }

    /// <summary>Clips [a, b] to the disc of <paramref name="radius"/> around <paramref name="center"/>. False when nothing remains.</summary>
    public static bool ToCircle(ref Vector2 a, ref Vector2 b, Vector2 center, float radius)
    {
        Vector2 d = b - a;
        Vector2 f = a - center;
        float qa = Vector2.Dot(d, d);
        float qb = 2f * Vector2.Dot(f, d);
        float qc = Vector2.Dot(f, f) - radius * radius;
        if (qa <= 1e-12f)
        {
            return qc <= 0f;
        }
        float discriminant = qb * qb - 4f * qa * qc;
        if (discriminant < 0f)
        {
            return false;
        }
        float root = MathF.Sqrt(discriminant);
        float t0 = MathF.Max((-qb - root) / (2f * qa), 0f);
        float t1 = MathF.Min((-qb + root) / (2f * qa), 1f);
        if (t0 > t1)
        {
            return false;
        }
        Vector2 start = a;
        b = start + d * t1;
        a = start + d * t0;
        return true;
    }
}
