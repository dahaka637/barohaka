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

    [Test]
    public static void LeadTracker_ResetsWithoutASolution()
    {
        var tracker = new LeadTracker();
        tracker.Observe(Hit(0f), 0, 5f);
        tracker.Observe(Hit(0.02f), 0.1, 5f);
        tracker.Observe(AimSolution.Fail(AimStatus.OutOfRange), 0.2, 5f);
        Check.Equal(0f, tracker.Rate);
    }

    [Test]
    public static void Steering_FollowsTheLeadAheadByItsAge()
    {
        Steering steering = SteeringReference.Choose(Hit(0.5f), rate: 0.2f, ageSeconds: 0.5f, Vector2.Zero, new Vector2(10f, 0f), AngleArc.Full, barrel: 0f);
        Check.Near(0.6f, steering.Angle, 1e-5f);
        Check.Near(0.2f, steering.Rate, 1e-5f);
    }

    [Test]
    public static void Steering_WaitsAtTheArcLimitOrOnTheBearing()
    {
        var arc = new AngleArc(0f, 0.5f);
        var outside = new AimSolution(AimStatus.OutsideArc, 1.2f, 1f, default, default, 1);
        Check.Near(0.5f, SteeringReference.Choose(outside, 0f, 0f, Vector2.Zero, new Vector2(1f, 1f), arc, barrel: 0f).Angle, 1e-5f);
        Steering bearing = SteeringReference.Choose(AimSolution.Fail(AimStatus.OutOfRange), 0f, 0f, Vector2.Zero, new Vector2(10f, 2f), arc, barrel: 0f);
        Check.Near(MathF.Atan2(2f, 10f), bearing.Angle, 1e-5f);
        Check.Equal(0f, bearing.Rate);
    }

    [Test]
    public static void Steering_HoldsTheBarrelWhenTheTargetIsAtThePivot()
    {
        // Right at the pivot the bearing spins with every small move; the barrel must not whip after it.
        var arc = new AngleArc(0f, 1f);
        Steering held = SteeringReference.Choose(AimSolution.Fail(AimStatus.TooClose), 0f, 0f, Vector2.Zero, new Vector2(-0.3f, -0.2f), arc, barrel: 0.4f);
        Check.Near(0.4f, held.Angle, 1e-6f);
        Check.Equal(0f, held.Rate);
        Check.Near(1f, SteeringReference.Choose(AimSolution.Fail(AimStatus.TooClose), 0f, 0f, Vector2.Zero, Vector2.Zero, arc, barrel: 1.3f).Angle, 1e-6f, "still within the arc");
    }
}
