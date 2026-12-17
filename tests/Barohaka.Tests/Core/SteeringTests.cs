using System.Numerics;
using Barohaka.Core.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class SteeringTests
{
    private static AimSolution Hit(float angle) => new(AimStatus.Hit, angle, 1f, default, default, 1);

    [Test]
    public static void LeadTracker_LearnsAConstantRate()
    {
        var tracker = new LeadTracker();
        for (int i = 0; i <= 60; i++)
        {
            tracker.Observe(Hit(0.3f * i / 60f), i / 60.0, maxSpeed: 5f);
        }
        Check.Near(0.3f, tracker.Rate, 0.01f);
    }

    [Test]
    public static void LeadTracker_TreatsAJumpAsNoMotionAndLimitsTheRate()
    {
        var tracker = new LeadTracker();
        tracker.Observe(Hit(0f), 0, 5f);
        tracker.Observe(Hit(0.01f), 0.1, 5f);
        tracker.Observe(Hit(0.9f), 0.2, 5f); // the lead flipped side
        Check.Equal(0f, tracker.Rate);
        var fast = new LeadTracker();
        for (int i = 0; i <= 60; i++)
        {
            fast.Observe(Hit(0.14f * i), i / 60.0, maxSpeed: 1f);
        }
        Check.AtMost(1f, fast.Rate, "never faster than the turret can turn");
    }

    /// <summary>A lead turning at 0.5 rad/s, solved at 60 Hz for a second.</summary>
    private static LeadTracker Learnt()
    {
        var tracker = new LeadTracker();
        for (int i = 0; i <= 60; i++)
        {
            tracker.Observe(Hit(0.5f * i / 60f), i / 60.0, 5f);
        }
        return tracker;
    }

    [Test]
    public static void LeadTracker_KeepsItsRateThroughABlink()
    {
        LeadTracker tracker = Learnt();
        for (int i = 1; i <= 6; i++) // a tenth of a second without a solution
        {
            tracker.Observe(AimSolution.Fail(AimStatus.NoConvergence), 1.0 + i / 60.0, 5f);
        }
        Check.True(tracker.Rate > 0.25f, $"fading, not gone: {tracker.Rate}");
        Check.Near(0.5f, tracker.LastAngle, 1e-5f, "the last lead kept");
        Check.Near(1.0f, (float)tracker.LastHitAt, 1e-6f);
        for (int i = 7; i <= 12; i++)
        {
            tracker.Observe(Hit(0.5f * (60 + i) / 60f), 1.0 + i / 60.0, 5f);
        }
        Check.Near(0.5f, tracker.Rate, 0.05f, "and back at once");
    }

    [Test]
    public static void LeadTracker_ResetsOnceTheBlinkOutlastsTheGrace()
    {
        LeadTracker tracker = Learnt();
        tracker.Observe(AimSolution.Fail(AimStatus.OutOfRange), 1.0 + LeadTracker.Grace + 0.01, 5f);
        Check.Equal(0f, tracker.Rate);
        Check.True(double.IsNaN(tracker.LastHitAt), "nothing left to steer by");
    }

    [Test]
    public static void Steering_HoldsTheLeadThroughABlink_AndWaitsAtTheArcsEdge()
    {
        LeadTracker tracker = Learnt();
        Steering? hit = SteeringReference.Hold(Hit(0.6f), blocked: false, solvedAt: 1.0, tracker, now: 1.0, delay: 0.1f);
        Check.Near(0.6f + 0.5f * 0.1f, hit!.Value.Angle, 0.02f, "a hit: on the lead, ahead by its age");
        Check.True(SteeringReference.Hold(Hit(0.6f), blocked: true, 1.0, tracker, 1.0, 0.1f) is null,
            "a shot blocked by a hull or rock: the barrel goes back to the player, not into the obstacle");
        Steering? outside = SteeringReference.Hold(new AimSolution(AimStatus.OutsideArc, 2.5f, 1f, default, default, 1), false, 1.0, tracker, 1.0, 0.1f);
        Check.Near(2.5f, outside!.Value.Angle, 0.06f, "outside the arc: toward it, the controller stops at the edge");
        tracker.Observe(AimSolution.Fail(AimStatus.NoConvergence), 1.1, 5f);
        Steering? blink = SteeringReference.Hold(AimSolution.Fail(AimStatus.NoConvergence), false, 1.1, tracker, 1.1, 0.1f);
        Check.True(blink is not null && blink.Value.Angle > 0.5f && blink.Value.Angle < 0.62f, $"no solution: the last lead carried on ({blink?.Angle})");
        tracker.Observe(AimSolution.Fail(AimStatus.NoConvergence), 1.0 + LeadTracker.Grace + 0.01, 5f);
        Check.True(SteeringReference.Hold(AimSolution.Fail(AimStatus.NoConvergence), false, 1.3, tracker, 1.0 + LeadTracker.Grace + 0.01, 0.1f) is null,
            "past the grace: the barrel is left alone");
    }

    [Test]
    public static void Steering_FollowsTheLeadAheadByItsAge()
    {
        Steering steering = SteeringReference.Choose(Hit(0.5f), rate: 0.2f, ageSeconds: 0.5f);
        Check.Near(0.6f, steering.Angle, 1e-5f);
        Check.Near(0.2f, steering.Rate, 1e-5f);
    }

}
