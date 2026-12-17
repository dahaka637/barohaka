using Barohaka.Authority;
using Barohaka.Core.Relations;
using Barohaka.Core.Targeting;
using Barohaka.Core.World;
using Barohaka.World;
using Barotrauma;

namespace Barohaka.Client.Platform;

/// <summary>
/// What every feature asks about a contact: its relation to the player and, for a creature, what it is after. The answer
/// is the authority's (the server's, or alone the player's own game); a contact the authority has not decided reads as
/// the teams say, marked provisional.
/// </summary>
internal sealed class RelationsView(RelationTable table)
{
    /// <summary>The character's relation and why.</summary>
    public (Relation Relation, RelationReason Reasons) Of(Character character) =>
        table.TryGet(character.ID, out RelationEntry entry) ? (entry.Relation, entry.Reasons) : (Provisional(character), RelationReason.Provisional);

    /// <summary>The submarine's relation and why.</summary>
    public (Relation Relation, RelationReason Reasons) Of(Submarine sub) =>
        table.TryGet(sub.ID, out RelationEntry entry) ? (entry.Relation, entry.Reasons) : (Provisional(sub), RelationReason.Provisional);

    /// <summary>How many hold a grudge with the player now (the Forgive button's number).</summary>
    public int Grudges => table.CountWith(RelationReason.Grudge);

    /// <summary>
    /// Whether a creature is attacking the player, their submarine or someone on it (the authority's word, Focus.PursuitOf);
    /// Unknown for people and other players, whose aim the server does not read, and for contacts not decided yet.
    /// </summary>
    public Pursuit PursuitOf(Character character)
    {
        RelationEntry entry = default;
        bool decided = !character.IsHuman && !character.IsRemotePlayer && table.TryGet(character.ID, out entry);
        return Focus.PursuitOf(decided, (IntentTarget)entry.Target is IntentTarget.You or IntentTarget.YourSubmarine,
            (AIState)entry.State is AIState.Attack or AIState.Aggressive or AIState.PassiveAggressive); // the game's IsInAggressiveState
    }

    private static Relation Provisional(Character other)
    {
        Character? me = Character.Controlled;
        if (me is null || other == me || other.IsDead || other.TeamID == me.TeamID || other.IsPet)
        {
            return Relation.Friendly;
        }
        return Character.IsOnFriendlyTeam(me.TeamID, other.TeamID) ? Relation.Neutral : Relation.Hostile;
    }

    private static Relation Provisional(Submarine sub)
    {
        Character? me = Character.Controlled;
        StructureKind kind = WorldFrame.KindOf(sub, me);
        if (kind is StructureKind.Own or StructureKind.OwnTeam)
        {
            return Relation.Friendly;
        }
        return !StructureRules.IsPlace(kind) && me is not null && sub.TeamID != CharacterTeamType.None && !Character.IsOnFriendlyTeam(me.TeamID, sub.TeamID)
            ? Relation.Hostile : Relation.Neutral;
    }
}
