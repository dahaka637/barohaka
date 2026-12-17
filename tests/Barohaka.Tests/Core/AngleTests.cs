using Barohaka.Core.Mathematics;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class AngleTests
{
    [Test]
    public static void ToSpan_IsZeroBetweenTheEnds_AndToTheNearerEndOutside()
    {
        Check.Near(0f, Angle.ToSpan(0.3f, 0.1f, 0.6f), 1e-6f, "between body and lead");
        Check.Near(0f, Angle.ToSpan(0.3f, 0.6f, 0.1f), 1e-6f, "either order");
        Check.Near(-0.2f, Angle.ToSpan(0.8f, 0.1f, 0.6f), 1e-5f, "past the lead: the turn to it, as Delta");
        Check.Near(0.3f, Angle.ToSpan(-0.2f, 0.1f, 0.6f), 1e-5f, "short of the body: the turn to it");
        Check.Near(0f, Angle.ToSpan(3.1f, 3.0f, -3.0f), 1e-6f, "the shorter arc across ±π");
        Check.Near(Angle.Delta(0.4f, 1.0f), Angle.ToSpan(0.4f, 1.0f, 1.0f), 1e-6f, "both ends one: the plain difference");
    }
}
