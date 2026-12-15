using Barotrauma;
using Microsoft.Xna.Framework;

namespace Barohaka.Rendering;

/// <summary>Pointing at something off screen: where the line from the screen's middle toward it meets the edge.</summary>
internal static class ScreenEdge
{
    public static Vector2 Middle => new(GameMain.GraphicsWidth / 2f, GameMain.GraphicsHeight / 2f);

    /// <summary>True when <paramref name="point"/> is on screen, or within <paramref name="margin"/> of it.</summary>
    public static bool OnScreen(Vector2 point, float margin = 0f) =>
        point.X >= -margin && point.Y >= -margin && point.X <= GameMain.GraphicsWidth + margin && point.Y <= GameMain.GraphicsHeight + margin;

    /// <summary>
    /// The point on the edge, <paramref name="inset"/> inside it, toward <paramref name="point"/>, and the
    /// <paramref name="direction"/> to it from the middle; false when the point is at the middle (no direction).
    /// </summary>
    public static bool Toward(Vector2 point, float inset, out Vector2 tip, out Vector2 direction)
    {
        Vector2 middle = Middle;
        direction = point - middle;
        tip = middle;
        if (direction.LengthSquared() < 1f)
        {
            return false;
        }
        direction.Normalize();
        float scale = MathF.Min((middle.X - inset) / MathF.Max(MathF.Abs(direction.X), 1e-4f), (middle.Y - inset) / MathF.Max(MathF.Abs(direction.Y), 1e-4f));
        tip = middle + direction * scale;
        return true;
    }
}
