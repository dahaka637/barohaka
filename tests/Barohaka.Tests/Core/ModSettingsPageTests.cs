using Barohaka.Core.Settings;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class ModSettingsPageTests
{
    [Test]
    public static void ThePage_TakesItsKeysSizeAndOpacity_AndNothingElse()
    {
        var edited = new ModSettings();
        edited.Hud.Scale = 1.5f;
        edited.Hud.Opacity = 0.6f;
        edited.Aim.LockBinding = "Ctrl+L";
        edited.Aim.Predict = false; // not on the page
        var current = new ModSettings();
        Check.True(ModSettingsPage.Differs(edited, current));
        ModSettingsPage.Take(edited, current);
        Check.Equal(1.5f, current.Hud.Scale);
        Check.Equal(0.6f, current.Hud.Opacity);
        Check.Equal("Ctrl+L", current.Aim.LockBinding);
        Check.True(current.Aim.Predict, "what the page does not show stays");
        Check.False(ModSettingsPage.Differs(edited, current));
    }

    [Test]
    public static void ACopy_IsItsOwn()
    {
        var original = new ModSettings();
        ModSettings copy = ModSettingsPage.Copy(original);
        copy.Hud.Scale = 2f;
        Check.Equal(1f, original.Hud.Scale);
    }
}
