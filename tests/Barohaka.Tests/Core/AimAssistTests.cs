using Barohaka.Core.Targeting;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class AimAssistTests
{
    private static LockCandidate At(int id, float pixels, bool solution = true) => new(id, pixels, 0.05f, solution);

    [Test]
    public static void Button_SwitchesTheModeAndTakesTheTargetNearTheCursor()
    {
        var assist = new AimAssist();
        Check.Equal(AssistEvent.TurnedOn, assist.Update(true, [At(1, 300f), At(2, 40f)], 0f, 0));
        Check.Equal(2, assist.TargetId, "the one near the cursor");
        Check.True(assist.Steering);
        Check.Equal(AssistEvent.TurnedOff, assist.Update(true, [At(2, 40f)], 0f, 0.1));
        Check.Equal(AssistPhase.Off, assist.Phase);
    }

    [Test]
    public static void On_TakesWhateverComesNearTheCursor()
    {
        var assist = new AimAssist();
        assist.Update(true, [At(1, 500f)], 0f, 0);
        Check.Equal(AssistPhase.Searching, assist.Phase, "nothing near: on, searching");
        Check.Equal(AssistEvent.Captured, assist.Update(false, [At(1, 100f)], 0f, 0.1), "the cursor reaches it");
        Check.Equal(1, assist.TargetId);
    }

    [Test]
    public static void CursorNearAnother_SwitchesToIt()
    {
        var assist = new AimAssist();
        assist.Update(true, [At(1, 30f), At(2, 300f)], 0f, 0);
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 60f), At(2, 70f)], 0f, 0.1), "not clearly nearer: stays");
        Check.Equal(AssistEvent.Switched, assist.Update(false, [At(1, 200f), At(2, 20f)], 0f, 0.2), "the cursor went to the other");
        Check.Equal(2, assist.TargetId);
    }

    [Test]
    public static void PullingAway_Releases_AndTheTargetIsNotRetakenAtOnce()
    {
        var assist = new AimAssist();
        assist.Update(true, [At(1, 30f)], 0f, 0);
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 60f)], 50f, 0.1));
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 50f)], -30f, 0.2), "moving back toward it undoes the pull");
        Check.Equal(AssistEvent.Released, assist.Update(false, [At(1, 100f)], 70f, 0.3));
        Check.Equal(AssistPhase.Searching, assist.Phase, "still on");
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 100f)], 0f, 0.4), "not retaken within the delay");
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 100f)], 0f, 0.7), "nor while the cursor stays near it");
        Check.Equal(AssistEvent.None, assist.Update(false, [At(1, 300f)], 0f, 0.8), "the cursor leaves it");
        Check.Equal(AssistEvent.Captured, assist.Update(false, [At(1, 100f)], 0f, 0.9), "and comes back: taken again");
    }

    [Test]
    public static void NoSolution_IsNotSteeredAndDropsAfterTheGrace()
    {
        var assist = new AimAssist();
        assist.Update(true, [At(1, 30f)], 0f, 0);
        assist.Update(false, [At(1, 30f, solution: false)], 0f, 0.1);
        Check.Equal(AssistPhase.Waiting, assist.Phase);
        Check.False(assist.Steering, "no steering without a solution");
        Check.Equal(AssistEvent.Lost, assist.Update(false, [At(1, 30f, solution: false)], 0f, 0.5));
        Check.Equal(AssistEvent.Lost, new AimAssist() is var other && other.Update(true, [At(7, 10f)], 0f, 0) == AssistEvent.TurnedOn
            ? other.Update(false, [], 0f, 0.1) : AssistEvent.None, "a target that vanishes is lost");
    }

    [Test]
    public static void Capture_NeedsBothTheScreenAndTheAngle()
    {
        Check.True(float.IsPositiveInfinity(AimAssist.Score(new LockCandidate(1, 50f, 0.5f, true))), "far off in angle");
        Check.True(float.IsPositiveInfinity(AimAssist.Score(new LockCandidate(1, 150f, 0.01f, true))), "far off on screen");
        Check.True(float.IsPositiveInfinity(AimAssist.Score(new LockCandidate(1, 10f, 0.01f, false))), "no solution");
        Check.Near(0.5f, AimAssist.Score(new LockCandidate(1, 60f, 0.01f, true)), 1e-4f);
    }
}
