using Barohaka.Core.Relations;
using Barohaka.Core.Settings;
using Barohaka.Core.Targeting;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class ContactRulesTests
{
    [Test]
    public static void TheFilter_TakesWhoTheSettingsSay()
    {
        Check.True(ContactRules.Accepts(Relation.Hostile, TargetFilter.Hostile));
        Check.False(ContactRules.Accepts(Relation.Neutral, TargetFilter.Hostile));
        Check.True(ContactRules.Accepts(Relation.Neutral, TargetFilter.HostileAndNeutral));
        Check.False(ContactRules.Accepts(Relation.Friendly, TargetFilter.HostileAndNeutral), "never the own crew or allies");
        Check.True(ContactRules.Accepts(Relation.Friendly, TargetFilter.All), "allies too, for sparring");
    }

    [Test]
    public static void SomeoneDown_StaysATarget_OnlyWhileFiredAt()
    {
        Check.True(ContactRules.Down(vitality: 0f, id: 5, keptWhileDown: -1), "down in the critical stage: no target");
        Check.False(ContactRules.Down(vitality: -10f, id: 5, keptWhileDown: 5), "the one the player fires at with the lock on it stays");
        Check.False(ContactRules.Down(vitality: 12f, id: 5, keptWhileDown: -1));
    }

    [Test]
    public static void AContact_IsForgottenWhenUnseenGoneOrDead()
    {
        Check.False(ContactRules.Forget(lastSeen: 10.0, now: 10.5, gone: false, dead: false, down: false));
        Check.True(ContactRules.Forget(lastSeen: 10.0, now: 10.0 + ContactRules.ForgetAfter + 0.01, gone: false, dead: false, down: false), "unseen too long");
        Check.True(ContactRules.Forget(10.0, 10.0, gone: true, dead: false, down: false));
        Check.True(ContactRules.Forget(10.0, 10.0, gone: false, dead: true, down: false));
        Check.True(ContactRules.Forget(10.0, 10.0, gone: false, dead: false, down: true));
    }
}
