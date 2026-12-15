using Barohaka.Core.Settings;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class StepsTests
{
    private static readonly float[] Speeds = [0.5f, 1f, 1.5f, 2f, 3f, 4f];

    [Test]
    public static void Numbers_StepToTheNeighbour()
    {
        Check.Equal(1.5f, Steps.Cycle(Speeds, 1f, 1));
        Check.Equal(0.5f, Steps.Cycle(Speeds, 1f, -1));
        Check.Equal(0.5f, Steps.Cycle(Speeds, 4f, 1), "wraps at the top");
        Check.Equal(4f, Steps.Cycle(Speeds, 0.5f, -1), "wraps at the bottom");
        Check.Equal(1f, Steps.Cycle(Speeds, 0.75f, 1), "a slider's 0.75 steps up to 1, not back to the first");
        Check.Equal(0.5f, Steps.Cycle(Speeds, 0.75f, -1));
        Check.Equal(0.5f, Steps.Cycle(Speeds, 0.25f, 1), "below every step: the first");
    }

    [Test]
    public static void Choices_CycleAndWrap()
    {
        string[] corners = ["a", "b", "c"];
        Check.Equal("b", Steps.Cycle(corners, "a", 1));
        Check.Equal("c", Steps.Cycle(corners, "a", -1));
        Check.Equal("a", Steps.Cycle(corners, "x", 1), "unlisted: the first");
    }
}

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
