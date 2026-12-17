using Barohaka.Client.Platform;
using Barohaka.Core.Relations;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.World.Tactical;

/// <summary>Kind of a tactical contact.</summary>
internal enum ContactKind : byte { Creature, Human }

/// <summary>A character on the tactical picture, world display units; the renderer reads <see cref="Who"/> live, so a mark keeps up with its submarine.</summary>
internal readonly record struct Contact(Vector2 Position, float Extent, Relation Relation, ContactKind Kind, bool IsSelf, Character Who);

/// <summary>What a hull is: a ship, a wreck, or a station (outpost, beacon, ruin).</summary>
internal enum SubmarineKind : byte { Ship, Wreck, Station }

/// <summary>A submarine's outline: a closed polygon in <see cref="TacticalScene.OutlinePoints"/> relative to its position (display units), drawn where <see cref="Sub"/> is.</summary>
internal readonly record struct Outline(int Start, int Count, Relation Relation, bool IsOwn, Vector2 Center, string Name, Vector2 Min, Vector2 Max, SubmarineKind Kind, Submarine Sub);

/// <summary>A hole a wall's damage opened on the player's side, to the sea (outer) or between rooms; open 0-1; relative to <see cref="Sub"/>.</summary>
internal readonly record struct Breach(Vector2 Min, Vector2 Max, float Open, bool Outer, Submarine Sub);

/// <summary>A damaged wall section of the player's side, damage over the wall's health 0-1, relative to <see cref="Sub"/>.</summary>
internal readonly record struct WallDamage(Vector2 Min, Vector2 Max, float Fraction, Submarine Sub);

/// <summary>A mission objective on the map; <see cref="Exact"/> for an item the visor located itself.</summary>
internal readonly record struct Objective(Vector2 Position, string Label, bool Exact = false, Color Tint = default);

/// <summary>
/// One snapshot of what the maps and the sonar show, rebuilt ten times a second at most from the game's lists into reused
/// buffers, around the reader's focus: submarines with their outlines, the characters and the dead, the player's side's
/// damage, the missions' objectives and what the visor located. The terrain and the floor plans are indexed once per
/// level; the rounds, the zones and the intelligence come from the shared readers.
/// </summary>
internal sealed class TacticalScene(ClientContext context)
{
    public const double RefreshSeconds = 0.1;

    /// <summary>Contacts farther than this from the focus are skipped, display units (1.2 km); damage within <see cref="RoomDistance"/>.</summary>
    public const float MaxContactDistance = 120000f, RoomDistance = 8000f;

    private readonly List<Contact> contacts = [];
    private readonly List<Outline> outlines = [];
    private readonly List<Vector2> outlinePoints = [];
    private readonly List<Objective> objectives = [];
    private readonly List<Breach> breaches = [];
    private readonly List<WallDamage> wallDamage = [];
    private readonly List<Vector2> corpses = [];
    private readonly Dictionary<Submarine, (string Label, double At)> labels = [];
    private double now;
    private double nextRefresh;

    public List<Contact> Contacts => contacts;
    public List<Outline> Outlines => outlines;
    public List<Vector2> OutlinePoints => outlinePoints;
    public List<Objective> Objectives => objectives;
    public List<Vector2> Corpses => corpses;
    public List<Breach> Breaches => breaches;
    public List<WallDamage> WallDamage => wallDamage;
    public StructurePlans Structures { get; } = new();
    public TerrainIndex Terrain { get; } = new();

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
        objectives.Clear();
        breaches.Clear();
        wallDamage.Clear();
        corpses.Clear();
        labels.Clear();
        Structures.Clear();
        Terrain.EnsureFor(null);
    }

    public void Refresh(Character me, Vector2 focus, double now)
    {
        Terrain.EnsureFor(Level.Loaded);
        Structures.EnsureFor(Level.Loaded);
        context.Hazards.Refresh(now);
        if (now < nextRefresh)
        {
            return;
        }
        nextRefresh = now + RefreshSeconds;
        this.now = now;
        Focus = focus;
        CollectSubmarines(me);
        CollectCharacters(me, focus);
        CollectDamage(me, focus);
        CollectObjectives();
        Terrain.RefreshDynamic();
    }

    private void CollectSubmarines(Character me)
    {
        outlines.Clear();
        outlinePoints.Clear();
        foreach (Submarine sub in context.Frame.Submarines)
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
                Vector2 local = vertex * 100f;
                outlinePoints.Add(local);
                (min, max) = (Vector2.Min(min, origin + local), Vector2.Max(max, origin + local));
            }
            Relation relation = own ? Relation.Friendly : context.Relations.Of(sub).Relation;
            SubmarineKind kind = sub.Info.Type switch
            {
                SubmarineType.Wreck => SubmarineKind.Wreck,
                SubmarineType.Outpost or SubmarineType.OutpostModule or SubmarineType.BeaconStation or SubmarineType.Ruin => SubmarineKind.Station,
                _ => SubmarineKind.Ship,
            };
            outlines.Add(new Outline(start, hull.Count, relation, own, origin, LabelOf(sub), min, max, kind, sub));
        }
    }

    /// <summary>
    /// The submarine's name, and its mission's when it is an encounter's (the game's own name for it); written again every
    /// few seconds, as a mission may take a submarine (or one docks to it) after it was first seen.
    /// </summary>
    private string LabelOf(Submarine sub)
    {
        if (labels.TryGetValue(sub, out var known) && now - known.At < 5.0)
        {
            return known.Label;
        }
        string name = sub.Info?.DisplayName.Value ?? "";
        foreach (Mission mission in GameMain.GameSession?.Missions ?? [])
        {
            if (mission is SubmarineEncounterMission { MissionSub: { } own } encounter && (own == sub || own.DockedTo.Contains(sub)))
            {
                name = $"{name} · {encounter.Name.Value}";
                break;
            }
        }
        labels[sub] = (name, now);
        return name;
    }

    private void CollectCharacters(Character me, Vector2 focus)
    {
        contacts.Clear();
        corpses.Clear();
        foreach (Character character in context.Frame.Characters)
        {
            bool near = Vector2.DistanceSquared(character.WorldPosition, focus) <= MaxContactDistance * MaxContactDistance;
            if (character.IsDead && character.IsHuman && !character.Removed && near)
            {
                corpses.Add(character.DrawPosition);
            }
            if (character.IsDead || character.Removed || !character.Enabled && character != me || !near || character.Params.HideInSonar && character != me)
            {
                continue;
            }
            Relation relation = character == me ? Relation.Friendly : context.Relations.Of(character).Relation;
            if (relation == Relation.Friendly && character != me && !character.IsHuman)
            {
                relation = Relation.Neutral; // pets and passive creatures read as neutral, not crew
            }
            float extent = 40f;
            if (character.AnimController.MainLimb is { body: not null } main)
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
            contacts.Add(new Contact(character.DrawPosition, extent, relation, character.IsHuman ? ContactKind.Human : ContactKind.Creature, character == me, character));
        }
    }

    /// <summary>
    /// What a mechanic looks for on the status monitor, for the player's side only: openings damage made in walls (a gap the
    /// builder placed, a passage or a doorway, is open by design) and damaged wall sections.
    /// </summary>
    private void CollectDamage(Character me, Vector2 focus)
    {
        breaches.Clear();
        wallDamage.Clear();
        float reach = RoomDistance * RoomDistance;
        foreach (Gap gap in Gap.GapList)
        {
            if (gap.Submarine is not { } sub || !OwnSide(me, sub) || gap.ConnectedWall is null || gap.ConnectedDoor is not null || gap.Open <= 0.01f)
            {
                continue;
            }
            var (min, max) = Bounds(gap.Rect);
            if (Vector2.DistanceSquared(sub.DrawPosition + (min + max) / 2f, focus) <= reach)
            {
                breaches.Add(new Breach(min, max, gap.Open, !gap.IsRoomToRoom, sub));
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
                var (min, max) = Bounds(section.rect);
                if (Vector2.DistanceSquared(sub.DrawPosition + (min + max) / 2f, focus) <= reach)
                {
                    wallDamage.Add(new WallDamage(min, max, Math.Clamp(section.damage / wall.MaxHealth, 0f, 1f), sub));
                }
            }
        }
    }

    private void CollectObjectives()
    {
        objectives.Clear();
        foreach (Mission mission in GameMain.GameSession?.Missions ?? [])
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
        foreach (var (anchor, label, tint) in context.Intel.Marked)
        {
            if (!anchor.Removed)
            {
                objectives.Add(new Objective(anchor.WorldPosition, label, Exact: true, Tint: tint));
            }
        }
    }

    /// <summary>The player's own side: their submarine, or one of their team.</summary>
    private static bool OwnSide(Character me, Submarine sub) => sub == me.Submarine || sub.TeamID == me.TeamID && sub.TeamID != CharacterTeamType.None;

    private static (Vector2 Min, Vector2 Max) Bounds(Rectangle rect) => (new Vector2(rect.X, rect.Y - rect.Height), new Vector2(rect.X + rect.Width, rect.Y));
}
