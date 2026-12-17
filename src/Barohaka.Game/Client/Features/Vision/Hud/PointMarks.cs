using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Client.World;
using Barohaka.Core.Layout;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Vision.Hud;

/// <summary>
/// Eggs, minerals and toxin vents: a mark in their colour; the name of those near the cursor under them, several of the
/// same close together once with how many ("Crawler Egg ×4", the layout joins equal names).
/// </summary>
internal sealed class PointMarks
{
    private const int Kind = 11;
    private const float NameRadius = 24f;

    private readonly Dictionary<string, int> nameKeys = new(StringComparer.Ordinal);

    public void Plan(HudFrame hud, IReadOnlyList<(Item Item, PointKind Kind)> points)
    {
        nameKeys.Clear();
        Vector2 mouse = PlayerInput.MousePosition;
        for (int i = 0; i < points.Count; i++)
        {
            Item item = points[i].Item;
            Vector2 at = hud.Camera.WorldToScreen(item.WorldPosition);
            if (item.Removed || item.ParentInventory is not null || Vector2.Distance(mouse, at) >= NameRadius * hud.Scale)
            {
                continue;
            }
            string name = item.Name;
            if (!nameKeys.TryGetValue(name, out int key))
            {
                nameKeys[name] = key = nameKeys.Count;
            }
            hud.Layout.Request(HudLayout.LabelId(Kind, item.ID), HudLayout.LabelId(Kind, key), Callouts.Num(at),
                Callouts.Num(hud.Texts.Times(name, 88).Size), 8f * hud.Scale, below: true, priority: 10);
        }
    }

    public void Draw(SpriteBatch sb, HudFrame hud, IReadOnlyList<(Item Item, PointKind Kind)> points)
    {
        float s = hud.Scale, width = MathF.Max(1f, Theme.Stroke * s);
        for (int i = 0; i < points.Count; i++)
        {
            var (item, kind) = points[i];
            if (item.Removed || item.ParentInventory is not null)
            {
                continue;
            }
            Vector2 at = hud.Camera.WorldToScreen(item.WorldPosition);
            Color color = kind switch { PointKind.Egg => Theme.Egg, PointKind.Mineral => Theme.Mineral, _ => Theme.Toxin };
            switch (kind)
            {
                case PointKind.Egg:
                    hud.Pen.Ring(sb, at, 7f * s, color * 0.85f, width * 1.2f, 16);
                    hud.Pen.Ring(sb, at, 3f * s, color * 0.6f, width, 10);
                    break;
                case PointKind.Mineral:
                    hud.Pen.Diamond(sb, at, 6f * s, color * 0.9f, width * 1.2f);
                    hud.Pen.Dot(sb, at, 2f * s, color, shadow: false);
                    break;
                default:
                    hud.Pen.Warning(sb, at, 8f * s, color, width * 1.2f);
                    break;
            }
            if (!hud.Layout.TryGet(HudLayout.LabelId(Kind, item.ID), out LaidLabel label) || !label.Head)
            {
                continue;
            }
            var (text, size) = label.Count > 1 ? hud.Texts.Times(item.Name, label.Count) : (item.Name, hud.Texts.Measure(item.Name));
            Callouts.Leader(hud.Pen, sb, at, label, color * 0.6f, width, 12f * s);
            hud.Pen.Text(sb, GUIStyle.SmallFont, text, Callouts.Centred(label, size.X, 0f), color, Vector2.Zero, size);
        }
    }
}
