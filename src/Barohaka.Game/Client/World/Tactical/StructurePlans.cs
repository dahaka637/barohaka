using Barohaka.Core.World;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.World.Tactical;

/// <summary>What a solid structure is to the maps: a wall, a platform one walks on, or stairs.</summary>
internal enum WallKind : byte { Wall, Platform, Stairs }

/// <summary>
/// A structure's solid part, as the game's collider (Structure's editor outline: its rectangle, or the prefab's body size,
/// moved by the body offset and turned by the body rotation): its centre relative to the submarine's position, its size
/// in display units and its turn, clockwise on screen.
/// </summary>
internal readonly record struct WallPart(Structure Wall, Vector2 Offset, Vector2 Size, float Rotation, WallKind Kind);

/// <summary>One submarine's floor plan: walls, rooms and doors, with the bounds of it all relative to the submarine.</summary>
internal sealed class SubmarinePlan(Submarine sub)
{
    public Submarine Sub { get; } = sub;
    public List<WallPart> Walls { get; } = [];
    public List<Hull> Rooms { get; } = [];
    public List<Door> Doors { get; } = [];

    /// <summary>Bounds of the plan relative to the submarine's position, display units (Y up).</summary>
    public Vector2 Min { get; set; } = new(float.MaxValue);
    public Vector2 Max { get; set; } = new(float.MinValue);

    public void Include(Vector2 min, Vector2 max)
    {
        Min = Vector2.Min(Min, min);
        Max = Vector2.Max(Max, max);
    }
}

/// <summary>
/// The floor plans of the loaded submarines (the player's, outposts, wrecks, ruins, beacons, other ships). Walls, rooms and
/// doors do not move within their submarine, so the plans are built once per level (and again when submarines are
/// loaded or removed) in each submarine's own frame; the maps place them where the submarine is in the frame being drawn.
/// </summary>
internal sealed class StructurePlans
{
    private readonly Dictionary<Submarine, SubmarinePlan> plans = [];
    private Level? builtFor;
    private int builtSubmarines = -1;

    public bool TryGet(Submarine sub, out SubmarinePlan plan) => plans.TryGetValue(sub, out plan!);

    public void Clear()
    {
        plans.Clear();
        builtFor = null;
        builtSubmarines = -1;
    }

    /// <summary>Rebuilds the plans when the level or the set of loaded submarines changed.</summary>
    public void EnsureFor(Level? level)
    {
        if (level == builtFor && Submarine.Loaded.Count == builtSubmarines && !AnyRemoved())
        {
            return;
        }
        Clear();
        builtFor = level;
        builtSubmarines = Submarine.Loaded.Count;
        foreach (Structure wall in Structure.WallList)
        {
            if (wall.Submarine is not { } sub || wall.Removed || !wall.HasBody || wall.IsHidden)
            {
                continue;
            }
            WallPart part = PartOf(wall);
            float reach = MathF.Max(part.Size.X, part.Size.Y) / 2f;
            SubmarinePlan plan = PlanOf(sub);
            plan.Walls.Add(part);
            plan.Include(part.Offset - new Vector2(reach), part.Offset + new Vector2(reach));
        }
        foreach (Hull hull in Hull.HullList)
        {
            if (hull.Submarine is not { } sub || hull.Removed || hull.IsHidden)
            {
                continue;
            }
            SubmarinePlan plan = PlanOf(sub);
            plan.Rooms.Add(hull);
            Rectangle rect = hull.Rect;
            plan.Include(new Vector2(rect.X, rect.Y - rect.Height), new Vector2(rect.Right, rect.Y));
        }
        foreach (Door door in Door.DoorList)
        {
            if (door.Item.Submarine is { } sub && !door.Item.Removed && !door.Item.HiddenInGame)
            {
                PlanOf(sub).Doors.Add(door);
            }
        }
    }

    /// <summary>Whether a door is one a player sees and passes as a door (<see cref="DoorRules"/>).</summary>
    public static bool IsPassable(Door door) =>
        DoorRules.Passable(door.Item.Prefab.ShowInStatusMonitor, door.Item.IsHidden, door.Item.NonInteractable, door.Stuck);

    private bool AnyRemoved()
    {
        foreach (SubmarinePlan plan in plans.Values)
        {
            if (plan.Sub.Removed)
            {
                return true;
            }
        }
        return false;
    }

    private SubmarinePlan PlanOf(Submarine sub)
    {
        if (!plans.TryGetValue(sub, out SubmarinePlan? plan))
        {
            plan = new SubmarinePlan(sub);
            plans.Add(sub, plan);
        }
        return plan;
    }

    private static WallPart PartOf(Structure wall)
    {
        Rectangle rect = wall.Rect;
        Vector2 size = new(wall.BodyWidth > 0f ? wall.BodyWidth : rect.Width, wall.BodyHeight > 0f ? wall.BodyHeight : rect.Height);
        WallKind kind = wall.StairDirection != Direction.None ? WallKind.Stairs : wall.IsPlatform ? WallKind.Platform : WallKind.Wall;
        return new WallPart(wall, wall.Position + wall.BodyOffset * wall.Scale, size, wall.BodyRotation, kind);
    }
}
