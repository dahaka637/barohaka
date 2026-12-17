namespace Barohaka.Core.World;

/// <summary>What an environmental zone is, from the level object that carries it.</summary>
public enum HazardKind : byte
{
    /// <summary>A water current: pushes, harms nothing.</summary>
    Current,

    /// <summary>A web: holds what swims into it.</summary>
    Web,

    /// <summary>A hot vent (lava, black smoker).</summary>
    Vent,

    /// <summary>Spores that infect.</summary>
    Spores,

    /// <summary>Anything else that harms.</summary>
    Damage,

    /// <summary>The caves' gas, which drains a diving suit's oxygen.</summary>
    Gas,
}

/// <summary>How a level's zone is told apart.</summary>
public static class HazardRules
{
    /// <summary>
    /// A zone's kind from its level object's identifier (vanilla: web1-7, lavavent, blacksmoker, watercurrent*,
    /// ballastfloraspores, the caves' rockcavevents and forestcavevents) and what its trigger does, so modded objects fall
    /// into the nearest kind.
    /// </summary>
    public static HazardKind KindOf(string identifier, bool damaging, bool infects)
    {
        if (Has(identifier, "web"))
        {
            return HazardKind.Web;
        }
        if (Has(identifier, "cavevent") || Has(identifier, "gas"))
        {
            return HazardKind.Gas;
        }
        if (Has(identifier, "vent") || Has(identifier, "smoker") || Has(identifier, "lava"))
        {
            return HazardKind.Vent;
        }
        if (infects || Has(identifier, "spore"))
        {
            return HazardKind.Spores;
        }
        return damaging ? HazardKind.Damage : HazardKind.Current;
    }

    private static bool Has(string identifier, string part) => identifier.Contains(part, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Which doors are doors to a player (the vision marks them closed).</summary>
public static class DoorRules
{
    /// <summary>
    /// A door or hatch a player passes: shown on the status monitor (a duct block is not), not hidden, and not sealed into
    /// the wall for good (stuck at 100 and not interactable: the outpost generator's sealed junctions). A door a player
    /// welded shut is still a door.
    /// </summary>
    public static bool Passable(bool showInStatusMonitor, bool hidden, bool nonInteractable, float stuck) =>
        showInStatusMonitor && !hidden && !(nonInteractable && stuck >= 100f);
}
