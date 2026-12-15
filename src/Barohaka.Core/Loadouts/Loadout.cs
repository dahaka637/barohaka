namespace Barohaka.Core.Loadouts;

/// <summary>
/// One entry of a loadout: an item (by identifier), where it goes in its parent, how many of it are stacked there, and what
/// it holds. At the top level the parent is the character's inventory and <see cref="Slot"/> is its slot index; below it,
/// <see cref="Container"/> picks which of the parent item's containers (a weapon's magazine well, a suit's tank) and
/// <see cref="Slot"/> the slot in it.
/// </summary>
public sealed class LoadoutItem
{
    /// <summary>The item's identifier.</summary>
    public string Id { get; set; } = "";

    /// <summary>The slot in the parent (the character's inventory, or the container picked by <see cref="Container"/>).</summary>
    public int Slot { get; set; }

    /// <summary>Which of the parent item's containers holds this one (0 at the top level).</summary>
    public int Container { get; set; }

    /// <summary>Identical items stacked in the same slot (ammunition, medicine).</summary>
    public int Count { get; set; } = 1;

    /// <summary>The item's quality level (0 normal, up to 3 in the game).</summary>
    public int Quality { get; set; }

    /// <summary>
    /// Top level only: the kinds of the slots the item occupies, as the game names them ("Any" for the inventory's own
    /// slots; "Head", "OuterClothes", "InnerClothes", "Headset", "Bag", "LeftHand,RightHand"… when worn or held).
    /// </summary>
    public string Worn { get; set; } = "Any";

    /// <summary>What the item holds.</summary>
    public List<LoadoutItem> Contents { get; set; } = [];

    /// <summary>Worn or held (any slot kind but the inventory's own).</summary>
    public bool IsEquipped => !string.Equals(Worn, "Any", StringComparison.OrdinalIgnoreCase);

    /// <summary>Every item this entry stands for, its contents included (saturating: nested stacks multiply fast).</summary>
    public int Total => (int)Math.Min(int.MaxValue, Count * (1L + Contents.Sum(c => (long)c.Total)));
}

/// <summary>A saved set of equipment, under the name the player gave it.</summary>
public sealed class Loadout
{
    /// <summary>The name the player gave it.</summary>
    public string Name { get; set; } = "";

    /// <summary>When it was last saved (UTC).</summary>
    public DateTime Saved { get; set; }

    /// <summary>The character's inventory, top level first.</summary>
    public List<LoadoutItem> Items { get; set; } = [];

    /// <summary>Every item in it, contents included.</summary>
    public int Total => (int)Math.Min(int.MaxValue, Items.Sum(i => (long)i.Total));
}

/// <summary>The player's loadouts, as kept in loadouts.json.</summary>
public sealed class LoadoutBook
{
    /// <summary>Longest name kept.</summary>
    public const int MaxNameLength = 48;

    /// <summary>The file's format.</summary>
    public int Version { get; set; } = 1;

    /// <summary>The loadouts, in the order the player sees them.</summary>
    public List<Loadout> Loadouts { get; set; } = [];

    /// <summary>
    /// Makes what was read safe to use: names trimmed and short, blank ones numbered, entries without an identifier
    /// dropped, counts and qualities in range, nesting cut at <see cref="LoadoutProtocol.MaxDepth"/>.
    /// </summary>
    public void Normalize()
    {
        Loadouts ??= [];
        Loadouts.RemoveAll(l => l is null);
        for (int i = 0; i < Loadouts.Count; i++)
        {
            Loadout loadout = Loadouts[i];
            loadout.Name = CleanName(loadout.Name, i + 1);
            loadout.Items = Clean(loadout.Items, 0);
        }

        static List<LoadoutItem> Clean(List<LoadoutItem>? items, int depth)
        {
            if (items is null || depth >= LoadoutProtocol.MaxDepth)
            {
                return [];
            }
            items.RemoveAll(i => i is null || string.IsNullOrWhiteSpace(i.Id));
            foreach (LoadoutItem item in items)
            {
                item.Id = item.Id.Trim();
                item.Slot = Math.Clamp(item.Slot, 0, LoadoutProtocol.MaxSlot);
                item.Container = Math.Clamp(item.Container, 0, LoadoutProtocol.MaxSlot);
                item.Count = Math.Clamp(item.Count, 1, LoadoutProtocol.MaxCount);
                item.Quality = Math.Clamp(item.Quality, 0, LoadoutProtocol.MaxQuality);
                item.Worn = string.IsNullOrWhiteSpace(item.Worn) ? "Any" : item.Worn.Trim();
                item.Contents = Clean(item.Contents, depth + 1);
            }
            return items;
        }
    }

    /// <summary>A name fit to show and keep: trimmed, without control characters, at most <see cref="MaxNameLength"/> long.</summary>
    public static string CleanName(string? name, int number)
    {
        string clean = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (clean.Length > MaxNameLength)
        {
            clean = clean[..MaxNameLength].TrimEnd();
        }
        return clean.Length > 0 ? clean : $"Loadout {number}";
    }
}
