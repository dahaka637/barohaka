using Barotrauma;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.World;

/// <summary>What a point of interest is.</summary>
internal enum PointKind : byte { Egg, Mineral, Toxin }

/// <summary>
/// Eggs, minerals and toxin vents lying in the world (not carried or stored) near the view, four times a second, at most
/// 64: what the vision marks.
/// </summary>
internal sealed class PointReader
{
    private const double Interval = 0.25;
    private const int MaxPoints = 64;
    private static readonly Identifier OreTag = "ore".ToIdentifier(), ToxinTag = "toxinsvent".ToIdentifier();

    private readonly List<(Item Item, PointKind Kind)> points = [];
    private double readAt = double.NegativeInfinity;

    public IReadOnlyList<(Item Item, PointKind Kind)> Points => points;

    /// <summary>The points within <paramref name="view"/> (world display units, Y its top edge) widened by <paramref name="margin"/>.</summary>
    public void Refresh(Rectangle view, float margin, double now)
    {
        if (now - readAt < Interval)
        {
            return;
        }
        readAt = now;
        points.Clear();
        foreach (Item item in Item.ItemList)
        {
            if (points.Count == MaxPoints)
            {
                break;
            }
            Vector2 at = item.WorldPosition;
            if (item.Removed || item.ParentInventory is not null || item.HiddenInGame
                || at.X < view.X - margin || at.X > view.Right + margin || at.Y > view.Y + margin || at.Y < view.Y - view.Height - margin)
            {
                continue;
            }
            if (item.HasTag(ToxinTag))
            {
                points.Add((item, PointKind.Toxin));
            }
            else if (item.HasTag(OreTag))
            {
                points.Add((item, PointKind.Mineral));
            }
            else if (item.Prefab.Identifier.Value.Contains("egg", StringComparison.OrdinalIgnoreCase))
            {
                points.Add((item, PointKind.Egg));
            }
        }
    }

    public void Clear()
    {
        points.Clear();
        readAt = double.NegativeInfinity;
    }
}
