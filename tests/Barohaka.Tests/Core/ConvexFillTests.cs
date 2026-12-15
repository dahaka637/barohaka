using System.Numerics;
using Barohaka.Core.Geometry;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class ConvexFillTests
{
    private static float Area(ReadOnlySpan<Vector2> polygon, float step, float top = float.MinValue, float bottom = float.MaxValue)
    {
        float area = 0f;
        ConvexFill.Strips(polygon, step, top, bottom, ref area, static (ref float sum, float t, float b, float l, float r) => sum += (b - t) * (r - l));
        return area;
    }

    [Test]
    public static void Strips_CoverTheShape()
    {
        Vector2[] square = [new(0f, 0f), new(10f, 0f), new(10f, 10f), new(0f, 10f)];
        Check.Near(100f, Area(square, 2f), 1e-3f, "square");
        Vector2[] triangle = [new(0f, 0f), new(20f, 10f), new(0f, 10f)];
        Check.Near(100f, Area(triangle, 0.5f), 1f, "triangle, half of 20×10");
        Vector2[] reversed = [new(0f, 10f), new(20f, 10f), new(0f, 0f)];
        Check.Near(Area(triangle, 0.5f), Area(reversed, 0.5f), 1e-3f, "winding does not matter");
    }

    [Test]
    public static void Strips_StayInsideTheClip()
    {
        Vector2[] square = [new(0f, 0f), new(10f, 0f), new(10f, 10f), new(0f, 10f)];
        Check.Near(40f, Area(square, 1f, top: 3f, bottom: 7f), 1e-3f, "rows 3–7 only");
        Check.Near(0f, Area(square, 1f, top: 20f, bottom: 30f), 1e-6f, "outside the clip");
    }
}
