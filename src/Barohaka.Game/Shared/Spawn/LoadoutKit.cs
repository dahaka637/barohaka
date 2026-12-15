using System.Reflection;
using Barohaka.Core.Loadouts;
using HarmonyLib;
using Barotrauma;
using Barotrauma.Items.Components;

namespace Barohaka.Spawn;

/// <summary>
/// A character's equipment as a loadout, and back. <see cref="Capture"/> reads every slot of the character's inventory
/// (worn, held and carried) and, through every container, what each item holds; <see cref="Apply"/> empties the inventory
/// and makes the loadout's items in the same slots, the way the game hands out a new character's job items (made, announced
/// to the clients, then put in place). Some slots are the character's own and stay untouched in both directions: the ID
/// card (a new one would lack the character's access), the health interface's genetic materials (their condition is
/// their effect) and the prosthetics (taking one off severs the limb again, and a missing hand refuses what it held).
/// Items a container makes for itself (its SpawnWithId, such as a built-in part) are left to it, so they are not doubled.
/// </summary>
internal static class LoadoutKit
{
    /// <summary>What <see cref="Apply"/> did: items in their slot, items at the character's feet, identifiers this game lacks.</summary>
    internal readonly record struct Result(int Placed, int Dropped, int Unknown);

    private const InvSlotType KeptSlots = InvSlotType.Card | InvSlotType.HealthInterface | InvSlotType.RightHandProsthetic
        | InvSlotType.LeftHandProsthetic | InvSlotType.RightLegProsthetic | InvSlotType.LeftLegProsthetic;

    /// <summary>A slot of the character's own, never saved nor emptied.</summary>
    private static bool Kept(InvSlotType slot) => (slot & KeptSlots) != 0;

    /// <summary>Restraints (handcuffs and the like): a loadout neither takes them off nor saves them.</summary>
    private static bool Restraint(Item item) => item.HasTag(Tags.HandLockerItem);

    // The missions that put items in a player's hands keep them in private lists (the same on both sides).
    private static readonly Type? Salvage = AccessTools.TypeByName("Barotrauma.SalvageMission");
    private static readonly FieldInfo? SalvageTargets = Salvage is null ? null : AccessTools.Field(Salvage, "targets");
    private static readonly FieldInfo? TargetItem = SalvageTargets?.FieldType.GetGenericArguments().FirstOrDefault() is { } target ? AccessTools.Field(target, "Item") : null;
    private static readonly Type? Cargo = AccessTools.TypeByName("Barotrauma.CargoMission");
    private static readonly FieldInfo? CargoItems = Cargo is null ? null : AccessTools.Field(Cargo, "items");
    private static readonly Type? Mineral = AccessTools.TypeByName("Barotrauma.MineralMission");
    private static readonly PropertyInfo? Minerals = Mineral is null ? null : AccessTools.Property(Mineral, "SpawnedResources");
    private static readonly Type? Scan = AccessTools.TypeByName("Barotrauma.ScanMission");
    private static readonly FieldInfo? Scanners = Scan is null ? null : AccessTools.Field(Scan, "startingItems");

    /// <summary>The game members bound by reflection; the game tests check them on both sides.</summary>
    internal static IEnumerable<(string Name, MemberInfo? Member)> Targets()
    {
        yield return ("SalvageMission.targets", SalvageTargets);
        yield return ("SalvageMission.Target.Item", TargetItem);
        yield return ("CargoMission.items", CargoItems);
        yield return ("MineralMission.SpawnedResources", Minerals);
        yield return ("ScanMission.startingItems", Scanners);
    }

    /// <summary>Items the round's missions want (a logbook, an artifact, cargo, minerals, the scanner): never saved, never destroyed.</summary>
    private static HashSet<Item> MissionItems()
    {
        var items = new HashSet<Item>();
        foreach (Mission mission in GameMain.GameSession?.Missions ?? [])
        {
            if (Salvage?.IsInstanceOfType(mission) == true && SalvageTargets?.GetValue(mission) is System.Collections.IEnumerable targets && TargetItem is not null)
            {
                foreach (object entry in targets)
                {
                    if (TargetItem.GetValue(entry) is Item item)
                    {
                        items.Add(item);
                    }
                }
            }
            if (Cargo?.IsInstanceOfType(mission) == true && CargoItems?.GetValue(mission) is IEnumerable<Item> cargo)
            {
                items.UnionWith(cargo);
            }
            if (Mineral?.IsInstanceOfType(mission) == true && Minerals?.GetValue(mission) is IEnumerable<List<Item>> minerals)
            {
                foreach (List<Item> kind in minerals)
                {
                    items.UnionWith(kind);
                }
            }
            if (Scan?.IsInstanceOfType(mission) == true && Scanners?.GetValue(mission) is IEnumerable<Item> scanners)
            {
                items.UnionWith(scanners);
            }
        }
        return items;
    }

    public static List<LoadoutItem> Capture(Character character)
    {
        var items = new List<LoadoutItem>();
        if (character.Inventory is not CharacterInventory inventory)
        {
            return items;
        }
        var seen = new HashSet<Item>();
        HashSet<Item> mission = MissionItems();
        for (int slot = 0; slot < inventory.Capacity; slot++)
        {
            if (Kept(inventory.SlotTypes[slot]))
            {
                continue;
            }
            foreach (Item item in inventory.GetItemsAt(slot))
            {
                if (!seen.Add(item) || Restraint(item) || mission.Contains(item))
                {
                    continue;
                }
                LoadoutItem entry = Read(item, slot, 0, 0, mission);
                entry.Worn = string.Join(",", Enumerable.Range(0, inventory.Capacity)
                    .Where(i => inventory.GetItemsAt(i).Contains(item))
                    .Select(i => inventory.SlotTypes[i].ToString())
                    .Distinct());
                Add(items, entry);
            }
        }
        return items;
    }

    private static LoadoutItem Read(Item item, int slot, int container, int depth, HashSet<Item> mission)
    {
        var entry = new LoadoutItem { Id = item.Prefab.Identifier.Value, Slot = slot, Container = container, Quality = item.Quality };
        if (depth + 1 >= LoadoutProtocol.MaxDepth)
        {
            return entry; // deeper than a loadout keeps (none of the game's own items nest this far)
        }
        List<ItemContainer> containers = item.GetComponents<ItemContainer>().ToList();
        for (int c = 0; c < containers.Count; c++)
        {
            ItemContainer holder = containers[c];
            List<string> own = OwnSpawns(holder);
            for (int s = 0; s < holder.Inventory.Capacity; s++)
            {
                foreach (Item inside in holder.Inventory.GetItemsAt(s))
                {
                    if (own.Remove(inside.Prefab.Identifier.Value) || mission.Contains(inside))
                    {
                        continue;
                    }
                    Add(entry.Contents, Read(inside, s, c, depth + 1, mission));
                }
            }
        }
        return entry;
    }

    /// <summary>Identifiers the container spawns with by itself (one per occurrence).</summary>
    private static List<string> OwnSpawns(ItemContainer container) =>
        string.IsNullOrWhiteSpace(container.SpawnWithId) ? []
            : container.SpawnWithId.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    /// <summary>Adds <paramref name="entry"/>, stacking it onto an identical empty item in the same place.</summary>
    private static void Add(List<LoadoutItem> list, LoadoutItem entry)
    {
        LoadoutItem? same = entry.Contents.Count > 0 ? null : list.Find(e => e.Contents.Count == 0 && e.Slot == entry.Slot
            && e.Container == entry.Container && e.Quality == entry.Quality && e.Worn == entry.Worn
            && string.Equals(e.Id, entry.Id, StringComparison.OrdinalIgnoreCase) && e.Count < LoadoutProtocol.MaxCount);
        if (same is not null)
        {
            same.Count++;
        }
        else
        {
            list.Add(entry);
        }
    }

    /// <summary>
    /// Empties the character's inventory (but its own slots) and makes the loadout's items. Every item first tries its own
    /// slot only (never combined into what is there, so nothing ends up inside a container by accident); those refused go,
    /// once everything else is in place, to any free slot of the same container, then of the inventory's own slots, and
    /// otherwise lie at the character's feet. At most <see cref="LoadoutProtocol.MaxItems"/> items are made.
    /// </summary>
    public static Result Apply(Character character, IReadOnlyList<LoadoutItem> items)
    {
        if (character.Inventory is not CharacterInventory inventory)
        {
            return default;
        }
        var old = new List<Item>();
        for (int slot = 0; slot < inventory.Capacity; slot++)
        {
            if (!Kept(inventory.SlotTypes[slot]))
            {
                old.AddRange(inventory.GetItemsAt(slot).Where(i => !old.Contains(i) && !Restraint(i)));
            }
        }
        // What a mission wants goes to the floor, out of whatever held it, before the rest is removed.
        HashSet<Item> mission = MissionItems();
        foreach (Item item in old)
        {
            foreach (Item wanted in item.ContainedItemsRecursive.Prepend(item).Where(mission.Contains).ToList())
            {
                wanted.Drop(character);
            }
        }
        foreach (Item item in old)
        {
            if (!mission.Contains(item))
            {
                RemoveNow(item);
            }
        }

        int placed = 0, dropped = 0, unknown = 0, made = 0;
        // Refused their own slot: the item, the container it was meant for (null: the character's inventory), and whether
        // its place is lost (its container is gone), so it may only go to the inventory's own slots.
        var refused = new List<(Item Item, Inventory? Container, bool Loose)>();
        foreach (LoadoutItem entry in items)
        {
            for (int n = 0; n < entry.Count; n++)
            {
                Make(entry, null, loose: false);
            }
        }
        foreach (var (item, container, loose) in refused)
        {
            bool inPlace = container is not null && container.TryPutItem(item, null, item.AllowedSlots)
                || inventory.TryPutItem(item, character, container is null && !loose ? item.AllowedSlots : [InvSlotType.Any]);
            if (inPlace)
            {
                placed++;
            }
            else
            {
                dropped++; // made where the character stands: it lies at its feet
            }
        }
        return new Result(placed, dropped, unknown);

        void Make(LoadoutItem entry, Inventory? container, bool loose)
        {
            if (!ItemPrefab.Prefabs.TryGet(entry.Id.ToIdentifier(), out ItemPrefab? prefab) || prefab is null)
            {
                unknown += entry.Total / Math.Max(1, entry.Count);
                return;
            }
            if (++made > LoadoutProtocol.MaxItems)
            {
                return;
            }
            var item = new Item(prefab, character.Position, character.Submarine);
            item.Quality = entry.Quality;
#if SERVER
            Entity.Spawner?.CreateNetworkEvent(new EntitySpawner.SpawnEntity(item));
#endif
            // Radios and other wireless items work for the character's team, as when the game hands them out.
            foreach (WifiComponent wifi in item.GetComponents<WifiComponent>())
            {
                wifi.TeamID = character.TeamID;
            }
            Inventory into = container ?? inventory;
            if (!loose && entry.Slot < into.Capacity
                && into.TryPutItem(item, entry.Slot, allowSwapping: false, allowCombine: false, container is null ? character : null))
            {
                placed++;
            }
            else
            {
                refused.Add((item, container, loose));
            }
            List<ItemContainer> containers = item.GetComponents<ItemContainer>().ToList();
            foreach (LoadoutItem child in entry.Contents)
            {
                for (int n = 0; n < child.Count; n++)
                {
                    // A container the item no longer has (the mod changed it): the inventory's own slots take it.
                    bool has = child.Container < containers.Count;
                    Make(child, has ? containers[child.Container].Inventory : null, loose: !has);
                }
            }
        }
    }

    /// <summary>
    /// Takes an item and what it holds out of the round at once, in the order and with the announcements of the game's own
    /// remove queue (which would only free the slots on its next update, after the new items were refused them).
    /// </summary>
    private static void RemoveNow(Item item)
    {
        var order = new List<Item>();
        Collect(item);
        foreach (Item each in order)
        {
            if (each.Removed || each.IsInRemoveQueue)
            {
                continue; // already going (the game's queue would remove it a second time)
            }
            each.SendPendingNetworkUpdates();
#if SERVER
            if (!each.IdFreed)
            {
                Entity.Spawner?.CreateNetworkEvent(new EntitySpawner.RemoveEntity(each));
            }
#endif
            each.Remove();
        }

        void Collect(Item parent)
        {
            order.Add(parent);
            foreach (Item inside in parent.ContainedItems.ToList())
            {
                Collect(inside);
            }
        }
    }
}
