using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Client.Presentation.Tactical;
using Barohaka.Core.Aim;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Viewport = Barohaka.Client.Presentation.Tactical.Viewport;

namespace Barohaka.Client.Features.Map;

/// <summary>
/// The barrel's predicted flight on the fire-control map: evenly spaced dots along the whole curve (the spacing carries
/// from point to point, so it reads the same at any zoom), green when it ends on an enemy, red on someone else; fainter
/// past the round's deactivation with a ring where that starts; at its end a cross, or a fused round's fragment reach.
/// </summary>
internal static class FirePathDots
{
    public static void Draw(Pen pen, SpriteBatch sb, FirePath path, in Viewport view, float width, float s)
    {
        if (!path.Valid)
        {
            return;
        }
        Color color = path.End is PathEnd.HostileSubmarine or PathEnd.HostileCharacter ? Theme.Friendly
            : path.End is PathEnd.Character or PathEnd.OwnSubmarine ? Theme.Hostile : Theme.Ink * 0.85f;
        float spacing = 6f * s, carried = 0f;
        for (int i = 1; i < path.Count; i++)
        {
            Vector2 a = view.ToScreen(path.Points[i - 1]), b = view.ToScreen(path.Points[i]);
            float length = Vector2.Distance(a, b);
            if (length < 1e-3f)
            {
                continue;
            }
            Vector2 direction = (b - a) / length;
            Color dot = i > path.ReachIndex ? color * 0.35f : color;
            for (float at = carried == 0f ? 0f : spacing - carried; at < length; at += spacing)
            {
                Vector2 point = a + direction * at;
                if (view.Contains(point))
                {
                    pen.Dot(sb, point, 2f * s, dot, shadow: false);
                }
            }
            carried = (carried + length) % spacing;
        }
        if (path.ReachIndex < path.Count - 1 && view.Contains(view.ToScreen(path.Points[path.ReachIndex])))
        {
            pen.Ring(sb, view.ToScreen(path.Points[path.ReachIndex]), 3.5f * s, color * 0.8f, width, 12);
        }
        Vector2 end = view.ToScreen(path.Points[path.Count - 1]);
        if (!view.Contains(end))
        {
            return;
        }
        if (path.End == PathEnd.Horizon)
        {
            if (path.BurstReach > 0f)
            {
                // A fused round (flak) bursts here: its fragments' reach. Otherwise the horizon of the prediction: no mark.
                pen.Ring(sb, end, MathF.Max(path.BurstReach * view.Scale, 4f * s), color * 0.55f, width, 32);
                pen.Dot(sb, end, 2.5f * s, color);
            }
            return;
        }
        float arm = 4f * s;
        pen.Line(sb, end - new Vector2(arm), end + new Vector2(arm), color, width * 1.3f);
        pen.Line(sb, end + new Vector2(-arm, arm), end + new Vector2(arm, -arm), color, width * 1.3f);
    }
}
