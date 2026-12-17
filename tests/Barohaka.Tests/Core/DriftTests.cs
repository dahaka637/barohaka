using Barohaka.Core.Geometry;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class DriftTests
{
    [Test]
    public static void Spore_StaysInTheZone_AndMovesWithoutJumpsWhileVisible()
    {
        const double step = 1.0 / 60.0;
        for (int index = 0; index < 40; index++)
        {
            Speck previous = Drift.Spore(index, 0.0);
            for (double time = step; time < 60.0; time += step)
            {
                Speck speck = Drift.Spore(index, time);
                Check.AtMost(1f, speck.Offset.Length(), "a speck never leaves the zone");
                Check.True(speck.Alpha is >= 0f and <= 1f, "alpha in range");
                // A speck may reappear elsewhere only while invisible; while seen it moves a sliver per frame.
                if (previous.Alpha > 0.05f && speck.Alpha > 0.05f)
                {
                    Check.AtMost(0.01f, (speck.Offset - previous.Offset).Length(), $"speck {index} at {time:F2}s");
                }
                previous = speck;
            }
        }
    }

    [Test]
    public static void Spore_DriftsUpward()
    {
        // Screen orientation: up is negative Y. Over a life a speck rises.
        int rising = 0;
        for (int index = 0; index < 50; index++)
        {
            Speck early = Drift.Spore(index, 0.0), later = Drift.Spore(index, 0.5);
            if (later.Alpha > 0f && early.Alpha > 0f && later.Offset.Y < early.Offset.Y)
            {
                rising++;
            }
        }
        Check.AtLeast(40f, rising, "almost every speck seen rising");
    }

    [Test]
    public static void Wave_FadesToNothingAtTheEdge_AndRunsWithoutJumps()
    {
        Check.Equal(0f, Drift.Wave(10, 0, 10f, 7f, 100f, 0.0).Alpha, "past the edge");
        Check.AtLeast(0.2f, Drift.Wave(0, 0, 10f, 7f, 100f, 0.0).Alpha, "visible at the centre");
        // Following one ripple across a wrap: the ripple at column 1 just before travel 1 is column 2 just after.
        Ripple before = Drift.Wave(1, 0, 10f, 7f, 100f, 0.999);
        Ripple after = Drift.Wave(2, 0, 10f, 7f, 100f, 1.001);
        Check.Near(before.Along, after.Along, 0.05f, "same place");
        Check.Near(before.Alpha, after.Alpha, 0.01f, "same ripple, same visibility");
    }
}
