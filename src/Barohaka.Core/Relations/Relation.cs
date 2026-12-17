namespace Barohaka.Core.Relations;

/// <summary>How a character or a submarine stands to the player.</summary>
public enum Relation : byte
{
    /// <summary>Fights the player, or will.</summary>
    Hostile,

    /// <summary>Neither side (outpost people, traders, encounter crews, places).</summary>
    Neutral,

    /// <summary>The player's side.</summary>
    Friendly,
}

/// <summary>Why a relation is what it is (written to the journal, and what the marks may tell).</summary>
[Flags]
public enum RelationReason : byte
{
    /// <summary>Nothing beyond the teams.</summary>
    None = 0,

    /// <summary>The teams.</summary>
    Team = 1,

    /// <summary>The game's own rule (a monster, a hostile faction, a team the NPC holds hostile).</summary>
    GameRule = 2,

    /// <summary>It is fighting the player (its combat objective is the player).</summary>
    CombatOnYou = 4,

    /// <summary>It is fighting someone else.</summary>
    CombatOnOther = 8,

    /// <summary>It struck the player, or the player it, as the grudge rules hold.</summary>
    Grudge = 16,

    /// <summary>Not decided by the server yet: the teams alone, until it is.</summary>
    Provisional = 32,

    /// <summary>A place (outpost, wreck, ruin, beacon): never a side as a whole.</summary>
    Place = 64,
}

/// <summary>How a human fights the one it targets (the game's AIObjectiveCombat modes).</summary>
public enum CombatMode : byte
{
    /// <summary>Defends itself.</summary>
    Defensive,

    /// <summary>Attacks.</summary>
    Offensive,

    /// <summary>Comes to arrest (security).</summary>
    Arrest,

    /// <summary>Runs away.</summary>
    Retreat,
}
