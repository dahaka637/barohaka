using Barohaka.Core.Geometry;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Client.Presentation.Tactical;

/// <summary>Shape of a tactical viewport on screen.</summary>
internal enum ViewportShape : byte { Rectangle, Circle }

/// <summary>Maps world display units to screen pixels for one tactical display (Y flipped: world up is screen up).</summary>
internal readonly record struct Viewport(Vector2 WorldCenter, float Scale, Vector2 ScreenCenter, Vector2 HalfSize, ViewportShape Shape)
{
    public float Radius => HalfSize.X;

    public Vector2 ToScreen(Vector2 world) => ScreenCenter + new Vector2(world.X - WorldCenter.X, WorldCenter.Y - world.Y) * Scale;

    /// <summary>World-space bounds covering the viewport.</summary>
    public (Vector2 Min, Vector2 Max) WorldBounds()
    {
        Vector2 half = HalfSize / Scale;
        return (WorldCenter - half, WorldCenter + half);
    }

    public bool Contains(Vector2 screen) => Shape == ViewportShape.Circle
        ? Vector2.DistanceSquared(screen, ScreenCenter) <= Radius * Radius
        : MathF.Abs(screen.X - ScreenCenter.X) <= HalfSize.X && MathF.Abs(screen.Y - ScreenCenter.Y) <= HalfSize.Y;

    /// <summary>Clips a screen-space segment to the viewport. False when nothing remains.</summary>
    public bool ClipSegment(ref Vector2 a, ref Vector2 b)
    {
        NumVector2 na = new(a.X, a.Y), nb = new(b.X, b.Y);
        bool visible = Shape == ViewportShape.Circle
            ? Clip.ToCircle(ref na, ref nb, new NumVector2(ScreenCenter.X, ScreenCenter.Y), Radius)
            : Clip.ToRect(ref na, ref nb, new NumVector2(ScreenCenter.X - HalfSize.X, ScreenCenter.Y - HalfSize.Y), new NumVector2(ScreenCenter.X + HalfSize.X, ScreenCenter.Y + HalfSize.Y));
        a = new Vector2(na.X, na.Y);
        b = new Vector2(nb.X, nb.Y);
        return visible;
    }

    /// <summary>The point on the viewport's edge in the direction of <paramref name="screen"/>, pulled in by <paramref name="inset"/>.</summary>
    public Vector2 EdgeToward(Vector2 screen, float inset)
    {
        Vector2 direction = screen - ScreenCenter;
        if (direction.LengthSquared() < 1e-4f)
        {
            return ScreenCenter;
        }
        direction.Normalize();
        if (Shape == ViewportShape.Circle)
        {
            return ScreenCenter + direction * (Radius - inset);
        }
        float scale = MathF.Min((HalfSize.X - inset) / MathF.Max(MathF.Abs(direction.X), 1e-4f), (HalfSize.Y - inset) / MathF.Max(MathF.Abs(direction.Y), 1e-4f));
        return ScreenCenter + direction * scale;
    }
}
