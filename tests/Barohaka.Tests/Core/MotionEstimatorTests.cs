using System.Numerics;
using Barohaka.Core.Targeting;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class MotionEstimatorTests
{
    [Test]
    public static void MotionEstimator_SmoothsAndRejectsTeleports()
    {
        var estimator = new MotionEstimator();
        for (int i = 0; i <= 120; i++)
        {
            estimator.Observe(new Vector2(2f * i / 60f, 0f), i / 60.0);
        }
        Check.Near(new Vector2(2f, 0f), estimator.Acceleration, 0.05f, "constant acceleration is found");
        estimator.Observe(new Vector2(500f, 0f), 121 / 60.0);
        Check.AtMost(MotionEstimator.MaxAcceleration, estimator.Acceleration.Length());
    }
}
