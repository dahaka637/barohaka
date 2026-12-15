using Barohaka.Aim;
using Barohaka.Input;
using Barohaka.Rendering;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Tactical;

/// <summary>The fire-control map at a turret: the barrel's predicted flight, the target in focus, its meeting point and blast, the hulls' motion and the target hull's ghost.</summary>
internal sealed partial class MapModule
{
    /// <summary>An arrow for one second of travel from <paramref name="world"/> (no text: the map stays a picture).</summary>
    private static void DrawVelocity(SpriteBatch sb, in Viewport view, Vector2 world, Vector2 velocity, Color color, float width, float s)
    {
        float metresPerSecond = velocity.Length() / 100f;
        if (metresPerSecond < 0.3f)
        {
            return;
        }
        Vector2 from = view.ToScreen(world), to = view.ToScreen(world + velocity);
        if (!view.Contains(from))
        {
            return;
        }
        Vector2 a = from, b = to;
        if (Vector2.DistanceSquared(a, b) > 4f && view.ClipSegment(ref a, ref b))
        {
            Draw.Line(sb, a, b, color * 0.8f, width);
            if (view.Contains(to))
            {
                Draw.Chevron(sb, to, Vector2.Normalize(to - from), 4f * s, color * 0.8f, width);
            }
        }
    }

    /// <summary>
    /// The barrel's predicted flight, dashed up to where it ends (a cross on a hull or rock, amber when it is a hostile
    /// hull; a small ring at the end of its reach), the target in focus bracketed (amber when locked) and its meeting
    /// point ringed, tied to the target by a dotted line.
    /// </summary>
    private void DrawFireControl(SpriteBatch sb, FireControlPicture fire, in Viewport view, float width, float s)
    {
        // One second of travel for each hull: how the meeting point will drift.
        if (fire.OwnSubmarine is { } own)
        {
            DrawVelocity(sb, view, own.WorldPosition, fire.OwnVelocity, Theme.Friendly, width, s);
        }
        if (fire.HasFocus)
        {
            DrawVelocity(sb, view, fire.FocusPosition, fire.FocusVelocity, fire.FocusLocked ? Theme.Lock : Theme.Hostile, width, s);
        }

        if (fire.HasFocus)
        {
            Color focusColor = fire.FocusLocked ? Theme.Lock : Theme.Hostile * 0.8f;
            Vector2 a = view.ToScreen(fire.FocusMin), b = view.ToScreen(fire.FocusMax);
            Vector2 min = Vector2.Min(a, b) - new Vector2(3f * s), max = Vector2.Max(a, b) + new Vector2(3f * s);
            if (view.Contains((min + max) / 2f))
            {
                Draw.Brackets(sb, min, max, MathF.Min(8f * s, (max.X - min.X) / 2f), focusColor, width);
            }
            if (fire.HasMeeting)
            {
                Vector2 from = view.ToScreen(fire.FocusPosition), to = view.ToScreen(fire.Meeting);
                Vector2 clippedFrom = from, clippedTo = to;
                if (view.ClipSegment(ref clippedFrom, ref clippedTo))
                {
                    Draw.Dashed(sb, clippedFrom, clippedTo, Theme.Ink * 0.45f, width, 2f * s, 3f * s);
                }
                if (view.Contains(to))
                {
                    Draw.Ring(sb, to, 5f * s, focusColor, width, 16);
                }
            }
        }

        DrawGhost(sb, fire, view, width, s);
        if (fire.HasFocus && fire.HasMeeting && fire.AreaRadius > 0f)
        {
            // The focus's blast: its reach around where it goes off, the number it takes, red when it reaches the own side.
            Vector2 blast = view.ToScreen(fire.Meeting);
            Color color = fire.AreaDanger ? Theme.Hostile : Theme.Lock;
            if (view.Contains(blast))
            {
                Draw.Ring(sb, blast, MathF.Max(fire.AreaRadius * view.Scale, 3f * s), color * 0.6f, width, 32);
                if (fire.AreaCount >= 2)
                {
                    var (text, size) = context.TextCache.Number("×{0}", fire.AreaCount);
                    Draw.Text(sb, GUIStyle.SmallFont, text, blast + new Vector2(0f, -MathF.Max(fire.AreaRadius * view.Scale, 3f * s) - 2f * s), color, new Vector2(0.5f, 1f), size);
                }
            }
        }
        if (fire.PathCount < 2)
        {
            return;
        }
        // Green when it ends on an enemy (hull or creature), red on a body that is not one.
        Color pathColor = fire.End is PathEnd.HostileSubmarine or PathEnd.HostileCharacter ? Theme.Friendly
            : fire.End is PathEnd.Character or PathEnd.OwnSubmarine ? Theme.Hostile : Theme.Ink * 0.85f;
        // Evenly spaced dots along the whole curve (the spacing carries over from point to point, so it reads the same at
        // any zoom); fainter past the round's deactivation, where it flies on harmless, with a ring where that starts.
        float spacing = 6f * s, carried = 0f;
        for (int i = 1; i < fire.PathCount; i++)
        {
            Vector2 a = view.ToScreen(fire.Path[i - 1]), b = view.ToScreen(fire.Path[i]);
            float length = Vector2.Distance(a, b);
            if (length < 1e-3f)
            {
                continue;
            }
            Vector2 direction = (b - a) / length;
            Color color = i > fire.ReachIndex ? pathColor * 0.35f : pathColor;
            float at = carried == 0f ? 0f : spacing - carried;
            for (; at < length; at += spacing)
            {
                Vector2 dot = a + direction * at;
                if (view.Contains(dot))
                {
                    Draw.Dot(sb, dot, 2f * s, color, shadow: false);
                }
            }
            carried = (carried + length) % spacing;
        }
        if (fire.ReachIndex < fire.PathCount - 1)
        {
            Vector2 reach = view.ToScreen(fire.Path[fire.ReachIndex]);
            if (view.Contains(reach))
            {
                Draw.Ring(sb, reach, 3.5f * s, pathColor * 0.8f, width, 12);
            }
        }
        Vector2 end = view.ToScreen(fire.Path[fire.PathCount - 1]);
        if (!view.Contains(end))
        {
            return;
        }
        if (fire.End == PathEnd.Horizon && fire.BurstReach > 0f)
        {
            // A fused round (flak) bursts here: its fragments' reach, where the cone of shrapnel can still hit.
            Draw.Ring(sb, end, MathF.Max(fire.BurstReach * view.Scale, 4f * s), pathColor * 0.55f, width, 32);
            Draw.Dot(sb, end, 2.5f * s, pathColor);
        }
        else if (fire.End == PathEnd.Horizon)
        {
            // The horizon of the prediction, not where the round stops: no mark.
        }
        else
        {
            float arm = 4f * s;
            Draw.Line(sb, end - new Vector2(arm), end + new Vector2(arm), pathColor, width * 1.3f);
            Draw.Line(sb, end + new Vector2(-arm, arm), end + new Vector2(arm, -arm), pathColor, width * 1.3f);
        }
    }

    /// <summary>
    /// The guide's submarine where it will be when the barrel's shot gets to it: its hull dashed (green in the centre band,
    /// amber on the hull, faint for a near miss) and a thin track from where it is.
    /// </summary>
    private static void DrawGhost(SpriteBatch sb, FireControlPicture fire, in Viewport view, float width, float s)
    {
        if (fire.GhostSub is not { HullVertices: { Count: >= 3 } hull } sub || fire.GhostHit == GhostState.None)
        {
            return;
        }
        Color color = fire.GhostHit switch
        {
            GhostState.Central => Theme.Friendly * 0.8f,
            GhostState.Hull => Theme.Lock * 0.75f,
            _ => Theme.Ink * 0.45f,
        };
        Vector2 origin = sub.WorldPosition + fire.GhostShift;
        Vector2 previous = view.ToScreen(origin + hull[^1] * 100f);
        for (int i = 0; i < hull.Count; i++)
        {
            Vector2 next = view.ToScreen(origin + hull[i] * 100f);
            Vector2 a = previous, b = next;
            if (view.ClipSegment(ref a, ref b))
            {
                Draw.Dashed(sb, a, b, color, width, 3f * s, 3f * s);
            }
            previous = next;
        }
        Vector2 from = view.ToScreen(sub.WorldPosition), to = view.ToScreen(origin);
        if (view.ClipSegment(ref from, ref to))
        {
            Draw.Dashed(sb, from, to, color * 0.6f, width, 1.5f * s, 4f * s);
        }
    }
}
