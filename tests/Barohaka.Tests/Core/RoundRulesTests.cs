using Barohaka.Core.Combat;
using Barohaka.Core.Relations;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class RoundRulesTests
{
    [Test]
    public static void WhoFired_ATurretBySubmarine_AHeldWeaponByItsUser()
    {
        Check.Equal(RoundSource.Own, RoundRules.Source(fromMe: true, turretOfOwnSide: false, turretSub: null, user: Relation.Hostile), "the player's own");
        Check.Equal(RoundSource.Own, RoundRules.Source(false, turretOfOwnSide: true, turretSub: Relation.Hostile, user: null), "the own submarine's turret");
        Check.Equal(RoundSource.Hostile, RoundRules.Source(false, false, turretSub: Relation.Hostile, user: Relation.Friendly), "a hostile submarine's turret, whoever mans it");
        Check.Equal(RoundSource.Own, RoundRules.Source(false, false, turretSub: Relation.Friendly, user: null));
        Check.Equal(RoundSource.Hostile, RoundRules.Source(false, false, turretSub: Relation.Neutral, user: Relation.Hostile), "a neutral place's turret: by its gunner");
        Check.Equal(RoundSource.Other, RoundRules.Source(false, false, turretSub: null, user: Relation.Neutral));
        Check.Equal(RoundSource.Own, RoundRules.Source(false, false, turretSub: null, user: Relation.Friendly), "a crew member's rifle");
        Check.Equal(RoundSource.Other, RoundRules.Source(false, false, turretSub: null, user: null), "nobody");
    }

    [Test]
    public static void HeavyRounds_AreThreeKilosAndUp_OrRailgunShells()
    {
        Check.True(RoundRules.Heavy(mass: 3f, railgun: false));
        Check.False(RoundRules.Heavy(mass: 0.2f, railgun: false));
        Check.True(RoundRules.Heavy(mass: 0.2f, railgun: true));
    }
}

public static class FuseRulesTests
{
    [Test]
    public static void AFragGrenade_BurnsItsConditionDown_InAboutFourSeconds()
    {
        Check.Equal(99f / 24f, FuseRules.Remaining(condition: 99f, rate: 24f));
        Check.Equal(0f, FuseRules.Remaining(condition: -5f, rate: 24f), "broken: bursting now");
    }

    [Test]
    public static void ABlastsReach_GrowsWithQualityAndTheThrowersTalents()
    {
        Check.Equal(500f, FuseRules.Reach(500f, quality: 0f, thrower: 0f));
        Check.Equal(500f * 1.1f * 1.25f, FuseRules.Reach(500f, quality: 0.1f, thrower: 0.25f));
    }

    [Test]
    public static void TheWarning_PulsesFaster_AsTheFuseRunsOut()
    {
        Check.Equal(5f, FuseRules.PulseRate(secondsLeft: 4f), "calm from four seconds up");
        Check.Equal(15f, FuseRules.PulseRate(secondsLeft: 0f));
        Check.True(FuseRules.PulseRate(1f) > FuseRules.PulseRate(3f));
    }
}
