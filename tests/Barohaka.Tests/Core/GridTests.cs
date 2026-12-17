using System.Numerics;
using Barohaka.Core.Geometry;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class GridTests
{
    [Test]
    public static void SegmentGrid_VisitsEachSegmentNearABoxOnce_AndNoneFar()
    {
        var grid = new SegmentGrid([new Segment(new Vector2(0f, 0f), new Vector2(300f, 0f)), new Segment(new Vector2(5000f, 5000f), new Vector2(5100f, 5000f))], 100f);
        int seen = 0;
        grid.Query(new Vector2(-10f, -10f), new Vector2(310f, 10f), ref seen, static (ref int n, in Segment _) => n++);
        Check.Equal(1, seen, "the long segment spans several cells but is visited once; the far one not at all");
    }

    [Test]
    public static void BoxGrid_VisitsTheBoxesItOverlaps_Once()
    {
        var grid = new BoxGrid([(new Vector2(0f), new Vector2(250f)), (new Vector2(1000f), new Vector2(1010f))], 100f);
        var ids = new List<int>();
        grid.Query(new Vector2(-5f), new Vector2(260f), ref ids, static (ref List<int> list, int id) => list.Add(id));
        Check.Equal(1, ids.Count);
        Check.Equal(0, ids[0]);
    }
}
