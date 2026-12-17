using System.Numerics;
using Barohaka.Core.Targeting;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class AimAssistTests
{
    /// <summary>A target <paramref name="pixels"/> from the cursor (to its body or the path to its lead, whichever is nearer).</summary>
    private static LockCandidate At(int id, float pixels, bool solution = true) => new(id, pixels, 0.05f, solution);

    [Test]
    public static void Firing_KeepsTheTargetThroughAShortLossOfItsShot()
    {
        var assist = new AimAssist();
        assist.Update(true, [At(1, 30f)], 0);
        Check.Equal(1, assist.TargetId);
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 30f, solution: false)], 0.5, firing: true), "a moment without a shot");
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 30f, solution: false)], 0.9, firing: true));
        Check.Equal(1, assist.TargetId, "kept while firing");
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 30f)], 1.0, firing: true), "the shot is back");
        Check.Equal(AssistEvent.Lost, assist.Update(false, [At(1, 30f, solution: false)], 1.3), "not firing, the usual grace");
        assist.Update(false, [At(1, 30f)], 2.0);
        Check.Equal(AssistEvent.Lost, assist.Update(false, [], 2.1, firing: true), "dead or gone: at once, firing or not");
    }

    [Test]
    public static void Button_SwitchesTheModeAndTakesTheTargetNearTheCursor()
    {
        var assist = new AimAssist();
        Check.Equal(AssistEvent.TurnedOn, assist.Update(true, [At(1, 300f), At(2, 40f)], 0));
        Check.Equal(2, assist.TargetId, "the one near the cursor");
        Check.True(assist.Steering);
        Check.Equal(AssistEvent.TurnedOff, assist.Update(true, [At(2, 40f)], 0.1));
        Check.Equal(AssistPhase.Off, assist.Phase);
    }

    [Test]
    public static void On_TakesWhateverComesIntoTheArea()
    {
        var assist = new AimAssist();
        assist.Update(true, [At(1, 500f)], 0);
        Check.Equal(AssistPhase.Searching, assist.Phase, "nothing near: on, searching");
        Check.Equal(AssistEvent.Captured, assist.Update(false, [At(1, 100f)], 0.1), "the target comes into the area");
        Check.Equal(1, assist.TargetId);
    }

    [Test]
    public static void OutOfTheArea_Releases_AndTheTargetIsNotRetakenAtOnce()
    {
        // One area: inside it the target is kept, out of it (the cursor moved or the target did) it is let go.
        var assist = new AimAssist();
        assist.Update(true, [At(1, 30f)], 0);
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 125f)], 0.05), "just past the edge: the margin keeps it");
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 200f)], 0.1), "out of it");
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 40f)], 0.15), "and back: a flick is no release");
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 200f)], 0.2));
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 200f)], 0.3), "out of it, not yet long enough");
        Check.Equal(AssistEvent.Released, assist.Update(false, [At(1, 210f)], 0.36), "kept out: let go");
        Check.Equal(AssistPhase.Searching, assist.Phase, "still on");
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 100f)], 0.4), "not retaken within the delay");
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 100f)], 0.7), "nor while the cursor stays near it");
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 300f)], 0.8), "the cursor leaves it");
        Check.Equal(AssistEvent.Captured, assist.Update(false, [At(1, 100f)], 0.9), "and comes back: taken again");
    }

    [Test]
    public static void TargetLeavingTheArea_IsLetGo()
    {
        var assist = new AimAssist();
        assist.Update(true, [At(1, 10f)], 0);
        AssistEvent last = AssistEvent.None;
        double when = 0;
        for (int tick = 1; tick <= 120 && last == AssistEvent.None; tick++)
        {
            when = tick / 60.0;
            last = assist.Update(false, [At(1, 10f + tick * 4f)], when);   // swims off at 240 pixels a second
        }
        Check.Equal(AssistEvent.Released, last);
        Check.True(when > (AimAssist.DefaultCaptureRadius * AimAssist.ReleaseMargin - 10f) / 240f + AimAssist.ReleaseHold - 0.02, "once past the margin, held");
    }

    [Test]
    public static void Firing_NeverReleases_AndStillCursorNeverDoes()
    {
        var assist = new AimAssist();
        assist.Update(true, [At(1, 30f)], 0);
        for (int tick = 1; tick <= 120; tick++)
        {
            Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 400f)], tick / 60.0, firing: true), $"firing, tick {tick}");
        }
        Check.Equal(1, assist.TargetId, "two seconds of a burst with the cursor far off: kept");
        for (int tick = 121; tick <= 1200; tick++)
        {
            Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 20f)], tick / 60.0), $"still, tick {tick}");
        }
        Check.Equal(1, assist.TargetId);
    }

    [Test]
    public static void PassingTarget_DoesNotTakeTheLock_UnlessTheHandGoesToIt()
    {
        var assist = new AimAssist();
        Vector2 cursor = new(500f, 400f);
        assist.Update(true, [At(1, 60f)], 0, cursor: cursor);
        for (int tick = 1; tick <= 60; tick++)
        {
            float passing = MathF.Abs(-200f + tick * 6.5f);   // swims across the resting cursor
            Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 60f), At(2, passing)], tick / 60.0, cursor: cursor), $"tick {tick}");
        }
        Check.Equal(1, assist.TargetId, "the hand stayed: kept");
        AssistEvent last = AssistEvent.None;
        for (int tick = 1; tick <= 12 && last == AssistEvent.None; tick++)
        {
            Vector2 hand = cursor + new Vector2(-6f * tick, 0f);
            last = assist.Update(false, [At(1, 60f + 3f * tick), At(2, 72f - 6f * tick)], 1.0 + tick / 60.0, cursor: hand);
        }
        Check.Equal(AssistEvent.Switched, last, "the hand went to the other");
        Check.Equal(2, assist.TargetId);
    }

    [Test]
    public static void NoSolution_IsNotSteeredAndDropsAfterTheGrace()
    {
        var assist = new AimAssist();
        assist.Update(true, [At(1, 30f)], 0);
        assist.Update(false, [At(1, 30f, solution: false)], 0.1);
        Check.Equal(AssistPhase.Waiting, assist.Phase);
        Check.False(assist.Steering, "no steering without a solution");
        Check.Equal(AssistEvent.Lost, assist.Update(false, [At(1, 30f, solution: false)], 0.5));
        Check.Equal(AssistEvent.Lost, new AimAssist() is var other && other.Update(true, [At(7, 10f)], 0) == AssistEvent.TurnedOn
            ? other.Update(false, [], 0.1) : AssistEvent.None, "a target that vanishes is lost");
    }

    [Test]
    public static void Capture_NeedsBothTheScreenAndTheAngle()
    {
        var assist = new AimAssist();
        Check.True(float.IsPositiveInfinity(assist.Score(new LockCandidate(1, 50f, 0.5f, true))), "far off in angle");
        Check.True(float.IsPositiveInfinity(assist.Score(new LockCandidate(1, 150f, 0.01f, true))), "far off on screen");
        Check.True(float.IsPositiveInfinity(assist.Score(new LockCandidate(1, 10f, 0.01f, false))), "no solution");
        Check.Near(0.5f, assist.Score(new LockCandidate(1, 60f, 0.01f, true)), 1e-4f);
    }

    [Test]
    public static void TheSetting_WidensTheArea_ForTakingAndForKeeping()
    {
        var assist = new AimAssist { CaptureRadius = 300f };
        Check.True(float.IsFinite(assist.Score(new LockCandidate(1, 250f, 0.5f, true))), "the wider area, its angle too");
        assist.Update(true, [new LockCandidate(1, 250f, 0.5f, true)], 0);
        Check.Equal(1, assist.TargetId);
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 320f)], 0.5), "kept inside the wider area");
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 320f)], 1.0));
        Check.Equal(1, assist.TargetId);
        var narrow = new AimAssist { CaptureRadius = 60f };
        narrow.Update(true, [At(1, 30f)], 0);
        narrow.Update(false, [At(1, 90f)], 0.1);
        Check.Equal(AssistEvent.Released, narrow.Update(false, [At(1, 90f)], 0.3), "out of the narrow one: let go");
    }

    [Test]
    public static void Capture_TakesTheShownTarget()
    {
        // The guide shows the target the marker's hysteresis kept, a pixel farther than another: a press takes the shown one.
        var assist = new AimAssist();
        assist.Update(true, [At(1, 31f), At(2, 30f)], 0, shown: 1);
        Check.Equal(1, assist.TargetId, "what the player saw");
        var plain = new AimAssist();
        plain.Update(true, [At(1, 31f), At(2, 30f)], 0);
        Check.Equal(2, plain.TargetId, "with nothing shown, the nearest");
        var gone = new AimAssist();
        gone.Update(true, [At(1, 31f, solution: false), At(2, 30f)], 0, shown: 1);
        Check.Equal(2, gone.TargetId, "a shown target no shot reaches is not taken");
    }
}
