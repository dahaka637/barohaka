using Barotrauma;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.World.Throws;

/// <summary>The thrower's rooms, as a thrown item finds them (Item.FindHull, Item.ApplyWaterForces).</summary>
internal sealed class HullSurroundings : IThrowSurroundings
{
    /// <summary>How far past a submarine's borders an item out of its rooms still counts as inside it, display units.</summary>
    private const int BorderMargin = 100;

    private Submarine? frame;
    private Hull? last;

    /// <summary>For a throw from inside <paramref name="submarine"/> (null: open water).</summary>
    public void Reset(Submarine? submarine) => (frame, last) = (submarine, null);

    public Place Locate(Vector2 position, out float waterLine)
    {
        waterLine = float.NegativeInfinity;
        Vector2 display = position * 100f;
        Hull? hull = Hull.FindHull(display + (frame?.Position ?? Vector2.Zero), last);
        last = hull;
        if (frame is null)
        {
            return hull is null ? Place.Water : Place.Away;
        }
        if (hull is null)
        {
            // Between the rooms (a doorway's depth): the game counts that as open water and flies it on; past the
            // submarine's borders it has left it. Borders: around the centre, Y its top; its inside is around HiddenSubPosition.
            Rectangle b = frame.Borders;
            var borders = new Rectangle(b.X + (int)frame.HiddenSubPosition.X - BorderMargin, b.Y + (int)frame.HiddenSubPosition.Y + BorderMargin,
                b.Width + 2 * BorderMargin, b.Height + 2 * BorderMargin);
            return Submarine.RectContains(borders, display, inclusive: true) ? Place.Water : Place.Away;
        }
        if (hull.Submarine != frame)
        {
            return Place.Away;
        }
        waterLine = (hull.Rect.Y - hull.Rect.Height + hull.WaterVolume / hull.Rect.Width) / 100f;
        return Place.Room;
    }
}
