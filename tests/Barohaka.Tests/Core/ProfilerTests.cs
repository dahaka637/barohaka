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
}
