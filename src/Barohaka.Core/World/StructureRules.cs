namespace Barohaka.Core.World;

/// <summary>The game's kinds of submarine (its SubmarineType), as the mod needs them.</summary>
public enum StructureType : byte
{
    /// <summary>A player's submarine (the game's Player).</summary>
    Player,

    /// <summary>An outpost (Outpost).</summary>
    Outpost,

    /// <summary>One module of an outpost (OutpostModule).</summary>
    OutpostModule,

    /// <summary>A wreck (Wreck).</summary>
    Wreck,

    /// <summary>A beacon station (BeaconStation).</summary>
    BeaconStation,

    /// <summary>A submarine the game's AI runs (AIControlled).</summary>
    Ai,

    /// <summary>Alien ruins (Ruin).</summary>
    Ruin,
}

/// <summary>What the mod calls a structure, one definition for every feature.</summary>
public enum StructureKind : byte
{
    /// <summary>The player's own submarine.</summary>
    Own,

    /// <summary>A submarine of the player's team that is not the player's own (PvP, a second team submarine).</summary>
    OwnTeam,

    /// <summary>An outpost or one of its modules.</summary>
    Outpost,

    /// <summary>A wreck.</summary>
    Wreck,

    /// <summary>Alien ruins.</summary>
    Ruin,

    /// <summary>A beacon station.</summary>
    Beacon,

    /// <summary>Any other submarine.</summary>
    Other,
}

/// <summary>What the game says of a structure, relative to the player.</summary>
/// <param name="PlayersSubmarine">The submarine of the player's team the player belongs to (the game's own one: MainSub, or the team's in PvP).</param>
/// <param name="SameTeam">The structure's team is the player's.</param>
/// <param name="HasTeam">The structure has a team at all.</param>
/// <param name="Type">The game's kind of submarine.</param>
public readonly record struct StructureFacts(bool PlayersSubmarine, bool SameTeam, bool HasTeam, StructureType Type);

/// <summary>
/// The one definition of the own submarine and of the kind of every other structure. A place (outpost, wreck, ruin, beacon)
/// is its kind whoever owns it and wherever the player stands: being inside an outpost never makes it the own submarine.
/// </summary>
public static class StructureRules
{
    /// <summary>The structure's kind.</summary>
    public static StructureKind Kind(in StructureFacts facts) => facts.Type switch
    {
        StructureType.Outpost or StructureType.OutpostModule => StructureKind.Outpost,
        StructureType.Wreck => StructureKind.Wreck,
        StructureType.Ruin => StructureKind.Ruin,
        StructureType.BeaconStation => StructureKind.Beacon,
        _ when facts.PlayersSubmarine => StructureKind.Own,
        _ when facts.SameTeam && facts.HasTeam => StructureKind.OwnTeam,
        _ => StructureKind.Other,
    };

    /// <summary>Outposts, wrecks, ruins and beacons: never a side of a fight as a whole.</summary>
    public static bool IsPlace(StructureKind kind) => kind is StructureKind.Outpost or StructureKind.Wreck or StructureKind.Ruin or StructureKind.Beacon;

    /// <summary>The text key that names the kind on the HUD (barohaka.structure.*).</summary>
    public static string TextKey(StructureKind kind) => kind switch
    {
        StructureKind.Own => "structure.own",
        StructureKind.OwnTeam => "structure.ownteam",
        StructureKind.Outpost => "structure.outpost",
        StructureKind.Wreck => "structure.wreck",
        StructureKind.Ruin => "structure.ruin",
        StructureKind.Beacon => "structure.beacon",
        _ => "structure.other",
    };
}
