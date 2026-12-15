using System.Numerics;
using Barohaka.Core.Ballistics;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class FlightPathTests
{
    private static readonly Launcher AtOrigin = new(Vector2.Zero, new Vector2(2f, 0f), Vector2.Zero, AngleArc.Full);

    [Test]
    public static void NeutralRound_FliesAlongTheBarrelAndStopsWhereItDies()
    {
        var model = new ShotModel(30f);
        Span<Vector2> points = stackalloc Vector2[128];
        float angle = 0.6f;
        int count = FlightPath.Sample(model, AtOrigin, angle, 1f, 12f, 6, points);
        Check.AtLeast(3, count, "points along the flight");
        Check.Near(AtOrigin.MuzzleAt(angle), points[0], 1e-5f, "starts at the muzzle");
        var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        for (int i = 1; i < count; i++)
        {
            Vector2 offset = points[i] - points[0];
            Check.Near(0f, offset.X * direction.Y - offset.Y * direction.X, 1e-2f, $"point {i} on the barrel line");
            Check.True(Vector2.Dot(points[i] - points[i - 1], direction) > 0f, $"point {i} moves forward");
        }
    }

    [Test]
    public static void Path_FitsItsBufferAndHitscanIsARay()
    {
        Span<Vector2> few = stackalloc Vector2[5];
        Check.Equal(5, FlightPath.Sample(new ShotModel(30f), AtOrigin, 0f, 1f, 12f, 1, few), "buffer full");
        int ray = FlightPath.Sample(new ShotModel(0f, Hitscan: true, HitscanRange: 40f), AtOrigin, 0f, 1f, 12f, 6, few);
        Check.Equal(2, ray, "hitscan: muzzle and ray end");
        Check.Near(new Vector2(42f, 0f), few[1], 1e-4f, "ray end");
    }
}
