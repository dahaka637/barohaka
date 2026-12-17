using Barohaka.Core.Relations;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class RelationRulesTests
{
    /// <summary>A neutral outpost person: another team friendly to the player's, the game friendly, no fight.</summary>
    private static readonly RelationFacts Neutral = new(Self: false, Dead: false, SameTeam: false, GameSaysFriendly: true, CombatOnYou: null,
        CombatOnOther: false, Pet: false, Escorted: false, Grudge: Grudge.None);

    [Test]
    public static void TheDeadAndThePlayer_AreFriendly()
    {
        Check.Equal(Relation.Friendly, RelationRules.Decide(Neutral with { Dead = true, GameSaysFriendly = false }).Relation);
        Check.Equal(Relation.Friendly, RelationRules.Decide(Neutral with { Self = true, Grudge = Grudge.Lasting }).Relation);
    }

    [Test]
    public static void Someone_FightingYou_IsHostile_ButNotOneFleeingYou()
    {
        foreach (CombatMode mode in new[] { CombatMode.Offensive, CombatMode.Defensive, CombatMode.Arrest })
        {
            var (relation, reason) = RelationRules.Decide(Neutral with { CombatOnYou = mode });
            Check.Equal(Relation.Hostile, relation, mode.ToString());
            Check.True(reason.HasFlag(RelationReason.CombatOnYou));
        }
        Check.Equal(Relation.Neutral, RelationRules.Decide(Neutral with { CombatOnYou = CombatMode.Retreat }).Relation, "running from you");
    }

    [Test]
    public static void AGrudge_TurnsEvenTheOwnTeam()
    {
        var (relation, reason) = RelationRules.Decide(Neutral with { SameTeam = true, Grudge = Grudge.Lasting });
        Check.Equal(Relation.Hostile, relation);
        Check.Equal(RelationReason.Grudge, reason);
    }

    [Test]
    public static void TheGamesRule_DecidesTheRest()
    {
        var (relation, reason) = RelationRules.Decide(Neutral with { GameSaysFriendly = false });
        Check.Equal(Relation.Hostile, relation, "a monster, a hostile faction, a team the NPC holds hostile");
        Check.Equal(RelationReason.GameRule, reason);
        Check.Equal(Relation.Friendly, RelationRules.Decide(Neutral with { SameTeam = true }).Relation);
        Check.Equal(Relation.Friendly, RelationRules.Decide(Neutral with { Pet = true }).Relation);
        Check.Equal(Relation.Friendly, RelationRules.Decide(Neutral with { Escorted = true }).Relation);
        Check.Equal(Relation.Neutral, RelationRules.Decide(Neutral).Relation);
        Check.Equal(Relation.Neutral, RelationRules.Decide(Neutral with { CombatOnOther = true }).Relation, "a fight with someone else is not with you");
    }

    [Test]
    public static void Submarines_AsTheGameSidesThem()
    {
        SubmarineFacts other = new(Own: false, OwnTeam: false, Place: false, EnemyTeam: false, CrewHoldsYourTeamHostile: false, AiWithoutTeam: false);
        Check.Equal(Relation.Friendly, SubmarineRules.Decide(other with { Own = true }).Relation);
        Check.Equal(Relation.Friendly, SubmarineRules.Decide(other with { OwnTeam = true }).Relation);
        Check.Equal(Relation.Neutral, SubmarineRules.Decide(other with { Place = true, CrewHoldsYourTeamHostile = true }).Relation, "a place is never a side");
        Check.Equal(Relation.Hostile, SubmarineRules.Decide(other with { EnemyTeam = true }).Relation);
        Check.Equal(Relation.Hostile, SubmarineRules.Decide(other with { CrewHoldsYourTeamHostile = true }).Relation, "an encounter crew you boarded");
        Check.Equal(Relation.Hostile, SubmarineRules.Decide(other with { AiWithoutTeam = true }).Relation);
        Check.Equal(Relation.Neutral, SubmarineRules.Decide(other).Relation);
    }
}
