using Barohaka.Client.Platform.Bindings;
using Barotrauma;

namespace Barohaka.Client.World.Intel;

/// <summary>What a mission wants done with a target.</summary>
internal enum TargetKind : byte { Fetch, Collect, Destroy, Kill, Rescue, Scan, Fix }

/// <summary>One thing a mission wants done, where it is: the entity to follow (an item, its container, a body, a spot).</summary>
internal readonly record struct MissionTarget(Entity Anchor, Entity Subject, TargetKind Kind, string Name);

/// <summary>
/// Every target the active missions know of, exactly where it is, read from the missions themselves: salvage and scan
/// targets (the game's own HUD icon targets), mining missions' minerals not yet collected, nests to destroy, the monsters
/// a monster mission sends, an abandoned outpost's targets and hostages, the elimination and end missions' targets,
/// cargo lost outside the submarine, the beacon's devices while they are not working, and the scripted objectives'
/// items. None twice, none the player carries.
/// </summary>
internal sealed class MissionTargets
{
    private readonly List<MissionTarget> targets = [];
    private readonly HashSet<Entity> seen = [];
    private Character me = null!;

    public List<MissionTarget> Targets => targets;

    public void Collect(Character player)
    {
        targets.Clear();
        seen.Clear();
        me = player;
        foreach (Mission mission in GameMain.GameSession?.Missions ?? [])
        {
            if (!mission.Completed && !mission.Failed)
            {
                CollectFrom(mission);
            }
        }
        foreach (Character.ObjectiveEntity objective in player.ActiveObjectiveEntities)
        {
            if (objective.Entity is Item { Removed: false } item)
            {
                Add(item, TargetKind.Fetch);
            }
        }
    }

    private void CollectFrom(Mission mission)
    {
        foreach (Entity target in mission.HudIconTargets)
        {
            Add(target, target is WayPoint ? TargetKind.Scan : TargetKind.Fetch);
        }
        foreach (Item mineral in MissionBindings.Minerals(mission))
        {
            if (!Collected(mineral))
            {
                Add(mineral, TargetKind.Collect);
            }
        }
        AddItems(MissionBindings.NestItemsOf(mission), TargetKind.Destroy);
        AddCharacters(MissionBindings.MonstersOf(mission), TargetKind.Kill);
        if (mission.State == 0)
        {
            AddItems(MissionBindings.OutpostItemsOf(mission), TargetKind.Destroy);
            AddCharacters(MissionBindings.OutpostKillsOf(mission), TargetKind.Kill);
            foreach (Character hostage in MissionBindings.HostagesOf(mission))
            {
                if (hostage is { Removed: false, IsDead: false } && !Aboard(hostage))
                {
                    Add(hostage, TargetKind.Rescue); // until aboard the player's submarine
                }
            }
            foreach (Entity target in MissionBindings.EliminateTargetsOf(mission))
            {
                if (target is Item { Removed: false, Condition: > 0f } item)
                {
                    Add(item, TargetKind.Destroy);
                }
                else if (target is Character { Removed: false, IsDead: false } character)
                {
                    Add(character, TargetKind.Kill);
                }
            }
        }
        AddItems(MissionBindings.EndItemsOf(mission), TargetKind.Destroy);
        foreach (Item cargo in MissionBindings.CargoOf(mission))
        {
            if (cargo is { Removed: false, Condition: > 0f } && !Aboard(cargo))
            {
                Add(cargo, TargetKind.Fetch); // only cargo that left the submarine
            }
        }
        if (MissionBindings.IsBeacon(mission) && mission.State <= 0 && Level.Loaded is { } level)
        {
            if (MissionBindings.IdleBeaconSonar(level) is { } sonar)
            {
                Add(sonar, TargetKind.Fix);
            }
            foreach (Item transducer in MissionBindings.UnpoweredTransducers(level))
            {
                Add(transducer, TargetKind.Fix);
            }
        }
    }

    private void AddItems(IEnumerable<Item> items, TargetKind kind)
    {
        foreach (Item item in items)
        {
            if (item is { Removed: false, Condition: > 0f })
            {
                Add(item, kind);
            }
        }
    }

    private void AddCharacters(IEnumerable<Character> characters, TargetKind kind)
    {
        foreach (Character character in characters)
        {
            if (character is { Removed: false, IsDead: false })
            {
                Add(character, kind);
            }
        }
    }

    private void Add(Entity subject, TargetKind kind)
    {
        if (subject.Removed || !seen.Add(subject))
        {
            return;
        }
        Entity anchor = subject;
        if (subject is Item carried)
        {
            Entity? owner = carried.GetRootInventoryOwner();
            if (owner == me)
            {
                return;
            }
            anchor = owner is Item or Character ? owner : carried;
        }
        targets.Add(new MissionTarget(anchor, subject, kind, subject switch { Item item => item.Name, Character character => character.DisplayName, _ => "" }));
    }

    /// <summary>The game's rule: in a player submarine, or carried by the crew.</summary>
    private bool Collected(Item item)
    {
        Entity? owner = item.Removed ? null : item.GetRootInventoryOwner();
        return item.Removed || owner?.Submarine is { Info.Type: SubmarineType.Player } || owner is Character { IsDead: false, TeamID: var team } && team == me.TeamID;
    }

    /// <summary>In the player's submarine or one docked to it.</summary>
    private static bool Aboard(Entity entity) =>
        Submarine.MainSub is { } main && entity.Submarine is { } sub && (sub == main || main.GetConnectedSubs().Contains(sub));
}
