using Barotrauma;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.World.Weapon;

/// <summary>
/// Water or air where a round flies, as the game decides it for an item every tick (<c>Item.IsInWater</c>): outside every
/// room it is in the sea; inside one, underwater below that room's water surface. A round fired from a dry room through
/// a breach at a creature outside falls only while it is in the air, then flies straight in the water (its buoyancy
/// cancels its weight): the solver is handed this when the line to a target passes between the two.
/// </summary>
internal sealed class RoundMedium
{
    /// <summary>Spacing of the points tested along the line to a target, sim units, and how many at most.</summary>
    private const float Spacing = 0.5f;
    private const int MaxPoints = 64;

    // The room found last: a round crosses few, so the next point is usually in it (Hull.FindHull checks it first).
    private Hull? guess;

    public RoundMedium() => At = SubmergedAt;

    /// <summary>How submerged a round is at a point, world sim units: 1 underwater, 0 in dry air.</summary>
    public Func<NumVector2, float> At { get; }

    /// <summary>Forgets the room found last (a new round of the game, rooms removed).</summary>
    public void Clear() => guess = null;

    private float SubmergedAt(NumVector2 point)
    {
        var world = new Vector2(point.X * 100f, point.Y * 100f);
        if (guess is { Removed: true })
        {
            guess = null;
        }
        Hull? hull = Hull.FindHull(world, guess);
        if (hull is null)
        {
            return 1f;
        }
        guess = hull;
        return hull.WaterVolume > 0f && world.Y < hull.WorldSurface ? 1f : 0f;
    }

    /// <summary>True when the straight line from <paramref name="from"/> to <paramref name="to"/> (world sim units) passes between water and air.</summary>
    public bool Varies(NumVector2 from, NumVector2 to)
    {
        float first = SubmergedAt(from);
        float length = NumVector2.Distance(from, to);
        int points = Math.Clamp((int)MathF.Ceiling(length / Spacing), 1, MaxPoints);
        for (int i = 1; i <= points; i++)
        {
            if (SubmergedAt(NumVector2.Lerp(from, to, (float)i / points)) != first)
            {
                return true;
            }
        }
        return false;
    }
}
