using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Client.World.Intel;
using Barohaka.Core.Layout;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Intel.Hud;

/// <summary>
/// A pin on each mission target in its kind's colour, a crosshair on a person or creature (a pin would trail it): the
/// kind's word and the name over where it lies and the distance. Targets close together whose labels say the same share
/// one, with how many and the distances from the nearest to the farthest (the layout joins them). Off screen, arrows at
/// the edge for the nearest few, the same name close together as one label.
/// </summary>
internal sealed class WantedMarks
{
    private const int Label = 34, Arrow = 35;

    /// <summary>Most off-screen arrows at once (the nearest): a mining mission alone has a dozen minerals.</summary>
    private const int MaxArrows = 6;

    private readonly List<(int Id, float Distance)> asked = [], pointed = [];
    private readonly List<(int Index, float Distance)> offScreen = [];

    // The same number for the same words this frame: labels that say the same may join.
    private readonly Dictionary<(string Title, string Where), int> labelKeys = [];
    private readonly Dictionary<string, int> titleKeys = new(StringComparer.Ordinal);
    private readonly List<int> chosen = [];
    private readonly HashSet<int> arrowed = [];

    public void Plan(HudFrame hud, Character me, IntelWords words, List<Wanted> targets)
    {
        asked.Clear();
        pointed.Clear();
        offScreen.Clear();
        labelKeys.Clear();
        titleKeys.Clear();
        chosen.Clear();
        arrowed.Clear();
        float s = hud.Scale;
        Vector2 span = Callouts.WidestSpan(hud.Texts, words.Metres);
        for (int i = 0; i < targets.Count; i++)
        {
            Wanted w = targets[i];
            if (!Live(w, me, hud, out Vector2 point, out float distance))
            {
                continue;
            }
            if (!IntelHud.OnScreen(hud, point))
            {
                offScreen.Add((i, distance));
                continue;
            }
            int id = HudLayout.LabelId(Label, w.Target.Subject.ID);
            asked.Add((id, distance));
            Vector2 title = hud.Texts.Times(w.Title, 88).Size, where = w.Where.Length > 0 ? hud.Texts.Measure(w.Where) : Vector2.Zero;
            var size = new Vector2(MathF.Max(title.X, MathF.Max(where.X, span.X)), title.Y + where.Y + span.Y);
            hud.Layout.Request(id, HudLayout.LabelId(Label, Key(labelKeys, (w.Title, w.Where))), Callouts.Num(Top(w, point, s)), Callouts.Num(size),
                0f, below: false, priority: 50);
        }
        offScreen.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        // The nearest few kinds of target off screen (a kind and name), each with all its members: one arrow each, one label for them.
        foreach (var (index, _) in offScreen)
        {
            int key = Key(titleKeys, targets[index].Title);
            if (!chosen.Contains(key) && chosen.Count < MaxArrows)
            {
                chosen.Add(key);
            }
        }
        foreach (var (index, distance) in offScreen)
        {
            Wanted w = targets[index];
            int key = Key(titleKeys, w.Title);
            if (!chosen.Contains(key) || !IntelHud.Edge(hud, hud.Camera.WorldToScreen(w.Target.Anchor.WorldPosition), out Vector2 tip, out Vector2 direction))
            {
                continue;
            }
            int id = HudLayout.LabelId(Arrow, w.Target.Subject.ID);
            pointed.Add((id, distance));
            arrowed.Add(id);
            Vector2 name = hud.Texts.Times(w.Target.Name, 88).Size;
            hud.Layout.Request(id, HudLayout.LabelId(Arrow, key), Callouts.Num(tip - direction * 22f * s),
                Callouts.Num(new Vector2(MathF.Max(name.X, span.X), name.Y + span.Y)), -(name.Y + span.Y) / 2f, below: false, priority: 40);
        }
    }

    public void Draw(SpriteBatch sb, HudFrame hud, Character me, IntelWords words, List<Wanted> targets)
    {
        float s = hud.Scale, width = MathF.Max(1f, Theme.Stroke * 1.2f * s);
        for (int i = 0; i < targets.Count; i++)
        {
            Wanted w = targets[i];
            if (!Live(w, me, hud, out Vector2 point, out _))
            {
                continue;
            }
            Color color = IntelHud.KindColor(w.Target.Kind);
            if (!IntelHud.OnScreen(hud, point))
            {
                int arrowId = HudLayout.LabelId(Arrow, w.Target.Subject.ID);
                if (arrowed.Contains(arrowId) && IntelHud.Edge(hud, point, out Vector2 tip, out Vector2 direction))
                {
                    hud.Pen.Chevron(sb, tip, direction, 10f * s, color, width * 1.3f); // the direction stays even with no room for words
                    if (hud.Layout.TryGet(arrowId, out LaidLabel arrow) && arrow.Head)
                    {
                        Words(sb, hud, words, arrow, w.Target.Name, null, pointed, color);
                    }
                }
                continue;
            }
            Mark(sb, hud, w, point, color, width);
            if (hud.Layout.TryGet(HudLayout.LabelId(Label, w.Target.Subject.ID), out LaidLabel label) && label.Head)
            {
                Callouts.Leader(hud.Pen, sb, Top(w, point, s), label, color * 0.6f, width, 6f * s);
                Words(sb, hud, words, label, w.Title, w.Where, asked, color);
            }
        }
    }

    private static int Key<T>(Dictionary<T, int> keys, T words) where T : notnull
    {
        if (!keys.TryGetValue(words, out int key))
        {
            keys[words] = key = keys.Count;
        }
        return key;
    }

    /// <summary>The title (with how many, when joined), where it lies, and the distance span, centred in the label's box.</summary>
    private static void Words(SpriteBatch sb, HudFrame hud, IntelWords words, in LaidLabel label, string title, string? where,
        List<(int Id, float Distance)> members, Color color)
    {
        var (text, size) = label.Count > 1 ? hud.Texts.Times(title, label.Count) : (title, hud.Texts.Measure(title));
        hud.Pen.Text(sb, GUIStyle.SmallFont, text, Callouts.Centred(label, size.X, 0f), color, Vector2.Zero, size);
        float down = size.Y;
        if (!string.IsNullOrEmpty(where))
        {
            Vector2 whereSize = hud.Texts.Measure(where);
            hud.Pen.Text(sb, GUIStyle.SmallFont, where, Callouts.Centred(label, whereSize.X, down), Theme.Ink * 0.8f, Vector2.Zero, whereSize);
            down += whereSize.Y;
        }
        var (near, far) = Callouts.Span(hud.Layout, members, label);
        var (distance, distanceSize) = hud.Texts.Range(words.Metres, IntelHud.Metres(near), IntelHud.Metres(far));
        hud.Pen.Text(sb, GUIStyle.SmallFont, distance, Callouts.Centred(label, distanceSize.X, down), Theme.Ink * 0.75f, Vector2.Zero, distanceSize);
    }

    /// <summary>A crosshair on a body (it moves), a pin on a spot.</summary>
    private static void Mark(SpriteBatch sb, HudFrame hud, in Wanted w, Vector2 point, Color color, float width)
    {
        float s = hud.Scale;
        if (w.Target.Subject is Character)
        {
            float r = 11f * s;
            hud.Pen.Ring(sb, point, r, color, width, 20);
            hud.Pen.Line(sb, point - new Vector2(r + 5f * s, 0f), point - new Vector2(r - 4f * s, 0f), color, width);
            hud.Pen.Line(sb, point + new Vector2(r - 4f * s, 0f), point + new Vector2(r + 5f * s, 0f), color, width);
            hud.Pen.Line(sb, point - new Vector2(0f, r + 5f * s), point - new Vector2(0f, r - 4f * s), color, width);
            hud.Pen.Line(sb, point + new Vector2(0f, r - 4f * s), point + new Vector2(0f, r + 5f * s), color, width);
            return;
        }
        Vector2 head = point - new Vector2(0f, 22f * s);
        hud.Pen.Line(sb, point, head + new Vector2(0f, 6f * s), color * 0.8f, width);
        hud.Pen.Dot(sb, point, 2f * s, color);
        hud.Pen.Diamond(sb, head, 6f * s, color, width * 1.2f);
        hud.Pen.Dot(sb, head, 2f * s, color);
    }

    /// <summary>The top of a target's mark, where its label meets it.</summary>
    private static Vector2 Top(in Wanted w, Vector2 point, float s) =>
        point - new Vector2(0f, w.Target.Subject is Character ? 16f * s : 28f * s);

    /// <summary>A target still there (checked first: a removed character's position makes the game log an error), where it is.</summary>
    private static bool Live(in Wanted w, Character me, HudFrame hud, out Vector2 point, out float distance)
    {
        (point, distance) = (default, 0f);
        if (w.Target.Subject.Removed || w.Target.Anchor.Removed)
        {
            return false;
        }
        Vector2 world = w.Target.Anchor.WorldPosition;
        point = hud.Camera.WorldToScreen(world);
        distance = Vector2.Distance(me.WorldPosition, world);
        return true;
    }
}
