using System.Numerics;
using Barohaka.Core.Layout;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class EdgeArrowsTests
{
    [Test]
    public static void ArrowsThatTouch_AreOne_DrawnAsTheStrongest()
    {
        var arrows = new EdgeArrows();
        arrows.Clear();
        int weak = arrows.Add(1, new Vector2(30, 300), 10f, 0.4f);
        int strong = arrows.Add(2, new Vector2(30, 315), 10f, 0.9f);
        int chained = arrows.Add(3, new Vector2(30, 332), 10f, 0.5f);
        int apart = arrows.Add(4, new Vector2(30, 600), 10f, 1f);
        arrows.Join();

        Check.Equal(strong, arrows.LeadOf(weak));
        Check.Equal(strong, arrows.LeadOf(strong));
        Check.Equal(strong, arrows.LeadOf(chained));
        Check.Equal(3, arrows.Members(weak));
        Check.Equal(apart, arrows.LeadOf(apart));
        Check.Equal(1, arrows.Members(apart));
    }

    [Test]
    public static void JoinedArrows_StayOne_UntilClearlyApart()
    {
        var arrows = new EdgeArrows();
        Frame(arrows, 19f);
        Check.Equal(2, arrows.Members(0));

        Frame(arrows, 20f + EdgeArrows.StayGap - 1f);
        Check.Equal(2, arrows.Members(0));

        Frame(arrows, 20f + EdgeArrows.StayGap + 1f);
        Check.Equal(1, arrows.Members(0));

        Frame(arrows, 20f + 1f);
        Check.Equal(1, arrows.Members(0));
    }

    /// <summary>Two arrows of size 10 whose tips are <paramref name="apart"/> pixels apart: their boxes overlap under 20.</summary>
    private static void Frame(EdgeArrows arrows, float apart)
    {
        arrows.Clear();
        arrows.Add(1, new Vector2(30, 300), 10f, 1f);
        arrows.Add(2, new Vector2(30, 300 + apart), 10f, 0.5f);
        arrows.Join();
    }
}
