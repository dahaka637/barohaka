using Barohaka.Core.Diagnostics;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class ProfilerTests
{
    [Test]
    public static void CallsOfOneTick_MakeOneSample()
    {
        var stats = new SectionStats("aim");
        stats.Accumulate(0.1f);
        stats.Accumulate(0.2f);
        stats.Accumulate(0.3f);
        stats.Commit();
        stats.Commit(); // a tick without a call adds nothing
        stats.Accumulate(0.2f);
        stats.Commit();
        var (mean, _, max) = stats.Summarize();
        Check.Near(0.6f, max, 1e-5f, "three calls in a tick: their sum");
        Check.Near(0.4f, mean, 1e-5f, "two samples, the empty tick not counted");
    }

    [Test]
    public static void P95_IsTheNearestRank()
    {
        var stats = new SectionStats("aim");
        for (int i = 1; i <= 100; i++)
        {
            stats.Add(i);
        }
        Check.Near(95f, stats.Summarize().P95, 1e-5f, "the 95th of 100 samples");
    }

    [Test]
    public static void Sampling_DoesNotAllocate()
    {
        var stats = new SectionStats("aim");
        for (int i = 0; i < 300; i++)
        {
            stats.Accumulate(i);
            stats.Commit();
        }
        stats.Summarize();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            stats.Accumulate(i);
            stats.Commit();
        }
        stats.Summarize();
        Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
