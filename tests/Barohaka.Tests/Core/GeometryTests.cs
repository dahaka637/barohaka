using System.Numerics;
using Barohaka.Core.Geometry;
using Barohaka.Tests.Fixtures;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class GeometryTests
{
    [Test]
    public static void ClipToRect_CutsCrossingSegmentsAndDropsOutsideOnes()
    {
        Vector2 a = new(-10f, 5f), b = new(20f, 5f);
        Check.True(Clip.ToRect(ref a, ref b, Vector2.Zero, new Vector2(10f, 10f)));
        Check.Near(new Vector2(0f, 5f), a, 1e-5f);
        Check.Near(new Vector2(10f, 5f), b, 1e-5f);
        Vector2 c = new(-10f, -5f), d = new(-1f, -1f);
        Check.False(Clip.ToRect(ref c, ref d, Vector2.Zero, new Vector2(10f, 10f)));
    }

    [Test]
    public static void ClipToCircle_KeepsOnlyThePartInside()
    {
        Vector2 a = new(-20f, 0f), b = new(20f, 0f);
        Check.True(Clip.ToCircle(ref a, ref b, Vector2.Zero, 10f));
        Check.Near(new Vector2(-10f, 0f), a, 1e-4f);
        Check.Near(new Vector2(10f, 0f), b, 1e-4f);
        Vector2 c = new(-20f, 15f), d = new(20f, 15f);
        Check.False(Clip.ToCircle(ref c, ref d, Vector2.Zero, 10f));
        Vector2 e = new(1f, 1f), f = new(2f, 2f);
        Check.True(Clip.ToCircle(ref e, ref f, Vector2.Zero, 10f));
        Check.Near(new Vector2(2f, 2f), f, 1e-5f, "a segment fully inside is unchanged");
    }

    [Test]
    public static void SegmentGrid_ReturnsEverySegmentNearTheQueryExactlyOnce()
    {
        var random = new Lcg(11);
        var segments = new List<Segment>();
        for (int i = 0; i < 2000; i++)
        {
            Vector2 a = new(random.Range(0f, 5000f), random.Range(0f, 5000f));
            segments.Add(new Segment(a, a + new Vector2(random.Range(-300f, 300f), random.Range(-300f, 300f))));
        }
        var grid = new SegmentGrid(segments, 250f);
        Vector2 min = new(1000f, 1000f), max = new(1800f, 1600f);
        var seen = new List<Segment>();
        grid.Query(min, max, ref seen, static (ref List<Segment> list, in Segment s) => list.Add(s));
        Check.Equal(seen.Count, seen.Distinct().Count(), "no duplicates");
        foreach (Segment s in segments)
        {
            Vector2 a = s.A, b = s.B;
            if (Clip.ToRect(ref a, ref b, min, max))
            {
                Check.True(seen.Contains(s), "every segment crossing the query rectangle is visited");
            }
        }
        Check.AtMost(segments.Count / 3f, seen.Count, "and far fewer than all of them");
    }
}
