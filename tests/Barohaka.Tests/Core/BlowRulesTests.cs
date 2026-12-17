using Barohaka.Core.Relations;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class BlowRulesTests
{
    private static readonly BlowFacts Punch = new(HasAttacker: true, SameCharacter: false, Damage: 12f, Allies: true, VictimIsPlayer: true,
        AttackerIsPlayer: true, AttackerHoldsWeapon: true, AttackerAtStation: false);

    [Test]
    public static void ABlowBetweenTwoPlayersAllies_GoesInBothBooks_AsCertain()
    {
        BlowVerdict verdict = BlowRules.Judge(Punch);
        Check.True(verdict.VictimsBook && verdict.AttackersBook && verdict.Certain);
    }

    [Test]
    public static void CareHostilesAndSelfHarm_AreNoBlow()
    {
        Check.False(BlowRules.Judge(Punch with { Damage = 0f }).Counts, "care, or a karma-only result");
        Check.False(BlowRules.Judge(Punch with { Damage = -5f }).Counts, "healing");
        Check.False(BlowRules.Judge(Punch with { Allies = false }).Counts, "a hostile is hostile already");
        Check.False(BlowRules.Judge(Punch with { SameCharacter = true }).Counts);
        Check.False(BlowRules.Judge(Punch with { HasAttacker = false }).Counts, "fire, pressure, a machine");
        Check.False(BlowRules.Judge(Punch with { VictimIsPlayer = false, AttackerIsPlayer = false }).Counts, "two bots: no player's business");
    }

    [Test]
    public static void WhatTheAttackerDoesNotHold_IsOnlyPresumed()
    {
        Check.False(BlowRules.Judge(Punch with { AttackerAtStation = true }).Certain, "a turret's round");
        Check.False(BlowRules.Judge(Punch with { AttackerHoldsWeapon = false }).Certain, "a thrown grenade's blast, a stray fall");
        Check.True(BlowRules.Judge(Punch with { AttackerHoldsWeapon = false }).Counts, "still noted, for the grudge rules to weigh");
    }

    [Test]
    public static void OnlyThePlayersBooks_TakeIt()
    {
        BlowVerdict botHit = BlowRules.Judge(Punch with { VictimIsPlayer = false });
        Check.True(!botHit.VictimsBook && botHit.AttackersBook, "the player struck an ally bot");
        BlowVerdict hitByBot = BlowRules.Judge(Punch with { AttackerIsPlayer = false });
        Check.True(hitByBot.VictimsBook && !hitByBot.AttackersBook, "an ally bot struck the player");
    }
}
