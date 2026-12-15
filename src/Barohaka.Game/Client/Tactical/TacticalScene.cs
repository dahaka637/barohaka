using Barohaka.Aim;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace Barohaka.Tactical;

/// <summary>Kind of a tactical contact.</summary>
internal enum ContactKind : byte { Creature, Human }

/// <summary>A character on the tactical picture, world display units.</summary>
internal readonly record struct Contact(Vector2 Position, float Extent, Relation Relation, ContactKind Kind, bool IsSelf);

/// <summary>What a hull is: a ship, a wreck, or a station (outpost, beacon, ruin).</summary>
internal enum SubmarineKind : byte { Ship, Wreck, Station }

/// <summary>A submarine outline, closed polygon in world display units, stored in <see cref="TacticalScene.OutlinePoints"/>.</summary>
internal readonly record struct Outline(int Start, int Count, Relation Relation, bool IsOwn, Vector2 Center, string Name, Vector2 Min, Vector2 Max, SubmarineKind Kind);

/// <summary>A room of a nearby submarine: rectangle and water level.</summary>
internal readonly record struct Room(Vector2 Min, Vector2 Max, float WaterFraction, bool OnFire, bool IsCurrent);

/// <summary>An opening in a wall of the player's side: to the sea (outer) or between rooms. Open: 0–1.</summary>
internal readonly record struct Breach(Vector2 Min, Vector2 Max, float Open, bool Outer);

/// <summary>A damaged wall section of the player's side; Fraction is damage over the wall's health, 0–1.</summary>
internal readonly record struct WallDamage(Vector2 Min, Vector2 Max, float Fraction);

/// <summary>State of a door, as the status monitor shows it.</summary>
internal enum DoorState : byte { Closed, Open, Broken }

/// <summary>A door of the player's side: the opening it closes.</summary>
internal readonly record struct DoorMark(Vector2 Min, Vector2 Max, DoorState State);

/// <summary>A mission objective position.</summary>
/// <summary>A mission objective on the map; <see cref="Exact"/> for an item the visor located itself (not the mission's label).</summary>
internal readonly record struct Objective(Vector2 Position, string Label, bool Exact = false, Color Tint = default);

/// <summary>What an environmental zone is, from the level object that carries it.</summary>
internal enum HazardKind : byte { Current, Web, Vent, Spores, Damage, Gas }

/// <summary>An environmental zone: its kind, reach, push (currents, vents, webs) and whether it is acting now.</summary>
internal readonly record struct HazardZone(Vector2 Position, float Radius, bool Damaging, Vector2 Force, bool Active, HazardKind Kind);

/// <summary>
/// One snapshot of what the tactical displays show, rebuilt a few times per second from the game's lists into reused
/// buffers. Readers draw from it every frame; nothing here is computed per frame.
/// </summary>
internal sealed class TacticalScene
{
    /// <summary>Rebuild interval, seconds.</summary>
    public const double RefreshSeconds = 0.1;

    /// <summary>Contacts farther than this from the focus are skipped, display units (1.2 km).</summary>
    public const float MaxContactDistance = 120000f;

    /// <summary>Rooms are collected only within this distance of the focus, display units.</summary>
    public const float RoomDistance = 8000f;

    private readonly List<Contact> contacts = [];
    private readonly List<Outline> outlines = [];
    private readonly List<Vector2> outlinePoints = [];
    private readonly List<Room> rooms = [];
    private readonly List<Objective> objectives = [];
    private readonly List<Breach> breaches = [];
    private readonly List<WallDamage> wallDamage = [];
    private readonly List<DoorMark> doors = [];
    private readonly List<HazardZone> hazards = [];
    private readonly List<(LevelTrigger Trigger, bool Damaging, HazardKind Kind)> levelTriggers = [];
    private Level? triggersFor;
    // Optional: without it hazards fall back to status effects only; a renamed field must not take the map down.
    private static readonly Func<object, System.Collections.ICollection>? TriggerAttacks = BindAttacks();

    private static Func<object, System.Collections.ICollection>? BindAttacks()
    {
        try
        {
            return HarmonyLib.AccessTools.Field(typeof(LevelTrigger), "attacks") is { } field
                ? Compatibility.Accessors.Field<System.Collections.ICollection>(field)
                : null;
        }
        catch (MissingFieldException)
        {
            return null;
        }
    }
    private double nextRefresh;

    public IReadOnlyList<Contact> Contacts => contacts;
    public IReadOnlyList<Outline> Outlines => outlines;
    public IReadOnlyList<Vector2> OutlinePoints => outlinePoints;
    public IReadOnlyList<Room> Rooms => rooms;
    public IReadOnlyList<Objective> Objectives => objectives;

    /// <summary>Items the visor located for the missions (where they lie or who holds them); set by the intel module.</summary>
    public List<(Entity Anchor, string Label, Color Tint)> MarkedItems { get; } = [];

    /// <summary>Where dead humans lie (their bodies, while the game keeps them).</summary>
    public IReadOnlyList<Vector2> Corpses => corpses;

    private readonly List<Vector2> corpses = [];
    public IReadOnlyList<Breach> Breaches => breaches;
    public IReadOnlyList<WallDamage> WallDamage => wallDamage;
    public IReadOnlyList<DoorMark> Doors => doors;
    public IReadOnlyList<HazardZone> Hazards => hazards;

    /// <summary>Whether the private trigger member bound (the game tests require it).</summary>
    public static bool Verify() => TriggerAttacks is not null;
    public TerrainIndex Terrain { get; } = new();

    /// <summary>Rounds in flight and instant rays, sampled every tick by the map and the sonar.</summary>
    private readonly Hostility hostility;

    public TacticalScene(Hostility hostility)
    {
        this.hostility = hostility;
        Tracks = new RoundTracks(hostility);
    }

    public RoundTracks Tracks { get; }

    /// <summary>The point the snapshot was centred on.</summary>
    public Vector2 Focus { get; private set; }

    public void Invalidate() => nextRefresh = 0;

    /// <summary>Forgets everything tied to the previous level, so it can be collected.</summary>
    public void Reset()
    {
        nextRefresh = 0;
        contacts.Clear();
        outlines.Clear();
        outlinePoints.Clear();
        rooms.Clear();
        objectives.Clear();
        breaches.Clear();
        wallDamage.Clear();
        doors.Clear();
        hazards.Clear();
        levelTriggers.Clear();
        triggersFor = null;
        Tracks.Clear();
        Terrain.EnsureFor(null);
    }

    public void Refresh(Character me, Vector2 focus, double now)
    {
        Terrain.EnsureFor(Level.Loaded);
        if (now < nextRefresh)
        {
            return;
        }
        nextRefresh = now + RefreshSeconds;
        Focus = focus;
        CollectSubmarines(me, now);
        CollectCharacters(me, focus);
        CollectRooms(me, focus);
        CollectDamage(me, focus);
        CollectObjectives();
        CollectHazards(focus);
        Terrain.RefreshDynamic();
    }

    private void CollectHazards(Vector2 focus)
    {
        hazards.Clear();
        Level? level = Level.Loaded;
        if (level?.LevelObjectManager is not { } objects)
        {
            return;
        }
        if (triggersFor != level)
        {
            // Walking every level object is a few milliseconds; the relevant triggers are found once per level.
            triggersFor = level;
            levelTriggers.Clear();
            foreach (LevelObject levelObject in objects.GetAllObjects())
            {
                if (levelObject.Triggers is null)
                {
                    continue;
                }
                foreach (LevelTrigger trigger in levelObject.Triggers)
                {
                    bool damaging = (TriggerAttacks?.Invoke(trigger).Count ?? 0) > 0 || trigger.StatusEffects.Any();
                    bool infects = !trigger.InfectIdentifier.IsEmpty;
                    if (damaging || infects || trigger.Force.LengthSquared() > 1e-4f)
                    {
                        levelTriggers.Add((trigger, damaging || infects, KindOf(levelObject.Prefab.Identifier.Value, damaging, infects)));
                    }
                }
            }
        }
        foreach (var (trigger, damaging, kind) in levelTriggers)
        {
            if (Vector2.DistanceSquared(trigger.WorldPosition, focus) <= MaxContactDistance * MaxContactDistance)
            {
                hazards.Add(new HazardZone(trigger.WorldPosition, trigger.ColliderRadius, damaging, trigger.Force, trigger.IsTriggered, kind));
            }
        }
    }

    /// <summary>
    /// A zone's kind from its level object (vanilla: web1–7, lavavent, blacksmoker, watercurrent*, ballastfloraspores, the
    /// caves' gas vents rockcavevents and forestcavevents, which drain a diving suit's oxygen) and
    /// what its trigger does, so modded objects fall into the nearest kind.
    /// </summary>
    private static HazardKind KindOf(string identifier, bool damaging, bool infects)
    {
        if (identifier.Contains("web", StringComparison.OrdinalIgnoreCase))
        {
            return HazardKind.Web;
        }
        if (identifier.Contains("cavevent", StringComparison.OrdinalIgnoreCase) || identifier.Contains("gas", StringComparison.OrdinalIgnoreCase))
        {
            return HazardKind.Gas;
        }
        if (identifier.Contains("vent", StringComparison.OrdinalIgnoreCase) || identifier.Contains("smoker", StringComparison.OrdinalIgnoreCase)
            || identifier.Contains("lava", StringComparison.OrdinalIgnoreCase))
        {
            return HazardKind.Vent;
        }
        if (infects || identifier.Contains("spore", StringComparison.OrdinalIgnoreCase))
        {
            return HazardKind.Spores;
        }
        return damaging ? HazardKind.Damage : HazardKind.Current;
    }

    private void CollectSubmarines(Character me, double now)
    {
        outlines.Clear();
        outlinePoints.Clear();
        foreach (Submarine sub in Submarine.Loaded)
        {
            List<Vector2>? hull = sub.HullVertices;
            if (hull is null || hull.Count < 3 || Vector2.DistanceSquared(sub.WorldPosition, Focus) > MaxContactDistance * MaxContactDistance)
            {
                continue;
            }
            bool own = sub == me.Submarine || me.Submarine is not null && me.Submarine.DockedTo.Contains(sub) && sub.Info.IsPlayer;
            int start = outlinePoints.Count;
            // Submarine.DrawPosition lives in the game's hidden sub space; WorldPosition is where it is drawn.
            Vector2 origin = sub.WorldPosition;
            Vector2 min = new(float.MaxValue), max = new(float.MinValue);
            foreach (Vector2 vertex in hull)
            {
                Vector2 point = origin + vertex * 100f;
                outlinePoints.Add(point);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            Relation relation = own ? Relation.Friendly : hostility.Of(me, sub, now);
            SubmarineKind kind = sub.Info.Type switch
            {
                SubmarineType.Wreck => SubmarineKind.Wreck,
                SubmarineType.Outpost or SubmarineType.OutpostModule or SubmarineType.BeaconStation or SubmarineType.Ruin => SubmarineKind.Station,
                _ => SubmarineKind.Ship,
            };
            outlines.Add(new Outline(start, hull.Count, relation, own, origin, sub.Info.DisplayName.Value, min, max, kind));
        }
    }

    private void CollectCharacters(Character me, Vector2 focus)
    {
        contacts.Clear();
        corpses.Clear();
        foreach (Character character in Character.CharacterList)
        {
            if (character.IsDead && character.IsHuman && !character.Removed
                && Vector2.DistanceSquared(character.WorldPosition, focus) <= MaxContactDistance * MaxContactDistance)
            {
                corpses.Add(character.DrawPosition);
            }
            if (character.IsDead || character.Removed || !character.Enabled && character != me
                || Vector2.DistanceSquared(character.WorldPosition, focus) > MaxContactDistance * MaxContactDistance
                || character.Params.HideInSonar && character != me)
            {
                continue;
            }
            Relation relation = character == me ? Relation.Friendly : hostility.Of(me, character);
            if (relation == Relation.Friendly && character != me && !character.IsHuman)
            {
                relation = Relation.Neutral; // pets and passive creatures read as neutral, not crew
            }
            float extent = 40f;
            Limb? main = character.AnimController.MainLimb;
            if (main?.body is not null)
            {
                extent = MathF.Max(main.body.GetMaxExtent() * 100f, 25f);
                foreach (Limb limb in character.AnimController.Limbs)
                {
                    if (!limb.IsSevered)
                    {
                        extent = MathF.Max(extent, Vector2.Distance(limb.WorldPosition, main.WorldPosition));
                    }
                }
            }
            contacts.Add(new Contact(character.DrawPosition, extent, relation, character.IsHuman ? ContactKind.Human : ContactKind.Creature, character == me));
        }
    }

    private void CollectRooms(Character me, Vector2 focus)
    {
        rooms.Clear();
        Hull? current = me.CurrentHull;
        foreach (Hull hull in Hull.HullList)
        {
            Rectangle rect = hull.WorldRect;
            Vector2 center = new(rect.Center.X, rect.Y - rect.Height / 2f);
            if (Vector2.DistanceSquared(center, focus) > RoomDistance * RoomDistance || hull.Submarine is null || hull.Submarine.Info.IsOutpost && hull.Submarine != me.Submarine)
            {
                continue;
            }
            Vector2 min = new(rect.X, rect.Y - rect.Height);
            Vector2 max = new(rect.X + rect.Width, rect.Y);
            rooms.Add(new Room(min, max, Math.Clamp(hull.WaterPercentage / 100f, 0f, 1f), hull.FireSources.Count > 0, hull == current));
        }
    }

    /// <summary>Whether <paramref name="sub"/> is the player's own side (their submarine, or one of their team).</summary>
    private static bool OwnSide(Character me, Submarine sub) =>
        sub == me.Submarine || sub.TeamID == me.TeamID && sub.TeamID != CharacterTeamType.None;

    private static (Vector2 Min, Vector2 Max) Bounds(Rectangle rect) =>
        (new Vector2(rect.X, rect.Y - rect.Height), new Vector2(rect.X + rect.Width, rect.Y));

    /// <summary>
    /// What a mechanic looks for on the status monitor, for the player's side only: openings in walls (to the sea or
    /// between rooms), damaged wall sections and the doors with their state.
    /// </summary>
    private void CollectDamage(Character me, Vector2 focus)
    {
        breaches.Clear();
        wallDamage.Clear();
        doors.Clear();
        float reach = RoomDistance * RoomDistance;
        foreach (Gap gap in Gap.GapList)
        {
            if (gap.Submarine is not { } sub || !OwnSide(me, sub))
            {
                continue;
            }
            var (min, max) = Bounds(gap.WorldRect);
            if (Vector2.DistanceSquared((min + max) / 2f, focus) > reach)
            {
                continue;
            }
            if (gap.ConnectedDoor is { } door)
            {
                doors.Add(new DoorMark(min, max, door.IsBroken ? DoorState.Broken : door.IsOpen ? DoorState.Open : DoorState.Closed));
            }
            else if (gap.Open > 0.01f)
            {
                breaches.Add(new Breach(min, max, gap.Open, !gap.IsRoomToRoom));
            }
        }
        foreach (Structure wall in Structure.WallList)
        {
            if (wall.Submarine is not { } sub || !OwnSide(me, sub) || !wall.HasBody || wall.IsPlatform || wall.MaxHealth <= 0f)
            {
                continue;
            }
            for (int i = 0; i < wall.SectionCount; i++)
            {
                WallSection section = wall.Sections[i];
                if (section.damage <= wall.MaxHealth * 0.01f)
                {
                    continue;
                }
                var (min, max) = Bounds(section.WorldRect);
                if (Vector2.DistanceSquared((min + max) / 2f, focus) <= reach)
                {
                    wallDamage.Add(new WallDamage(min, max, Math.Clamp(section.damage / wall.MaxHealth, 0f, 1f)));
                }
            }
        }
    }

    private void CollectObjectives()
    {
        objectives.Clear();
        if (GameMain.GameSession?.Missions is not { } missions)
        {
            return;
        }
        foreach (Mission mission in missions)
        {
            if (mission.Completed || mission.Failed)
            {
                continue;
            }
            foreach (var (label, position) in mission.SonarLabels)
            {
                objectives.Add(new Objective(position, label.Value));
            }
        }
        foreach (var (anchor, label, tint) in MarkedItems)
        {
            if (!anchor.Removed)
            {
                objectives.Add(new Objective(anchor.WorldPosition, label, Exact: true, Tint: tint));
            }
        }
    }
}
