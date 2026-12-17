using System.Numerics;
using Barohaka.Core.Geometry;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class ScreenEdgeTests
{
    [Test]
    public static void PointsFromTheMiddle_ToTheEdgeInset()
    {
        var screen = new Vector2(1000f, 600f);
        Check.True(ScreenEdge.Toward(new Vector2(3000f, 300f), screen, 30f, out Vector2 tip, out Vector2 direction));
        Check.Equal(new Vector2(970f, 300f), tip, "right edge, inset");
        Check.Equal(Vector2.UnitX, direction);
        Check.True(ScreenEdge.Toward(new Vector2(500f, -5000f), screen, 30f, out tip, out _));
        Check.Equal(new Vector2(500f, 30f), tip, "top edge");
        Check.True(ScreenEdge.Toward(new Vector2(-1000f, -1000f), screen, 0f, out tip, out _));
        Check.True(MathF.Abs(tip.Y) < 1e-3f && tip.X > 0f, "a corner-ward point meets the nearer edge first");
        Check.False(ScreenEdge.Toward(new Vector2(500f, 300f), screen, 30f, out _, out _), "the middle has no direction");
    }
}
