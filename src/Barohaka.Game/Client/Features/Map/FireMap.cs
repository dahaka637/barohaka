using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Client.Presentation.Tactical;
using Barohaka.Client.World.Tactical;
using Barohaka.Core.Aim;
using Barohaka.Core.Relations;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Viewport = Barohaka.Client.Presentation.Tactical.Viewport;

namespace Barohaka.Client.Features.Map;

/// <summary>
/// The fire-control map at a turret (M2), from the aim's published frame: the barrel's predicted flight up to what it
/// meets, the target in focus bracketed (amber when locked) with its meeting point and blast, each hull's motion for a
/// second, and the target hull's ghost where the shot meets it. Its frame: the own hull with the nearest hostile one and
/// the focus (N), or a radius around the own hull; the wheel widens the frame, or zooms in past it onto the own hull
/// until zoomed out again or the enemy comes into view.
/// </summary>
internal sealed class FireMap(ClientContext context)
{
    /// <summary>The frame never shows less than this around the hulls, and the radius around the own hull before the wheel, metres.</summary>
    private const float MinFireMeters = 25f, AroundMeters = 100f;

    private float wheelFactor = 1f;
    private float? manualHalf;
    private bool framed = true, enemyWasInside;

    public void ToggleFrame()
    {
        framed = !framed;
        Reset();
    }

    public void Reset() => (wheelFactor, manualHalf) = (1f, null);

    /// <summary>What the map shows, after a wheel step (1: none).</summary>
    public (Vector2 Center, float Half) View(TacticalScene scene, float step)
    {
        AimFrame aim = context.Aim;
        var (center, half, isFramed) = Frame(scene, aim);
        Vector2 own = aim.Pivot; // around the weapon itself, not the hull's centre
        if (!isFramed)
        {
            manualHalf = null;
            wheelFactor = Math.Clamp(wheelFactor * step, 0.25f, 8f);
            return (center, half * wheelFactor);
        }
        Vector2 enemy = NearestEnemy(scene, own)?.Center ?? (aim.TryGet(aim.GuideId, out ContactMark focus) ? focus.Point : own);
        if (manualHalf is { } zoomed)
        {
            manualHalf = zoomed * step;
        }
        else if (wheelFactor * step < 1f)
        {
            manualHalf = half * wheelFactor * step;
            wheelFactor = 1f;
            enemyWasInside = Inside(enemy, own, manualHalf.Value);
        }
        else
        {
            wheelFactor = MathF.Min(wheelFactor * step, 8f);
        }
        if (manualHalf is { } h)
        {
            bool inside = Inside(enemy, own, h);
            if (h >= half || inside && !enemyWasInside)
            {
                manualHalf = null;
            }
            else
            {
                enemyWasInside = inside;
                return (own, h);
            }
        }
        return (center, half * wheelFactor);

        static bool Inside(Vector2 point, Vector2 center, float half) => MathF.Abs(point.X - center.X) < half && MathF.Abs(point.Y - center.Y) < half;
    }

    private (Vector2 Center, float Half, bool Framed) Frame(TacticalScene scene, AimFrame aim)
    {
        Vector2 own = aim.OwnSubmarine?.WorldPosition ?? aim.Pivot;
        Outline? enemy = framed ? NearestEnemy(scene, own) : null;
        bool hasFocus = aim.TryGet(aim.GuideId, out ContactMark focus);
        if (!framed || enemy is null && !hasFocus)
        {
            return (aim.Pivot, AroundMeters * 100f, false);
        }
        float ownExtent = aim.OwnSubmarine is { } sub ? MathF.Max(sub.Borders.Width, sub.Borders.Height) / 2f : 1000f;
        Vector2 min = own - new Vector2(ownExtent), max = own + new Vector2(ownExtent);
        if (enemy is { } hull)
        {
            (min, max) = (Vector2.Min(min, hull.Min), Vector2.Max(max, hull.Max));
        }
        if (hasFocus)
        {
            (min, max) = (Vector2.Min(min, focus.Min), Vector2.Max(max, focus.Max));
            if (focus.Solution.IsHit)
            {
                Vector2 meeting = Meeting(focus);
                (min, max) = (Vector2.Min(min, meeting), Vector2.Max(max, meeting));
            }
        }
        Vector2 size = max - min;
        return ((min + max) / 2f, MathF.Max(MathF.Max(size.X, size.Y) / 2f * 1.2f, MinFireMeters * 100f), true);
    }

    private static Outline? NearestEnemy(TacticalScene scene, Vector2 own)
    {
        Outline? enemy = null;
        float nearest = float.MaxValue;
        foreach (Outline outline in scene.Outlines)
        {
            float distance = Vector2.DistanceSquared(outline.Center, own);
            if (!outline.IsOwn && outline.Relation == Relation.Hostile && distance < nearest)
            {
                (nearest, enemy) = (distance, outline);
            }
        }
        return enemy;
    }

    private static Vector2 Meeting(in ContactMark focus) => new Vector2(focus.Solution.Impact.X, focus.Solution.Impact.Y) * 100f;

    public void Draw(SpriteBatch sb, HudFrame hud, in Viewport view, float width)
    {
        AimFrame aim = context.Aim;
        Pen pen = hud.Pen;
        float s = hud.Scale;
        if (aim.OwnSubmarine is { Removed: false } own)
        {
            Velocity(pen, sb, view, own.WorldPosition, aim.OwnVelocity, Theme.Friendly, width, s);
        }
        if (aim.TryGet(aim.GuideId, out ContactMark focus))
        {
            bool locked = focus.Id == aim.LockedId;
            Velocity(pen, sb, view, focus.Point, focus.Velocity, locked ? Theme.Lock : Theme.Hostile, width, s);
            // Quiet: four short corners a little off the target, fainter while only suggested, never a closed box.
            Color color = locked ? Theme.Lock * 0.7f : Theme.Hostile * 0.45f;
            Vector2 a = view.ToScreen(focus.Min), b = view.ToScreen(focus.Max);
            Vector2 min = Vector2.Min(a, b) - new Vector2(4f * s), max = Vector2.Max(a, b) + new Vector2(4f * s);
            if (view.Contains((min + max) / 2f))
            {
                pen.Brackets(sb, min, max, MathF.Min(5f * s, MathF.Min(max.X - min.X, max.Y - min.Y) * 0.25f), color, width * 0.8f);
            }
            if (focus.Solution.IsHit)
            {
                Vector2 meeting = Meeting(focus), from = view.ToScreen(focus.Point), to = view.ToScreen(meeting), cf = from, ct = to;
                if (view.ClipSegment(ref cf, ref ct))
                {
                    pen.Dashed(sb, cf, ct, Theme.Ink * 0.45f, width, 2f * s, 3f * s);
                }
                if (view.Contains(to))
                {
                    pen.Ring(sb, to, 4f * s, color, width * 0.8f, 16);
                }
                if (aim.HasArea && view.Contains(to))
                {
                    // The focus's blast: its reach, the number it takes, red when it reaches the own side.
                    Color blast = aim.AreaDanger ? Theme.Hostile : Theme.Lock;
                    float radius = MathF.Max(aim.AreaRadius * view.Scale, 3f * s);
                    pen.Ring(sb, to, radius, blast * 0.6f, width, 32);
                    if (aim.AreaCount >= 2)
                    {
                        var (text, size) = hud.Texts.Number("×{0}", aim.AreaCount);
                        pen.Text(sb, GUIStyle.SmallFont, text, to - new Vector2(0f, radius + 2f * s), blast, new Vector2(0.5f, 1f), size);
                    }
                }
            }
        }
        Ghost(pen, sb, aim.Path, view, width, s);
        FirePathDots.Draw(pen, sb, aim.Path, view, width, s);
    }

    /// <summary>An arrow for one second of travel (no text: the map stays a picture).</summary>
    private static void Velocity(Pen pen, SpriteBatch sb, in Viewport view, Vector2 world, Vector2 velocity, Color color, float width, float s)
    {
        if (velocity.Length() / 100f < 0.3f)
        {
            return;
        }
        Vector2 from = view.ToScreen(world), to = view.ToScreen(world + velocity), a = from, b = to;
        if (view.Contains(from) && Vector2.DistanceSquared(a, b) > 4f && view.ClipSegment(ref a, ref b))
        {
            pen.Line(sb, a, b, color * 0.8f, width);
            if (view.Contains(to))
            {
                pen.Chevron(sb, to, Vector2.Normalize(to - from), 4f * s, color * 0.8f, width);
            }
        }
    }

    /// <summary>The guide's submarine where the barrel's shot meets it: its hull dashed (green centre band, amber hull, faint near miss) and a track from where it is.</summary>
    private static void Ghost(Pen pen, SpriteBatch sb, FirePath path, in Viewport view, float width, float s)
    {
        if (path.GhostSub is not { Removed: false, HullVertices: { Count: >= 3 } hull } sub || path.GhostHit == GhostState.None)
        {
            return;
        }
        Color color = path.GhostHit switch
        {
            GhostState.Central => Theme.Friendly * 0.8f,
            GhostState.Hull => Theme.Lock * 0.75f,
            _ => Theme.Ink * 0.45f,
        };
        Vector2 origin = sub.WorldPosition + path.GhostShift;
        Vector2 previous = view.ToScreen(origin + hull[^1] * 100f);
        for (int i = 0; i < hull.Count; i++)
        {
            Vector2 next = view.ToScreen(origin + hull[i] * 100f), a = previous, b = next;
            if (view.ClipSegment(ref a, ref b))
            {
                pen.Dashed(sb, a, b, color, width, 3f * s, 3f * s);
            }
            previous = next;
        }
        Vector2 from = view.ToScreen(sub.WorldPosition), to = view.ToScreen(origin);
        if (view.ClipSegment(ref from, ref to))
        {
            pen.Dashed(sb, from, to, color * 0.6f, width, 1.5f * s, 4f * s);
        }
    }
}
