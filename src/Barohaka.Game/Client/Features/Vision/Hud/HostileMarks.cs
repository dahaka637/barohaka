using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Core.Layout;
using Barohaka.Core.Relations;
using Barohaka.Core.Targeting;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Vision.Hud;

/// <summary>
/// Hostiles in view: brackets that breathe in and out around the body, and the distance under it; hostiles close
/// together share one label, from the nearest to the farthest (the layout joins them).
/// </summary>
internal sealed class HostileMarks(VisionWords words, ClientContext context)
{
    private const int Kind = 12;

    private readonly List<(int Id, float Distance)> asked = [];

    public void Plan(HudFrame hud, Beings beings)
    {
        asked.Clear();
        if (Character.Controlled is not { } me)
        {
            return;
        }
        foreach (Character being in beings.List)
        {
            if (!Box(hud, being, out Vector2 min, out Vector2 max, out Vector2 pad))
            {
                continue;
            }
            float distance = Vector2.Distance(me.WorldPosition, being.WorldPosition);
            int id = HudLayout.LabelId(Kind, being.ID);
            asked.Add((id, distance));
            var anchor = new Vector2((min.X + max.X) / 2f, max.Y + pad.Y);
            hud.Layout.Request(id, HudLayout.LabelId(Kind, 0), Callouts.Num(anchor), Callouts.Num(Vector2.Max(hud.Texts.Number(words.Metres, Metres(distance)).Size, Callouts.WidestSpan(hud.Texts, words.Metres))),
                1f * hud.Scale, below: true, priority: 30);
        }
    }

    public void Draw(SpriteBatch sb, HudFrame hud, Beings beings)
    {
        float s = hud.Scale, width = MathF.Max(1f, Theme.Stroke * s);
        foreach (Character being in beings.List)
        {
            if (!Box(hud, being, out Vector2 min, out Vector2 max, out Vector2 pad))
            {
                continue;
            }
            hud.Pen.Brackets(sb, min - pad, max + pad, MathF.Min(10f * s, (max.X - min.X) / 3f + 4f * s), Theme.OutlineHostile, width * 1.2f);
            if (context.Relations.PursuitOf(being) == Pursuit.Us)
            {
                // Coming at the player or their submarine (the server's word): a small chevron over the brackets.
                hud.Pen.Chevron(sb, new Vector2((min.X + max.X) / 2f, min.Y - pad.Y - 3f * s), Vector2.UnitY, 6f * s, Theme.OutlineHostile, width);
            }
            if (!hud.Layout.TryGet(HudLayout.LabelId(Kind, being.ID), out LaidLabel label) || !label.Head)
            {
                continue;
            }
            var (near, far) = Callouts.Span(hud.Layout, asked, label);
            var (text, size) = hud.Texts.Range(words.Metres, Metres(near), Metres(far));
            Callouts.Leader(hud.Pen, sb, new Vector2((min.X + max.X) / 2f, max.Y + pad.Y), label, Theme.OutlineHostile * 0.6f, width, 6f * s);
            hud.Pen.Text(sb, GUIStyle.SmallFont, text, Callouts.Centred(label, size.X, 0f), Theme.OutlineHostile, Vector2.Zero, size);
        }
    }

    /// <summary>A living hostile's limbs on screen, and the breathing pad around them; false for anyone else.</summary>
    private bool Box(HudFrame hud, Character being, out Vector2 min, out Vector2 max, out Vector2 pad)
    {
        (min, max) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        pad = new Vector2((7f + 2f * MathF.Sin((float)hud.Now * 3f)) * hud.Scale);
        if (being.Removed || being.IsDead || context.Relations.Of(being).Relation != Relation.Hostile)
        {
            return false;
        }
        foreach (Limb limb in being.AnimController.Limbs)
        {
            if (limb.Removed || limb.Hidden || limb.IsSevered)
            {
                continue;
            }
            Vector2 at = hud.Camera.WorldToScreen(limb.WorldPosition);
            float radius = MathF.Max((limb.body?.GetMaxExtent() ?? 0.2f) * 50f * hud.Camera.Zoom, 3f);
            (min, max) = (Vector2.Min(min, at - new Vector2(radius)), Vector2.Max(max, at + new Vector2(radius)));
        }
        return min.X < max.X;
    }

    private static int Metres(float distance) => (int)MathF.Round(distance / 100f);
}
