using Barohaka.Core.Layout;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Client.Presentation;

/// <summary>
/// Labels the HUD's layout moved away from what they mark (docs/04 §5): a thin leader from the mark to the label's
/// nearest edge, so a label pushed aside still says what it belongs to; and the spread of a joined label's members.
/// </summary>
internal static class Callouts
{
    /// <summary>A leader from <paramref name="anchor"/> to the label when it lies farther than <paramref name="slack"/> (its own gap).</summary>
    public static void Leader(Pen pen, SpriteBatch sb, Vector2 anchor, in LaidLabel label, Color color, float width, float slack)
    {
        Vector2 nearest = Vector2.Clamp(anchor, new Vector2(label.Min.X, label.Min.Y), new Vector2(label.Max.X, label.Max.Y));
        if (Vector2.DistanceSquared(anchor, nearest) > slack * slack)
        {
            pen.Line(sb, anchor, nearest, color, width, shadow: false);
        }
    }

    /// <summary>
    /// The nearest and farthest of the labels joined into the one at <paramref name="head"/> (every member of a joined
    /// label is laid at its head's box), from <paramref name="members"/>' ids and distances.
    /// </summary>
    public static (float Near, float Far) Span(HudLayout layout, List<(int Id, float Distance)> members, in LaidLabel head)
    {
        float near = float.MaxValue, far = 0f;
        foreach (var (id, distance) in members)
        {
            if (layout.TryGet(id, out LaidLabel laid) && laid.Min == head.Min)
            {
                (near, far) = (MathF.Min(near, distance), MathF.Max(far, distance));
            }
        }
        return near <= far ? (near, far) : (0f, 0f);
    }

    /// <summary>
    /// The widest distance span a joined label shows on screen ("888–889 m"): labels that may join are asked at least
    /// this wide, so the span drawn never spills past the box the layout gave them.
    /// </summary>
    public static Vector2 WidestSpan(TextCache texts, string metres) => texts.Range(metres, 888, 889).Size;

    /// <summary>Where a line of text <paramref name="width"/> wide starts, centred in the label's box, <paramref name="down"/> below its top.</summary>
    public static Vector2 Centred(in LaidLabel label, float width, float down) =>
        new(label.Min.X + (label.Max.X - label.Min.X - width) / 2f, label.Min.Y + down);

    public static NumVector2 Num(Vector2 v) => new(v.X, v.Y);

    public static Vector2 Xna(NumVector2 v) => new(v.X, v.Y);
}
