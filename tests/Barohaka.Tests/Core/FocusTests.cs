using System.Numerics;
using Barohaka.Core.Targeting;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class FocusTests
{
    [Test]
    public static void Focus_MovesOnlyToAClearlyNearerTarget()
    {
        Check.True(Focus.Keeps(100f, 90f), "a target a little nearer does not take the focus");
        Check.True(Focus.Keeps(20f, 10f), "close to the cursor the pixel margin holds it");
        Check.False(Focus.Keeps(100f, 50f), "a clearly nearer one does");
        Check.False(Focus.Keeps(float.MaxValue, 50f), "the old focus is gone");
    }

    [Test]
    public static void BarrelScore_PrefersAheadNearAndReachable()
    {
        var barrel = new Vector2(1f, 0f);
        float ahead = Focus.BarrelScore(barrel, new Vector2(10f, 0f), 200f, shootable: true);
        float aside = Focus.BarrelScore(barrel, new Vector2(0f, 10f), 200f, shootable: true);
        float behind = Focus.BarrelScore(barrel, new Vector2(-10f, 0f), 200f, shootable: true);
        float far = Focus.BarrelScore(barrel, new Vector2(100f, 0f), 200f, shootable: true);
        float unreachable = Focus.BarrelScore(barrel, new Vector2(10f, 0f), 200f, shootable: false);
        Check.True(ahead < aside && aside < behind);
        Check.True(ahead < far);
        Check.Near(1f, unreachable - ahead, 1e-5f, "no shot reaches it: one more");
        Check.Equal(float.MaxValue, Focus.BarrelScore(barrel, Vector2.Zero, 200f, shootable: true), "on the pivot: never");
    }
}
