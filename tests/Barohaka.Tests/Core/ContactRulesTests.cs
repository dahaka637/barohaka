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

    [Test]
    public static void InView_AnyPartOnScreenCounts()
    {
        System.Numerics.Vector2 lo = new(0f, 0f), hi = new(1920f, 1080f);
        Check.True(ContactRules.InView(new(100f, 100f), new(200f, 200f), lo, hi), "inside");
        Check.True(ContactRules.InView(new(-500f, 100f), new(20f, 900f), lo, hi), "a big body reaching in from the left");
        Check.False(ContactRules.InView(new(-500f, 100f), new(-10f, 900f), lo, hi), "wholly off the left");
        Check.False(ContactRules.InView(new(100f, 1100f), new(300f, 1300f), lo, hi), "wholly past the far edge");
        Check.True(ContactRules.InView(new(1900f, 1070f), new(1900f, 1070f), lo, hi), "a point inside");
    }
}
