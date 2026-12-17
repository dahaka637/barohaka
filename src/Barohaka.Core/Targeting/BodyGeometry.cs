using System.Numerics;
using Barohaka.Core.Mathematics;

namespace Barohaka.Core.Targeting;

/// <summary>
/// The body's geometry as rounds meet it: where along a direction they strike first, the points of its surface a line of
/// fire is tested at, and the kernel a weapon's scatter is spread with. Pure functions over the body's parts (sim units).
/// </summary>
public static class BodyGeometry
{
    /// <summary>How far inside a part's surface its sample points lie, sim units (a part showing past an edge still counts).</summary>
    internal const float Inside = 0.05f;

    /// <summary>Most cells across a body the choice is scored at.</summary>
    internal const int MaxCells = 256;

    /// <summary>
    /// Up to <paramref name="points"/>.Length points where rounds flying along <paramref name="direction"/> strike the body
    /// first, spread evenly across it, a little inside its surface (sim units): where a line of fire to the body is tested,
    /// so a part showing past a wall's edge counts even when its centre is hidden. Returns how many were written.
    /// </summary>
    public static int Surface(ReadOnlySpan<BodyPart> parts, Vector2 direction, Span<Vector2> points)
    {
        if (parts.IsEmpty || points.IsEmpty || !Vectors.IsFinite(direction) || direction.LengthSquared() < 1e-12f)
        {
            return 0;
        }
        direction = Vector2.Normalize(direction);
        var across = new Vector2(-direction.Y, direction.X);
        Vector2 origin = parts[0].Center;
        Extent(parts, origin, across, out float lo, out float hi);
        if (!(hi > lo) || !float.IsFinite(hi - lo))
        {
            return 0;
        }
        int probes = Math.Min(points.Length * 4, MaxCells);
        Span<Vector2> found = stackalloc Vector2[MaxCells];
        int count = 0;
        for (int i = 0; i < probes; i++)
        {
            Vector2 line = origin + across * (lo + (hi - lo) * (i + 0.5f) / probes);
            int hit = FirstHit(parts, line, direction, out float entry);
            if (hit >= 0)
            {
                found[count++] = line + direction * (entry + Inset(parts[hit]));
            }
        }
        int written = Math.Min(points.Length, count);
        for (int k = 0; k < written; k++)
        {
            points[k] = found[Pick(k, written, count)];
        }
        return written;
    }

    /// <summary>The body's extent across the path, from <paramref name="origin"/>.</summary>
    internal static void Extent(ReadOnlySpan<BodyPart> parts, Vector2 origin, Vector2 across, out float lo, out float hi)
    {
        lo = float.PositiveInfinity;
        hi = float.NegativeInfinity;
        foreach (BodyPart part in parts)
        {
            float centre = Vector2.Dot(part.Center - origin, across), half = Reach(part, across);
            lo = MathF.Min(lo, centre - half);
            hi = MathF.Max(hi, centre + half);
        }
    }

    /// <summary>The <paramref name="k"/>-th of <paramref name="n"/> picks spread evenly over <paramref name="m"/> items (ends included).</summary>
    internal static int Pick(int k, int n, int m) => n == 1 ? m / 2 : (int)((long)k * (m - 1) / (n - 1));

    /// <summary>How far inside a part's surface its line of fire is tested.</summary>
    internal static float Inset(in BodyPart part) => MathF.Min(Inside, part.Radius * 0.5f);

    /// <summary>How far a part reaches across the path from its centre.</summary>
    internal static float Reach(in BodyPart part, Vector2 across) => MathF.Abs(Vector2.Dot(part.Axis, across)) * part.HalfLength + part.Radius;

    /// <summary>The part whose centre lies nearest <paramref name="point"/> across the path.</summary>
    internal static int Nearest(ReadOnlySpan<BodyPart> parts, Vector2 origin, Vector2 across, float point)
    {
        int nearest = 0;
        float distance = float.PositiveInfinity;
        for (int i = 0; i < parts.Length; i++)
        {
            float d = MathF.Abs(Vector2.Dot(parts[i].Center - origin, across) - point);
            if (d < distance)
            {
                distance = d;
                nearest = i;
            }
        }
        return nearest;
    }

    /// <summary>
    /// The scatter as the share of rounds landing in each cell of width <paramref name="cell"/> (sums to 1): the two
    /// uniform spreads' sum (a trapezoid; a box when one is nil, a point when both are) smoothed by the normal error.
    /// Writes <paramref name="length"/> cells and returns the index of the one centred on the aim point.
    /// </summary>
    public static int Kernel(in Scatter scatter, float cell, Span<float> kernel, out int length)
    {
        float a = MathF.Max(MathF.Max(scatter.LauncherHalf, scatter.RoundHalf), 0f), b = MathF.Max(MathF.Min(scatter.LauncherHalf, scatter.RoundHalf), 0f);
        float sigma = MathF.Max(scatter.Sigma, 0f);
        int boxHalf = a + b < cell * 0.5f ? 0 : Math.Min((int)MathF.Ceiling((a + b) / cell), MaxCells);
        int bellHalf = Math.Min(sigma > 0f ? (int)MathF.Ceiling(3f * sigma / cell) : 0, MaxCells);
        int half = Math.Min(boxHalf + bellHalf, (kernel.Length - 1) / 2);
        length = 2 * half + 1;
        kernel[..length].Clear();

        Span<float> box = stackalloc float[2 * MaxCells + 1];
        Span<float> bell = stackalloc float[2 * MaxCells + 1];
        for (int i = -boxHalf; i <= boxHalf; i++)
        {
            // The trapezoid's density averaged over the cell (eight samples).
            float sum = 0f;
            for (int k = 0; k < 8; k++)
            {
                sum += Trapezoid(MathF.Abs((i + (k + 0.5f) / 8f - 0.5f) * cell), a, b);
            }
            box[i + boxHalf] = a + b < cell * 0.5f ? (i == 0 ? 1f : 0f) : sum / 8f; // narrower than a cell: a point
        }
        for (int j = -bellHalf; j <= bellHalf; j++)
        {
            bell[j + bellHalf] = bellHalf == 0 ? 1f : MathF.Exp(-0.5f * (j * cell / sigma) * (j * cell / sigma));
        }
        for (int i = 0; i <= 2 * boxHalf; i++)
        {
            for (int j = 0; j <= 2 * bellHalf; j++)
            {
                int at = i - boxHalf + j - bellHalf + half;
                if (at >= 0 && at < length)
                {
                    kernel[at] += box[i] * bell[j];
                }
            }
        }
        float total = 0f;
        for (int k = 0; k < length; k++)
        {
            total += kernel[k];
        }
        if (total > 0f)
        {
            for (int k = 0; k < length; k++)
            {
                kernel[k] /= total;
            }
        }
        else
        {
            kernel[..length].Clear();
            kernel[half] = 1f;
        }
        return half;

        // The density of the sum of uniforms over ±a and ±b (a ≥ b) at distance x from the centre.
        static float Trapezoid(float x, float a, float b)
        {
            if (b < 1e-6f)
            {
                return x <= a ? 1f / (2f * a) : 0f;
            }
            if (x <= a - b)
            {
                return 1f / (2f * a);
            }
            return x <= a + b ? (a + b - x) / (4f * a * b) : 0f;
        }
    }

    /// <summary>
    /// Index of the part a straight path through <paramref name="point"/> along <paramref name="direction"/> (unit) strikes
    /// first, coming from far behind; -1 when it misses every part.
    /// </summary>
    public static int FirstHit(ReadOnlySpan<BodyPart> parts, Vector2 point, Vector2 direction) => FirstHit(parts, point, direction, out _);

    /// <summary>As <see cref="FirstHit(ReadOnlySpan{BodyPart}, Vector2, Vector2)"/>, with where along the path (from <paramref name="point"/>) it enters.</summary>
    internal static int FirstHit(ReadOnlySpan<BodyPart> parts, Vector2 point, Vector2 direction, out float firstEntry)
    {
        int first = -1;
        firstEntry = float.PositiveInfinity;
        for (int i = 0; i < parts.Length; i++)
        {
            if (Entry(parts[i], point, direction, out float entry) && entry < firstEntry)
            {
                first = i;
                firstEntry = entry;
            }
        }
        return first;
    }

    /// <summary>
    /// Where along the path (signed distance from <paramref name="point"/>) the path enters the capsule. Exact for circles;
    /// for long capsules the entry is taken at the clipped segment's ends and its crossing, which orders overlapping parts
    /// correctly to within a radius.
    /// </summary>
    internal static bool Entry(in BodyPart part, Vector2 point, Vector2 direction, out float entry)
    {
        entry = float.PositiveInfinity;
        float r = part.Radius;
        if (!(r > 0f))
        {
            return false;
        }
        Vector2 a = part.Center - part.Axis * part.HalfLength - point;
        Vector2 b = part.Center + part.Axis * part.HalfLength - point;
        // Coordinates in the path's frame: t along the path, s across it.
        float ta = Vector2.Dot(a, direction), sa = Vectors.Cross(direction, a);
        float tb = Vector2.Dot(b, direction), sb = Vectors.Cross(direction, b);
        float ds = sb - sa;
        float u0 = 0f, u1 = 1f;
        if (MathF.Abs(ds) < 1e-9f)
        {
            if (MathF.Abs(sa) > r)
            {
                return false;
            }
        }
        else
        {
            // The part of the segment within the band |s| <= r.
            float lo = (-r - sa) / ds, hi = (r - sa) / ds;
            u0 = MathF.Max(0f, MathF.Min(lo, hi));
            u1 = MathF.Min(1f, MathF.Max(lo, hi));
            if (u0 > u1)
            {
                return false;
            }
            float crossing = -sa / ds;
            if (crossing >= u0 && crossing <= u1)
            {
                entry = ta + (tb - ta) * crossing - r;
            }
        }
        entry = MathF.Min(entry, EntryAt(u0));
        entry = MathF.Min(entry, EntryAt(u1));
        return true;

        float EntryAt(float u)
        {
            float s = sa + ds * u;
            return ta + (tb - ta) * u - MathF.Sqrt(MathF.Max(r * r - s * s, 0f));
        }
    }

    internal static int IndexOf(ReadOnlySpan<BodyPart> parts, int id)
    {
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Id == id)
            {
                return i;
            }
        }
        return -1;
    }
}
