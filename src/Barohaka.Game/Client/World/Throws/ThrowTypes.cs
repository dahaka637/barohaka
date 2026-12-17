using Microsoft.Xna.Framework;
using FarseerPhysics.Dynamics;

namespace Barohaka.Client.World.Throws;

/// <summary>Why a predicted throw ends.</summary>
internal enum ThrowEnd : byte
{
    /// <summary>The fuse burnt out: the item bursts at the last point.</summary>
    Fuse,

    /// <summary>The item came to rest at the last point (a fused one bursts there later).</summary>
    Rest,

    /// <summary>The item left the thrower's submarine (out through a breach or hatch, or into another): not followed further.</summary>
    Away,

    /// <summary>The prediction's time or buffer ran out first.</summary>
    Horizon,
}

/// <summary>A predicted throw: the points written, why and when it ends (seconds after the release).</summary>
internal readonly record struct ThrowResult(int Count, ThrowEnd End, float Seconds);

/// <summary>Where a thrown item is, for the water and for which space it flies in.</summary>
internal enum Place : byte
{
    /// <summary>Inside a room of the thrower's submarine.</summary>
    Room,

    /// <summary>
    /// Out of every room: in the open water, or for a moment between two rooms (a doorway's depth), which the game also
    /// counts as water (full drag and buoyancy, no splash).
    /// </summary>
    Water,

    /// <summary>Out of the thrower's space (past its submarine's borders, or into another's room): not followed further.</summary>
    Away,
}

/// <summary>The rooms around a throw, in the thrower's physics space (sim units).</summary>
internal interface IThrowSurroundings
{
    /// <summary>Where a point is; in a room, also the room's water line (its floor when dry).</summary>
    Place Locate(Vector2 position, out float waterLine);
}

/// <summary>The thrown item: its body (copied, never touched) and what the game adds to it each tick in the water.</summary>
/// <param name="Body">The item's own physics body.</param>
/// <param name="Density">The body's density (<c>PhysicsBody.Density</c>): buoyancy and drag scale with mass over it.</param>
/// <param name="WaterDrag">The item's own water drag coefficient, once it has landed (in flight it is the throw's).</param>
/// <param name="Height">The item's height, sim units: how deep it must sink to be all under water.</param>
/// <param name="LocalFront">Its body's front (<c>PhysicsBody.GetLocalFront</c>), where the water drag acts.</param>
internal readonly record struct ThrownItem(Body Body, float Density, float WaterDrag, float Height, Vector2 LocalFront);

/// <summary>Writes the points, their times and strike marks without passing the buffers' end.</summary>
internal ref struct ThrowWriter(Span<Vector2> points, Span<float> times, Span<bool> strikes)
{
    private readonly Span<Vector2> points = points;
    private readonly Span<float> times = times;
    private readonly Span<bool> strikes = strikes;

    public int Count { get; private set; }

    public readonly bool Full => Count >= points.Length;

    public readonly Vector2 Last => points[Count - 1];

    public void Add(Vector2 point, float time, bool strike)
    {
        if (Full)
        {
            return;
        }
        points[Count] = point;
        times[Count] = time;
        strikes[Count] = strike;
        Count++;
    }
}
