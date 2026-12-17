using System.Numerics;

namespace Barohaka.Core.Geometry;

/// <summary>Pointing at something off screen: where the line from the screen's middle toward it meets the edge.</summary>
public static class ScreenEdge
{
    /// <summary>
    /// The point on the edge of a <paramref name="screen"/>-sized screen, <paramref name="inset"/> inside it, toward
    /// <paramref name="point"/>, and the unit <paramref name="direction"/> to it from the middle; false at the middle.
    /// </summary>
    public static bool Toward(Vector2 point, Vector2 screen, float inset, out Vector2 tip, out Vector2 direction)
    {
        Vector2 middle = screen / 2f;
        direction = point - middle;
        tip = middle;
        if (direction.LengthSquared() < 1f)
        {
            return false;
        }
        direction = Vector2.Normalize(direction);
        float reach = MathF.Min((middle.X - inset) / MathF.Max(MathF.Abs(direction.X), 1e-4f), (middle.Y - inset) / MathF.Max(MathF.Abs(direction.Y), 1e-4f));
        tip = middle + direction * reach;
        return true;
    }
}
