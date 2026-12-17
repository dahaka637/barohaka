using Barohaka.Core.Combat;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class IntelRulesTests
{
    [Test]
    public static void ADetonatorsBattery_IsItsTimer_UnlessItIsNoTimer()
    {
        Check.Equal((float?)42.5f, IntelRules.TimerSeconds(42.5f));
        Check.Equal((float?)0f, IntelRules.TimerSeconds(-1f), "run out: bursting");
        Check.Equal((float?)null, IntelRules.TimerSeconds(float.MaxValue), "a plain detonator before it is armed");
        Check.Equal((float?)null, IntelRules.TimerSeconds(3600f), "an hour or more is no timer");
    }

    [Test]
    public static void TheBlastsRing_BeatsFaster_AsTheTimeRunsOut()
    {
        Check.Equal(1f, IntelRules.BeatsPerSecond(30f));
        Check.Equal(2f, IntelRules.BeatsPerSecond(9f));
        Check.Equal(4f, IntelRules.BeatsPerSecond(2f));
        Check.Equal(1f, IntelRules.BeatsPerSecond(null), "no timer: armed, at the calm beat (as the 2.0.x)");
    }
}
