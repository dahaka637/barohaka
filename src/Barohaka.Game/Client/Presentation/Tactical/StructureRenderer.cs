using Barohaka.Client.World;
using Barohaka.Client.World.Hazards;
using Barohaka.Client.World.Tactical;
using Barohaka.Core.Combat;
using Barohaka.Core.Relations;
using Barohaka.Core.World;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Presentation.Tactical;

/// <summary>
/// A structure's floor plan on a map, drawn like a blueprint where the submarine is in this frame: a dark room fill with
/// the water in it, walls at their real thickness and turn in the structure's colour, platforms and stairs as fine lines,
/// and every door and hatch by its state (the closed part light, the frame faint, a broken one orange). Too small on
/// screen, it is left to the outline.
/// </summary>
internal sealed class StructureRenderer(Pen pen)
{
    /// <summary>Below this many pixels across, a structure is only its outline.</summary>
    private const float LeastPlanPixels = 40f;

    /// <summary>Below this many pixels a metre, walls would be under a pixel thick: outline only.</summary>
    private const float LeastPixelsPerMetre = 2f;

    /// <summary>
    /// Draws the plan of <paramref name="plan"/> in <paramref name="tone"/>. False when it is too small to read or out of
    /// view, so the caller draws the outline instead.
    /// </summary>
    public bool TryDraw(SpriteBatch sb, SubmarinePlan plan, in Viewport view, Color tone, bool own, float width, float s)
    {
        Submarine sub = plan.Sub;
        if (sub.Removed || view.Scale * 100f < LeastPixelsPerMetre || plan.Walls.Count == 0)
        {
            return false;
        }
        Vector2 origin = sub.DrawPosition;
        Vector2 a = view.ToScreen(origin + plan.Min), b = view.ToScreen(origin + plan.Max);
        Vector2 low = Vector2.Min(a, b), high = Vector2.Max(a, b);
        if (MathF.Max(high.X - low.X, high.Y - low.Y) < LeastPlanPixels)
        {
            return false;
        }
        Vector2 viewLow = view.ScreenCenter - view.HalfSize, viewHigh = view.ScreenCenter + view.HalfSize;
        if (high.X < viewLow.X || low.X > viewHigh.X || high.Y < viewLow.Y || low.Y > viewHigh.Y)
        {
            return true; // out of view: nothing to draw, and no outline either
        }
        DrawRooms(sb, plan, view, origin, tone, own, width);
        DrawWalls(sb, plan, view, origin, tone, s);
        DrawDoors(sb, plan, view, s);
        return true;
    }

    private void DrawRooms(SpriteBatch sb, SubmarinePlan plan, in Viewport view, Vector2 origin, Color tone, bool own, float width)
    {
        Hull? current = Character.Controlled?.CurrentHull;
        for (int i = 0; i < plan.Rooms.Count; i++)
        {
            Hull hull = plan.Rooms[i];
            if (hull.Removed)
            {
                continue;
            }
            Rectangle rect = hull.Rect;
            Vector2 a = view.ToScreen(origin + new Vector2(rect.X, rect.Y - rect.Height)), b = view.ToScreen(origin + new Vector2(rect.Right, rect.Y));
            Vector2 min = Vector2.Min(a, b), max = Vector2.Max(a, b);
            if (!Clamp(view, ref min, ref max))
            {
                continue;
            }
            // The inside reads dark against the sea and the rock, with a breath of the structure's colour.
            pen.Fill(sb, min, max, Theme.Shadow * 0.5f);
            pen.Fill(sb, min, max, tone * 0.07f);
            float water = Math.Clamp(hull.WaterPercentage / 100f, 0f, 1f);
            if (water > 0.02f)
            {
                float top = MathF.Max(min.Y, Vector2.Max(a, b).Y - (MathF.Abs(b.Y - a.Y)) * water);
                pen.Fill(sb, new Vector2(min.X, top), max, Theme.Water * 0.45f);
                pen.Line(sb, new Vector2(min.X, top), new Vector2(max.X, top), Theme.Water * 0.95f, width * 0.8f, shadow: false);
            }
            if (hull.FireSources.Count > 0)
            {
                pen.Fill(sb, min, max, Theme.Vent * 0.22f);
            }
            if (own && hull == current)
            {
                pen.Fill(sb, min, max, Theme.Self * 0.08f);
            }
        }
    }

    private void DrawWalls(SpriteBatch sb, SubmarinePlan plan, in Viewport view, Vector2 origin, Color tone, float s)
    {
        Color wall = tone * 0.85f, platform = Theme.Ink * 0.3f, stairs = Theme.Ink * 0.26f;
        float least = MathF.Max(1f, 0.8f * s);
        for (int i = 0; i < plan.Walls.Count; i++)
        {
            WallPart part = plan.Walls[i];
            if (part.Wall.Removed)
            {
                continue;
            }
            // Along its long side, as a thick segment the viewport can clip.
            bool wide = part.Size.X >= part.Size.Y;
            float length = (wide ? part.Size.X : part.Size.Y) * view.Scale;
            float thickness = (wide ? part.Size.Y : part.Size.X) * view.Scale;
            Vector2 axis = wide ? new Vector2(MathF.Cos(part.Rotation), MathF.Sin(part.Rotation)) : new Vector2(-MathF.Sin(part.Rotation), MathF.Cos(part.Rotation));
            Vector2 center = view.ToScreen(origin + part.Offset);
            Vector2 from = center - axis * (length / 2f), to = center + axis * (length / 2f);
            if (!view.ClipSegment(ref from, ref to))
            {
                continue;
            }
            Color color = part.Kind switch { WallKind.Platform => platform, WallKind.Stairs => stairs, _ => wall };
            float drawn = part.Kind == WallKind.Wall ? MathF.Max(thickness, least) : least;
            pen.Line(sb, from, to, color, drawn, shadow: false);
        }
    }

    private void DrawDoors(SpriteBatch sb, SubmarinePlan plan, in Viewport view, float s)
    {
        float least = MathF.Max(1.5f, 1.6f * s);
        for (int i = 0; i < plan.Doors.Count; i++)
        {
            Door door = plan.Doors[i];
            Item item = door.Item;
            if (item.Removed || door.Body is not { } body || !StructurePlans.IsPassable(door))
            {
                continue;
            }
            Vector2 size = FarseerPhysics.ConvertUnits.ToDisplayUnits(new Vector2(body.Width, body.Height));
            Vector2 center = item.DrawPosition;
            if (door.IsBroken)
            {
                Segment(sb, view, center, size, door.IsHorizontal, 1f, item, Theme.Vent * 0.85f, least);
                continue;
            }
            // The frame, faint, then the panel's closed part as Door.Draw shows it (a door hangs from its top, a hatch from
            // its left, the other end when flipped), light: closed reads as a bar, open as a gap.
            Segment(sb, view, center, size, door.IsHorizontal, 1f, item, Theme.Ink * 0.18f, least);
            float closed = 1f - door.OpenState;
            if (closed > 0.02f)
            {
                Segment(sb, view, center, size, door.IsHorizontal, closed, item, Theme.Ink * 0.85f, least);
            }
        }
    }

    /// <summary>The door's panel shrunk to <paramref name="part"/> of its length from where it hangs, as a clipped bar.</summary>
    private void Segment(SpriteBatch sb, in Viewport view, Vector2 center, Vector2 size, bool horizontal, float part, Item item, Color color, float least)
    {
        Vector2 from, to;
        float thickness;
        if (horizontal)
        {
            float left = center.X - size.X / 2f, right = center.X + size.X / 2f;
            (left, right) = item.FlippedX ? (right - size.X * part, right) : (left, left + size.X * part);
            from = new Vector2(left, center.Y);
            to = new Vector2(right, center.Y);
            thickness = size.Y;
        }
        else
        {
            float bottom = center.Y - size.Y / 2f, top = center.Y + size.Y / 2f;
            (bottom, top) = item.FlippedY ? (bottom, bottom + size.Y * part) : (top - size.Y * part, top);
            from = new Vector2(center.X, bottom);
            to = new Vector2(center.X, top);
            thickness = size.X;
        }
        Vector2 a = view.ToScreen(from), b = view.ToScreen(to);
        if (view.ClipSegment(ref a, ref b))
        {
            pen.Line(sb, a, b, color, MathF.Max(thickness * view.Scale, least), shadow: false);
        }
    }

    /// <summary>Bounds a screen rectangle to the viewport's box; false when nothing is left.</summary>
    private bool Clamp(in Viewport view, ref Vector2 min, ref Vector2 max)
    {
        min = Vector2.Max(min, view.ScreenCenter - view.HalfSize);
        max = Vector2.Min(max, view.ScreenCenter + view.HalfSize);
        return max.X > min.X && max.Y > min.Y;
    }
}
