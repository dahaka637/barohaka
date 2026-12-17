using Barohaka.Core.Relations;
using Barohaka.Core.World;
using Barohaka.World;
using Barotrauma;
using GameCombat = Barotrauma.AIObjectiveCombat.CombatMode;

namespace Barohaka.Authority;

/// <summary>
/// Reads the game's facts behind a relation, where the game decides them (the server, or alone the game itself: the AI
/// runs there and nowhere else). Every member read exists on both sides.
/// </summary>
internal static class FactReader
{
    /// <summary>What the game says of <paramref name="other"/>, relative to <paramref name="viewer"/>.</summary>
    public static RelationFacts Of(Character viewer, Character other, Grudge grudge)
    {
        CombatMode? onYou = null;
        bool onOther = false;
        if (other.AIController is HumanAIController human && human.ObjectiveManager.GetLastActiveObjective<AIObjectiveCombat>() is { Enemy: { } enemy } combat)
        {
            if (enemy == viewer)
            {
                onYou = Map(combat.Mode);
            }
            else
            {
                onOther = true;
            }
        }
        return new RelationFacts(
            Self: other == viewer,
            Dead: other.IsDead,
            SameTeam: other.TeamID == viewer.TeamID,
            // The NPC's own view of the player: teams, the teams it holds hostile, factions, husks, whom it attacks.
            GameSaysFriendly: HumanAIController.IsFriendly(other, viewer),
            CombatOnYou: onYou,
            CombatOnOther: onOther,
            Pet: other.IsPet,
            Escorted: other.IsEscorted,
            Grudge: grudge);
    }

    /// <summary>What the game says of <paramref name="sub"/>, relative to <paramref name="viewer"/>; its crew read from <paramref name="frame"/>.</summary>
    public static SubmarineFacts Of(Character viewer, Submarine sub, WorldFrame frame)
    {
        StructureFacts structure = WorldFrame.Facts(sub, viewer);
        StructureKind kind = StructureRules.Kind(structure);
        bool crewHostile = false;
        foreach (Character character in frame.Characters)
        {
            // Only crew the game sends this player: a far submarine's verdict must not tell what its crew is doing.
            if (character.Submarine == sub && !character.IsDead && character.AIController is HumanAIController crew && crew.IsTeamHostile(viewer.TeamID)
                && Relevance.Sees(viewer, null, character))
            {
                crewHostile = true;
                break;
            }
        }
        return new SubmarineFacts(
            Own: kind == StructureKind.Own,
            OwnTeam: kind == StructureKind.OwnTeam,
            Place: StructureRules.IsPlace(kind),
            EnemyTeam: sub.TeamID != CharacterTeamType.None && !Character.IsOnFriendlyTeam(viewer.TeamID, sub.TeamID),
            CrewHoldsYourTeamHostile: crewHostile,
            AiWithoutTeam: sub.Info?.Type == SubmarineType.AIControlled && sub.TeamID == CharacterTeamType.None);
    }

    private static CombatMode? Map(GameCombat mode) => mode switch
    {
        GameCombat.Defensive => CombatMode.Defensive,
        GameCombat.Offensive => CombatMode.Offensive,
        GameCombat.Arrest => CombatMode.Arrest,
        GameCombat.Retreat => CombatMode.Retreat,
        _ => null,
    };
}
