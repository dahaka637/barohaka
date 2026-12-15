using System.Numerics;

namespace Barohaka.Core.Geometry;

/// <summary>
/// Fills a convex polygon with horizontal strips, for renderers that can only draw rectangles (the game's sprite batch).
/// Each strip spans the polygon's width at the strip's middle line; allocation-free.
/// </summary>
public static class ConvexFill
{
    /// <summary>Visits the strips of <paramref name="polygon"/> (convex, any winding) between <paramref name="top"/> and <paramref name="bottom"/>.</summary>
    /// <param name="polygon">Vertices, screen space (Y down).</param>
    /// <param name="step">Strip height.</param>
    /// <param name="top">Clip: no strip above this.</param>
    /// <param name="bottom">Clip: no strip below this.</param>
    /// <param name="state">Passed to <paramref name="visit"/> by reference (no closure).</param>
    /// <param name="visit">Called with each strip's top, bottom, left and right.</param>
    public static void Strips<TState>(ReadOnlySpan<Vector2> polygon, float step, float top, float bottom, ref TState state, StripVisitor<TState> visit)
    {
        if (polygon.Length < 3 || step <= 0f)
        {
            return;
        }
        float minY = float.MaxValue, maxY = float.MinValue;
        foreach (Vector2 vertex in polygon)
        {
            minY = MathF.Min(minY, vertex.Y);
            maxY = MathF.Max(maxY, vertex.Y);
        }
        float from = MathF.Max(minY, top), to = MathF.Min(maxY, bottom);
        for (float y = from; y < to; y += step)
        {
            float stripBottom = MathF.Min(y + step, to);
            float middle = (y + stripBottom) / 2f;
            float left = float.MaxValue, right = float.MinValue;
            for (int i = 0; i < polygon.Length; i++)
            {
                Vector2 a = polygon[i], b = polygon[(i + 1) % polygon.Length];
                if (a.Y <= middle && b.Y > middle || b.Y <= middle && a.Y > middle)
                {
                    float x = a.X + (middle - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                    left = MathF.Min(left, x);
                    right = MathF.Max(right, x);
                }
            }
            if (right > left)
            {
                visit(ref state, y, stripBottom, left, right);
            }
        }
    }
}

/// <summary>One strip of <see cref="ConvexFill.Strips{TState}"/>.</summary>
public delegate void StripVisitor<TState>(ref TState state, float top, float bottom, float left, float right);
