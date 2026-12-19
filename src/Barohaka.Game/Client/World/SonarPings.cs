using System.Runtime.InteropServices;
using Barohaka.Client.Platform.Bindings;
using Barohaka.Core.World;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.World;

/// <summary>Water a ping reaches inside a submarine: the room and the height in its submarine's frame above which its water is hit.</summary>
internal readonly record struct ExposedWater(Hull Room, float From);

/// <summary>
/// Sonar pings, which the Real Sonar mod sends as an explosion from the sonar's item as wide as its range
/// (<see cref="SonarPingRules"/>): where, how far (the sonar's range, as the mod hurts), its direction when directional,
/// and the rooms whose water it reached, read once as it goes off: each group of rooms joined by open passages, through
/// its breaches to the sea. The last few kept until they faded.
/// </summary>
internal sealed class SonarPings
{
    /// <summary>Pings kept at once: enough for the own sonar, a few hostile ones and a beacon pinging together.</summary>
    public const int MaxPings = 8;

    public sealed class Ping
    {
        public Vector2 At;
        public float Range;
        public double Time = double.NegativeInfinity;

        /// <summary>A directional ping's direction in the world (unit), and the pinging submarine's centre its cone is measured from; null all around.</summary>
        public Vector2? Direction;
        public Vector2 Apex;
        public readonly List<ExposedWater> Water = [];

        public float Age(double now) => (float)(now - Time);

        /// <summary>Its wave or a glow still shows.</summary>
        public bool Shown(double now) => Age(now) is var age && age >= 0f && age <= SonarPingRules.WaveSeconds + SonarPingRules.GlowSeconds;

        /// <summary>The ping's weight toward a point in the world: 1 all around, a directional one's cone 1, the rest 0.4.</summary>
        public float Toward(Vector2 point)
        {
            if (Direction is not { } direction)
            {
                return 1f;
            }
            Vector2 offset = point - Apex;
            return SonarPingRules.Cone(new System.Numerics.Vector2(offset.X, offset.Y), new System.Numerics.Vector2(direction.X, direction.Y)) / SonarPingRules.InCone;
        }
    }

    private readonly Ping[] pings = Enumerable.Range(0, MaxPings).Select(_ => new Ping()).ToArray();
    private readonly List<Hull> walk = [];
    private readonly List<SeaOpening> openings = [];
    private int next;

    public ReadOnlySpan<Ping> All => pings;

    public void Clear()
    {
        foreach (Ping ping in pings)
        {
            ping.Time = double.NegativeInfinity;
            ping.Water.Clear();
        }
    }

    /// <summary>
    /// Whether an explosion is Real Sonar's ping: it carries one of the mod's active sonar afflictions (activesonar, and
    /// its shuttle and beacon kinds). A sonar's item sets off other explosions too (the sparks of a failed repair or
    /// rewiring), which are not pings.
    /// </summary>
    public static bool IsPing(Explosion explosion)
    {
        foreach (Affliction affliction in explosion.Attack?.Afflictions.Keys ?? Enumerable.Empty<Affliction>())
        {
            if (affliction.Identifier.Value.StartsWith("activesonar", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A ping went off from <paramref name="sonar"/> at <paramref name="at"/>; <paramref name="blast"/> is its explosion's reach, used when the sonar's range cannot be read.</summary>
    public void Add(ItemComponent sonar, Vector2 at, float blast, double now)
    {
        Ping ping = pings[next];
        next = (next + 1) % MaxPings;
        (ping.At, ping.Range, ping.Time) = (at, SonarBindings.RangeOf(sonar) is > 0f and var range ? range : blast, now);
        (ping.Direction, ping.Apex) = (SonarBindings.PingDirection(sonar), sonar.Item.Submarine?.WorldPosition ?? at);
        ping.Water.Clear();
        foreach (Hull room in Hull.HullList)
        {
            float floor = room.Rect.Y - room.Rect.Height;
            if (!room.Removed && SonarPingRules.Swims(room.Surface - floor, room.Rect.Height) && Reaches(ping, room)
                && HitAbove(room) is { } above && room.Surface > MathF.Max(floor, above))
            {
                ping.Water.Add(new ExposedWater(room, MathF.Max(floor, above)));
            }
        }
    }

    /// <summary>
    /// The height above which a swimmer in <paramref name="room"/> is hit (null: not at all), as Real Sonar walks from its
    /// room through open passages (the game's own order: that room first), counting the flooded rooms as it goes.
    /// </summary>
    private float? HitAbove(Hull room)
    {
        walk.Clear();
        walk.AddRange(room.GetConnectedHulls(includingThis: true, searchDepth: 100, ignoreClosedGaps: true)); // the game's own set, reused: copied
        openings.Clear();
        int flooded = 0;
        for (int i = 0; i < walk.Count; i++)
        {
            Hull hull = walk[i];
            flooded += hull.WaterPercentage >= 50f ? 1 : 0;
            bool enough = SonarPingRules.FloodedSoFar(flooded, i + 1);
            foreach (Gap gap in hull.ConnectedGaps)
            {
                if (!gap.IsRoomToRoom)
                {
                    openings.Add(new SeaOpening(gap.Rect.Y - gap.Size, gap.Open, hull.Surface, enough));
                }
            }
        }
        return SonarPingRules.HitAbove(CollectionsMarshal.AsSpan(openings));
    }

    /// <summary>The exposed water's rectangle in the world now (its surface as it is), display units, Y up.</summary>
    public static (Vector2 Min, Vector2 Max) Band(in ExposedWater water)
    {
        Rectangle local = water.Room.Rect, world = water.Room.WorldRect;
        float lift = world.Y - local.Y;
        return (new Vector2(world.X, water.From + lift), new Vector2(world.Right, MathF.Max(water.From, water.Room.Surface) + lift));
    }

    /// <summary>How bright the water glows now, 0 to 1 (<see cref="SonarPingRules.Glow"/>, a directional ping's cone counted); none for a room gone.</summary>
    public static float Glow(Ping ping, in ExposedWater water, double now) => water.Room.Removed ? 0f
        : SonarPingRules.Glow(Vector2.Distance(water.Room.WorldPosition, ping.At), ping.Range, ping.Age(now)) * ping.Toward(water.Room.WorldPosition);

    private static bool Reaches(Ping ping, Hull hull)
    {
        Rectangle r = hull.WorldRect;
        var nearest = new Vector2(Math.Clamp(ping.At.X, r.X, r.Right), Math.Clamp(ping.At.Y, r.Y - r.Height, r.Y));
        return Vector2.DistanceSquared(nearest, ping.At) < ping.Range * ping.Range;
    }
}
