using System.Numerics;
using Barohaka.Core.Mathematics;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class VectorsTests
{
    [Test]
    public static void DistanceToSegment_MeasuresToTheNearestPoint()
    {
        var a = new System.Numerics.Vector2(0f, 0f);
        var b = new System.Numerics.Vector2(10f, 0f);
        Check.Near(3f, Barohaka.Core.Mathematics.Vectors.DistanceToSegment(new(5f, 3f), a, b), 1e-5f, "beside the middle");
        Check.Near(5f, Barohaka.Core.Mathematics.Vectors.DistanceToSegment(new(-3f, 4f), a, b), 1e-5f, "past an end: to the end");
        Check.Near(5f, Barohaka.Core.Mathematics.Vectors.DistanceToSegment(new(3f, 4f), a, a), 1e-5f, "a point segment");
    }
}
