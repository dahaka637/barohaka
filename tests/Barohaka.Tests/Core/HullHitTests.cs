using System.Numerics;
using Barohaka.Core.Ballistics;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class HullHitTests
{
    // A 20 × 6 box hull.
    private static readonly Vector2[] Box = [new(-10f, -3f), new(10f, -3f), new(10f, 3f), new(-10f, 3f)];

    private static (Vector2[] Path, float[] Times) Straight(Vector2 from, Vector2 velocity, int points, float step)
    {
        var path = new Vector2[points];
        var times = new float[points];
        for (int i = 0; i < points; i++)
        {
            times[i] = i * step;
            path[i] = from + velocity * times[i];
        }
        return (path, times);
    }

    [Test]
    public static void StillHull_IsMetAtItsSide_CentreOrEdge()
    {
        var (path, times) = Straight(new Vector2(0f, -50f), new Vector2(0f, 20f), 40, 0.1f);
        HullHit centre = HullHitTest.Find(path, times, Box, new Vector2(0f, 0f), Vector2.Zero);
        Check.True(centre.Hit, "a shot straight up meets the box");
        Check.Near(-3f, centre.Point.Y, 1e-3f, "at its bottom side");
        Check.True(centre.Central, "through the middle");
        HullHit edge = HullHitTest.Find(path, times, Box, new Vector2(8f, 0f), Vector2.Zero);
        Check.True(edge.Hit && !edge.Central, "near one end: on the hull, not central");
    }

    [Test]
    public static void MovingHull_IsMetWhereItWillBe()
    {
        // The shot rises at 20/s and reaches y = −3 at t = 2.35 s; the hull, starting 47 units left, moves right at 20/s.
        var (path, times) = Straight(new Vector2(0f, -50f), new Vector2(0f, 20f), 40, 0.1f);
        HullHit moving = HullHitTest.Find(path, times, Box, new Vector2(-47f, 0f), new Vector2(20f, 0f));
        Check.True(moving.Hit && moving.Central, "the hull arrives under the shot");
        Check.Near(2.35f, moving.Time, 0.01f, "when the shot reaches it");
        HullHit early = HullHitTest.Find(path, times, Box, new Vector2(0f, 0f), new Vector2(20f, 0f));
        Check.False(early.Hit, "a hull now on the line has moved on when the shot arrives");
    }
}
