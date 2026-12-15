using System.Collections;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using FieldInfo = System.Reflection.FieldInfo;
using MemberInfo = System.Reflection.MemberInfo;
using PropertyInfo = System.Reflection.PropertyInfo;

namespace Barohaka.Intel;

/// <summary>What a mission wants done with a target.</summary>
internal enum TargetKind
{
    /// <summary>An item to bring back (salvage, a logbook, lost cargo).</summary>
    Fetch,

    /// <summary>A mineral of a mining mission still to be collected.</summary>
    Collect,

    /// <summary>An item to destroy (a nest, a target in an outpost, the end's structures).</summary>
    Destroy,

    /// <summary>A creature or person to kill.</summary>
    Kill,

    /// <summary>A hostage to bring out alive.</summary>
    Rescue,

    /// <summary>A spot to scan with the mission's scanner.</summary>
    Scan,

    /// <summary>A device to get working (the beacon's sonar and its transducers).</summary>
    Fix,
}

/// <summary>One thing a mission wants done, where it is: the entity to follow (an item, its container, a body, a spot).</summary>
internal readonly record struct MissionTarget(Entity Anchor, Entity Subject, TargetKind Kind, string Name);

/// <summary>
/// Every target the active missions know of, exactly where it is, read from the missions themselves (every one of these
/// lists reaches a multiplayer client with the mission): salvage and scan targets (the game's own HUD icon targets),
/// mining missions' minerals not yet collected, nests to destroy, the monsters a monster mission sends, an abandoned
/// outpost's targets, hostages and items, the elimination and end missions' targets, cargo lost outside the submarine,
/// and the beacon's sonar and transducers while they are not working. The game's sonar only shows most of these roughly.
/// </summary>
internal static class MissionTargets
{
    private static readonly Type? Mineral = AccessTools.TypeByName("Barotrauma.MineralMission");
    private static readonly Type? Nest = AccessTools.TypeByName("Barotrauma.NestMission");
    private static readonly Type? Monster = AccessTools.TypeByName("Barotrauma.MonsterMission");
    private static readonly Type? Outpost = AccessTools.TypeByName("Barotrauma.AbandonedOutpostMission");
    private static readonly Type? Eliminate = AccessTools.TypeByName("Barotrauma.EliminateTargetsMission");
    private static readonly Type? End = AccessTools.TypeByName("Barotrauma.EndMission");
    private static readonly Type? Cargo = AccessTools.TypeByName("Barotrauma.CargoMission");
    private static readonly Type? Beacon = AccessTools.TypeByName("Barotrauma.BeaconMission");

    private static readonly FieldInfo? MineralResources = Field(Mineral, "spawnedResources");
    private static readonly FieldInfo? NestItems = Field(Nest, "items");
    private static readonly FieldInfo? Monsters = Field(Monster, "allMonsters");
    private static readonly FieldInfo? OutpostItems = Field(Outpost, "items");
    private static readonly FieldInfo? OutpostKill = Field(Outpost, "requireKill");
    private static readonly FieldInfo? OutpostRescue = Field(Outpost, "requireRescue");
    private static readonly FieldInfo? EliminateTargets = Field(Eliminate, "allTargets");
    private static readonly FieldInfo? EndItems = Field(End, "destructibleItems");
    private static readonly FieldInfo? CargoItems = Field(Cargo, "items");
    private static readonly FieldInfo? BeaconSonar = AccessTools.Field(typeof(Level), "beaconSonar");
    private static readonly FieldInfo? BeaconTransducers = AccessTools.Field(typeof(Level), "beaconTransducers");
    private static readonly PropertyInfo? SonarMode = AccessTools.Property(AccessTools.TypeByName("Barotrauma.Items.Components.Sonar"), "CurrentMode");

    private static FieldInfo? Field(Type? type, string name) => type is null ? null : AccessTools.Field(type, name);

    /// <summary>The game members bound by reflection; the game tests check them.</summary>
    internal static IEnumerable<(string Name, MemberInfo? Member)> Targets()
    {
        yield return ("MineralMission.spawnedResources", MineralResources);
        yield return ("NestMission.items", NestItems);
        yield return ("MonsterMission.allMonsters", Monsters);
        yield return ("AbandonedOutpostMission.items", OutpostItems);
        yield return ("AbandonedOutpostMission.requireKill", OutpostKill);
        yield return ("AbandonedOutpostMission.requireRescue", OutpostRescue);
        yield return ("EliminateTargetsMission.allTargets", EliminateTargets);
        yield return ("EndMission.destructibleItems", EndItems);
        yield return ("CargoMission.items", CargoItems);
        yield return ("BeaconMission", Beacon);
        yield return ("Level.beaconSonar", BeaconSonar);
        yield return ("Level.beaconTransducers", BeaconTransducers);
        yield return ("Sonar.CurrentMode", SonarMode);
    }

    /// <summary>Adds every target of the active missions to <paramref name="targets"/>, none twice, none the player carries.</summary>
    public static void Collect(Character me, List<MissionTarget> targets)
    {
        targets.Clear();
        if (GameMain.GameSession?.Missions is not { } missions)
        {
            return;
        }
        var seen = new HashSet<Entity>();
        foreach (Mission mission in missions)
        {
            if (mission.Completed || mission.Failed)
            {
                continue;
            }
            Type type = mission.GetType();
            foreach (Entity target in mission.HudIconTargets)
            {
                Add(target, target is WayPoint ? TargetKind.Scan : TargetKind.Fetch);
            }
            if (Is(Mineral, type) && MineralResources?.GetValue(mission) is IDictionary resources)
            {
                foreach (object? list in resources.Values)
                {
                    foreach (Item item in list as IEnumerable<Item> ?? [])
                    {
                        if (!Collected(item))
                        {
                            Add(item, TargetKind.Collect);
                        }
                    }
                }
            }
            if (Is(Nest, type))
            {
                AddItems(NestItems?.GetValue(mission), TargetKind.Destroy);
            }
            if (Is(Monster, type))
            {
                AddCharacters(Monsters?.GetValue(mission), TargetKind.Kill);
            }
            if (Is(Outpost, type) && mission.State == 0)
            {
                AddItems(OutpostItems?.GetValue(mission), TargetKind.Destroy);
                AddCharacters(OutpostKill?.GetValue(mission), TargetKind.Kill);
                // Hostages until they are aboard the player's submarine.
                foreach (Character hostage in OutpostRescue?.GetValue(mission) as IEnumerable<Character> ?? [])
                {
                    if (hostage is { Removed: false, IsDead: false } && !Aboard(hostage))
                    {
                        Add(hostage, TargetKind.Rescue);
                    }
                }
            }
            if (Is(Eliminate, type) && mission.State == 0 && EliminateTargets?.GetValue(mission) is IEnumerable<Entity> eliminate)
            {
                foreach (Entity target in eliminate)
                {
                    if (target is Item item)
                    {
                        AddItems(new[] { item }, TargetKind.Destroy);
                    }
                    else if (target is Character character)
                    {
                        AddCharacters(new[] { character }, TargetKind.Kill);
                    }
                }
            }
            if (Is(End, type))
            {
                AddItems(EndItems?.GetValue(mission), TargetKind.Destroy);
            }
            if (Is(Cargo, type))
            {
                // Only cargo that left the submarine: the rest is where it should be.
                foreach (Item item in CargoItems?.GetValue(mission) as IEnumerable<Item> ?? [])
                {
                    if (item is { Removed: false, Condition: > 0f } && !Aboard(item))
                    {
                        Add(item, TargetKind.Fetch);
                    }
                }
            }
            if (Is(Beacon, type) && mission.State <= 0)
            {
                AddBeacon();
            }
        }

        void AddItems(object? list, TargetKind kind)
        {
            foreach (Item item in list as IEnumerable<Item> ?? [])
            {
                if (item is { Removed: false, Condition: > 0f })
                {
                    Add(item, kind);
                }
            }
        }

        void AddCharacters(object? list, TargetKind kind)
        {
            foreach (Character character in list as IEnumerable<Character> ?? [])
            {
                if (character is { Removed: false, IsDead: false })
                {
                    Add(character, kind);
                }
            }
        }

        void AddBeacon()
        {
            if (Level.Loaded is not { } level)
            {
                return;
            }
            if (BeaconSonar?.GetValue(level) is Powered sonar && !(sonar.HasPower && SonarMode?.GetValue(sonar)?.ToString() == "Active"))
            {
                Add(sonar.Item, TargetKind.Fix);
            }
            if (BeaconTransducers?.GetValue(level) is IEnumerable transducers)
            {
                foreach (object transducer in transducers)
                {
                    if (transducer is Powered { HasPower: false } unpowered)
                    {
                        Add(unpowered.Item, TargetKind.Fix);
                    }
                }
            }
        }

        void Add(Entity subject, TargetKind kind)
        {
            if (subject.Removed || !seen.Add(subject))
            {
                return;
            }
            Entity anchor = subject;
            string name = subject switch
            {
                Item item => item.Name,
                Character character => character.DisplayName,
                _ => "",
            };
            if (subject is Item carried)
            {
                Entity? owner = carried.GetRootInventoryOwner();
                if (owner == me)
                {
                    return;
                }
                anchor = owner is Item or Character ? owner : carried;
            }
            targets.Add(new MissionTarget(anchor, subject, kind, name));
        }

        bool Collected(Item item)
        {
            if (item.Removed)
            {
                return true;
            }
            // The game's rule: in a player submarine, or carried by the crew.
            Entity? owner = item.GetRootInventoryOwner();
            return owner?.Submarine is { Info.Type: SubmarineType.Player } || owner is Character { IsDead: false, TeamID: var team } && team == me.TeamID;
        }
    }

    private static bool Is(Type? missionType, Type type) => missionType is not null && missionType.IsAssignableFrom(type);

    /// <summary>In the player's submarine or one docked to it.</summary>
    private static bool Aboard(Entity entity) =>
        Submarine.MainSub is { } main && entity.Submarine is { } sub && (sub == main || main.GetConnectedSubs().Contains(sub));
}
