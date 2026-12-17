using Barohaka.Core.Layout;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class SonarWideningTests
{
    [Test]
    public static void TheWheelOut_WidensOnlyPastTheInstrumentsWidest()
    {
        var w = new SonarWidening();
        Check.False(w.Wheel(notches: -1f, atWidestZoom: false, most: 4f), "the game's own zoom first");
        Check.Equal(1f, w.Target);
        w.Wheel(-1f, atWidestZoom: true, most: 4f);
        Check.Near(SonarWidening.Step, w.Target, 1e-5f, "one notch out at the widest");
        w.Wheel(-20f, true, most: 4f);
        Check.Equal(4f, w.Target, "never past the settings' radius");
    }

    [Test]
    public static void TheWheelIn_NarrowsAWidenedView_First_AndPutsTheSliderBack()
    {
        var w = new SonarWidening();
        w.Wheel(-2f, true, 4f);
        Check.True(w.Wheel(1f, atWidestZoom: true, most: 4f), "the game moved its slider in: put it back");
        Check.Near(SonarWidening.Step, w.Target, 1e-5f);
        w.Wheel(5f, true, 4f);
        Check.Equal(1f, w.Target, "back to the instrument's own range, not below");
        Check.False(w.Wheel(1f, true, 4f), "not widened: the game's zoom is the game's");
    }

    [Test]
    public static void TheShownWidening_EasesToTheTarget_AndSnaps()
    {
        var w = new SonarWidening();
        w.Wheel(-3f, true, 4f);
        for (int i = 0; i < 120; i++)
        {
            w.Ease(1f / 60f, 4f);
        }
        Check.Equal(w.Target, w.Shown);
        Check.True(w.Widened);
        w.Restart();
        Check.False(w.Widened);
    }
}
