namespace Barohaka.Core.Relations;

/// <summary>What the game says of a character, relative to the player (read where the game decides: the server, or alone the game itself).</summary>
/// <param name="Self">It is the player.</param>
/// <param name="Dead">It is dead.</param>
/// <param name="SameTeam">Same team as the player.</param>
/// <param name="GameSaysFriendly">The game's own rule (HumanAIController.IsFriendly): teams, the teams it holds hostile, factions, husks.</param>
/// <param name="CombatOnYou">Its combat objective's mode when that objective's enemy is the player, or null.</param>
/// <param name="CombatOnOther">It has a combat objective against someone else.</param>
/// <param name="Pet">A pet.</param>
/// <param name="Escorted">Someone the player escorts.</param>
/// <param name="Grudge">What the grudge rules hold between it and the player.</param>
public readonly record struct RelationFacts(bool Self, bool Dead, bool SameTeam, bool GameSaysFriendly, CombatMode? CombatOnYou, bool CombatOnOther,
    bool Pet, bool Escorted, Grudge Grudge);

/// <summary>What the game says of a submarine, relative to the player.</summary>
/// <param name="Own">The player's own submarine.</param>
/// <param name="OwnTeam">Another submarine of the player's team.</param>
/// <param name="Place">An outpost, wreck, ruin or beacon.</param>
/// <param name="EnemyTeam">Its team is not friendly to the player's (pirates, the other side in PvP).</param>
/// <param name="CrewHoldsYourTeamHostile">Someone aboard holds the player's team hostile (an encounter crew the players boarded or damaged).</param>
/// <param name="AiWithoutTeam">A submarine the game's AI runs, with no team.</param>
public readonly record struct SubmarineFacts(bool Own, bool OwnTeam, bool Place, bool EnemyTeam, bool CrewHoldsYourTeamHostile, bool AiWithoutTeam);

/// <summary>
/// The relation of a character to the player, from the game's facts. Someone coming at the player (attacking, defending
/// against, arresting) is hostile; someone running away is not. A grudge turns even the own team. Otherwise the game's
/// own rule decides, and the own team, pets and the escorted are friendly; the rest is neutral.
/// </summary>
public static class RelationRules
{
    /// <summary>The relation and why.</summary>
    public static (Relation Relation, RelationReason Reason) Decide(in RelationFacts f)
    {
        RelationReason fighting = f.CombatOnOther ? RelationReason.CombatOnOther : RelationReason.None;
        if (f.Dead || f.Self)
        {
            return (Relation.Friendly, RelationReason.None);
        }
        if (f.CombatOnYou is CombatMode.Offensive or CombatMode.Defensive or CombatMode.Arrest)
        {
            return (Relation.Hostile, RelationReason.CombatOnYou);
        }
        if (f.Grudge != Grudge.None)
        {
            return (Relation.Hostile, RelationReason.Grudge);
        }
        if (!f.GameSaysFriendly)
        {
            return (Relation.Hostile, RelationReason.GameRule | fighting);
        }
        if (f.SameTeam || f.Pet || f.Escorted)
        {
            return (Relation.Friendly, RelationReason.Team);
        }
        return (Relation.Neutral, RelationReason.Team | fighting);
    }
}

/// <summary>
/// The relation of a submarine to the player, as the game's turrets side it: the own side is friendly, a place is never a
/// side, an enemy team or a crew holding the player's team hostile is hostile, the rest neutral.
/// </summary>
public static class SubmarineRules
{
    /// <summary>The relation and why.</summary>
    public static (Relation Relation, RelationReason Reason) Decide(in SubmarineFacts f)
    {
        if (f.Own || f.OwnTeam)
        {
            return (Relation.Friendly, RelationReason.Team);
        }
        if (f.Place)
        {
            return (Relation.Neutral, RelationReason.Place);
        }
        if (f.EnemyTeam || f.AiWithoutTeam)
        {
            return (Relation.Hostile, RelationReason.Team);
        }
        if (f.CrewHoldsYourTeamHostile)
        {
            return (Relation.Hostile, RelationReason.GameRule);
        }
        return (Relation.Neutral, RelationReason.Team);
    }
}
