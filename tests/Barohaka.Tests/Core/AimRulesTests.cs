using System.Numerics;
using Barohaka.Core.Aim;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class AimRulesTests
{
    [Test]
    public static void TheFocus_IsSolvedEveryTick_TheRestOnASchedule()
    {
        Check.True(AimRules.SolveNow(focused: true, solvedThisTick: 99, sinceSolved: 0.0));
        Check.False(AimRules.SolveNow(false, 0, sinceSolved: 0.05), "solved a moment ago");
        Check.True(AimRules.SolveNow(false, 0, sinceSolved: AimRules.UnlockedSolveInterval));
        Check.False(AimRules.SolveNow(false, AimRules.SolvesPerTick, sinceSolved: 1.0), "this tick's share is spent");
        Check.True(AimRules.CheckBlockNow(focused: true, sinceChecked: AimRules.LockedBlockInterval));
        Check.False(AimRules.CheckBlockNow(focused: false, sinceChecked: AimRules.LockedBlockInterval), "the others less often");
    }

    [Test]
    public static void AwayFromTheWeapon_TheLockWaitsOutTheGrace_ThenTurnsOff()
    {
        var pause = new PauseClock();
        Check.False(pause.Away(now: 10.0, alive: true), "the weapon read as gone for a tick (mid-burst)");
        Check.False(pause.Away(now: 10.0 + AimRules.PauseGrace - 0.01, alive: true));
        Check.True(pause.Away(now: 10.0 + AimRules.PauseGrace + 1.0 / 60.0, alive: true), "the gap outlasts the grace (the next tick past it)");
        pause.Back();
        Check.True(pause.Away(now: 20.0, alive: false), "dead: at once");
    }

    [Test]
    public static void TheGroupsCentre_IsTakenOnlyForABurstingRoundThatStillHoldsTheFocus()
    {
        Check.True(AimRules.TakeGroupCentre(members: 3, focusIsSubmarine: false, burstReach: 2f, planHits: true, focusFromImpact: 1f, radius: 3f, reachesOwn: false));
        Check.False(AimRules.TakeGroupCentre(3, false, burstReach: 0f, true, 1f, 3f, false), "a round set off by contact alone would pass between them");
        Check.False(AimRules.TakeGroupCentre(1, false, 2f, true, 1f, 3f, false), "one alone is its own lead");
        Check.False(AimRules.TakeGroupCentre(3, true, 2f, true, 1f, 3f, false), "a submarine is aimed at itself");
        Check.False(AimRules.TakeGroupCentre(3, false, 2f, true, focusFromImpact: 2.9f, radius: 3f, reachesOwn: false), "the focus at the blast's edge");
        Check.False(AimRules.TakeGroupCentre(3, false, 2f, true, 1f, 3f, reachesOwn: true), "never a blast on the own side");
    }

    [Test]
    public static void ABlast_ReachesTheOwnSide_ByTheStructuresBoxOrACrewMemberOutside()
    {
        var box = (Min: new Vector2(0f, 0f), Max: new Vector2(10f, 5f));
        Check.True(AimRules.BlastReachesOwn(new Vector2(12f, 2f), reach: 3f, box, ReadOnlySpan<Vector2>.Empty), "two metres off its side");
        Check.False(AimRules.BlastReachesOwn(new Vector2(20f, 2f), reach: 3f, box, ReadOnlySpan<Vector2>.Empty));
        Check.True(AimRules.BlastReachesOwn(new Vector2(40f, 0f), reach: 3f, null, [new Vector2(41f, 1f)]), "a diver near it");
        Check.False(AimRules.BlastReachesOwn(new Vector2(12f, 2f), reach: 0f, box, ReadOnlySpan<Vector2>.Empty), "no blast");
    }

    [Test]
    public static void TheLock_ResumesByItself_WhenItCanWorkAgain()
    {
        Check.True(AimRules.Resumes(usable: true, waiting: true, alwaysOn: false, active: false), "left on, back at the weapon");
        Check.True(AimRules.Resumes(usable: true, waiting: false, alwaysOn: true, active: false), "always on needs no press");
        Check.False(AimRules.Resumes(usable: false, waiting: true, alwaysOn: true, active: false), "not while it cannot work");
        Check.False(AimRules.Resumes(usable: true, waiting: true, alwaysOn: false, active: true), "already on");
        Check.False(AimRules.Resumes(usable: true, waiting: false, alwaysOn: false, active: false), "turned off by the player");
    }

    [Test]
    public static void TheServer_RebuildsAHeldWeaponsCursorFromBeforeItsStep()
    {
        // The server rebuilds the cursor 5 m along the angle sent from where the aim source was before its physics step,
        // and turns the weapon from where it is after: the angle sent makes that cursor lie on the wanted direction.
        var step = new Vector2(0.5f, 0f);
        float wanted = MathF.PI / 2f;
        float sent = HeldAim.AngleToSend(wanted, step, 500f);
        Vector2 cursor = new Vector2(MathF.Cos(sent), MathF.Sin(sent)) * 500f;
        Vector2 fromAfter = cursor - step;
        Check.Near(wanted, MathF.Atan2(fromAfter.Y, fromAfter.X), 1e-4f, "the rebuilt cursor lies on the wanted direction from after the step");
        Check.Near(wanted, HeldAim.AngleToSend(wanted, Vector2.Zero, 500f), 1e-6f, "standing still: the angle itself");
    }

    [Test]
    public static void Laser_RidesTheDrawnWeapon()
    {
        // The tick's body at (100, 0) angle 0; drawn a quarter of a tick behind: at (90, 0), turned back 0.1 rad.
        Vector2 muzzle = new(150f, 0f);
        Vector2 carried = HeldAim.Carry(muzzle, new Vector2(100f, 0f), 0f, new Vector2(90f, 0f), -0.1f);
        Check.Near(90f + 50f * MathF.Cos(-0.1f), carried.X, 1e-3f, "moved with the body and turned about it");
        Check.Near(50f * MathF.Sin(-0.1f), carried.Y, 1e-3f, "turned about the body");
        Check.Near(muzzle.X, HeldAim.Carry(muzzle, new Vector2(100f, 0f), 0f, new Vector2(90f, 0f), 2f).X, 1e-6f,
            "a turn about (the facing flipped between ticks): left where the tick put it");
        Check.Near(muzzle.X, HeldAim.Carry(muzzle, new Vector2(100f, 0f), 0f, new Vector2(400f, 0f), 0f).X, 1e-6f,
            "a jump (a teleport, a correction from the server): left where the tick put it");
    }

    [Test]
    public static void Brackets_OnlyHostiles_AndNotUnderTheVision()
    {
        Check.True(AimRules.ShowsBrackets(locked: false, hostile: true, boxedByVision: false), "a hostile the vision does not box (off, or a submarine): brackets");
        Check.False(AimRules.ShowsBrackets(locked: false, hostile: false, boxedByVision: false), "an ally or a neutral: none");
        Check.False(AimRules.ShowsBrackets(locked: false, hostile: true, boxedByVision: true), "the vision boxes it already");
        Check.True(AimRules.ShowsBrackets(locked: true, hostile: false, boxedByVision: true), "the followed one keeps its amber brackets");
    }

    [Test]
    public static void TheRules_DoNotAllocate()
    {
        var box = (Min: new Vector2(0f, 0f), Max: new Vector2(10f, 5f));
        Span<Vector2> crew = stackalloc Vector2[2];
        crew[0] = new Vector2(30f, 1f);
        var pause = new PauseClock();
        AimRules.BlastReachesOwn(new Vector2(12f, 2f), 3f, box, crew);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            AimRules.SolveNow(i % 2 == 0, i % 4, i * 0.01);
            AimRules.CheckBlockNow(i % 3 == 0, i * 0.01);
            AimRules.TakeGroupCentre(i % 5, false, 1f, true, 0.5f, 3f, false);
            AimRules.BlastReachesOwn(new Vector2(i, 2f), 3f, box, crew);
            AimRules.Resumes(true, i % 2 == 0, false, false);
            HeldAim.AngleToSend(i * 0.01f, new Vector2(0.1f, 0f), 500f);
            pause.Away(i * 0.1, alive: true);
        }
        Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
