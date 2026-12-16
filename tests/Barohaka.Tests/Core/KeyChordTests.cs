using Barohaka.Core.Settings;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class KeyChordTests
{
    [Test]
    public static void Text_ReadsModifiersAndKey()
    {
        Check.True(KeyChord.TryParse("M", out KeyChord plain));
        Check.Equal(new KeyChord(KeyModifiers.None, "M"), plain);
        Check.True(KeyChord.TryParse(" shift + ctrl + L ", out KeyChord both));
        Check.Equal(KeyModifiers.Ctrl | KeyModifiers.Shift, both.Modifiers);
        Check.Equal("Ctrl+Shift+L", both.ToString(), "modifiers written in a fixed order");
        Check.True(KeyChord.TryParse("Control+Alt+Mouse4", out KeyChord mouse));
        Check.Equal("Ctrl+Alt+Mouse4", mouse.ToString());
        Check.True(KeyChord.TryParse("LeftAlt", out KeyChord lone), "a modifier's own key, alone, is a key");
        Check.Equal(KeyModifiers.None, lone.Modifiers);
    }

    [Test]
    public static void Text_WithoutAKeyIsRefused()
    {
        Check.False(KeyChord.TryParse("", out _));
        Check.False(KeyChord.TryParse("   ", out _));
        Check.False(KeyChord.TryParse(null, out _));
        Check.False(KeyChord.TryParse("Ctrl+", out _));
        Check.False(KeyChord.TryParse("Ctrl+Shift", out _), "modifiers only");
        Check.False(KeyChord.TryParse("Hyper+L", out _), "an unknown modifier");
    }

    [Test]
    public static void Press_GoesToTheChordThatNeedsMostOfTheHeldModifiers()
    {
        var l = new KeyChord(KeyModifiers.None, "L");
        var ctrlL = new KeyChord(KeyModifiers.Ctrl, "L");
        var m = new KeyChord(KeyModifiers.None, "M");
        KeyChord[] inUse = [l, ctrlL, m];
        Check.True(ctrlL.Answers(KeyModifiers.Ctrl, inUse));
        Check.False(l.Answers(KeyModifiers.Ctrl, inUse), "Ctrl+L is taken by its own chord");
        Check.True(l.Answers(KeyModifiers.None, inUse));
        Check.False(ctrlL.Answers(KeyModifiers.None, inUse), "Ctrl is needed");
        Check.True(m.Answers(KeyModifiers.Shift, inUse), "a plain key works while running");
        Check.True(m.Answers(KeyModifiers.Ctrl, inUse), "and while crouching");
        Check.True(ctrlL.Answers(KeyModifiers.Ctrl | KeyModifiers.Shift, inUse), "an extra modifier held does not stop it");
        Check.True(new KeyChord(KeyModifiers.None, "l").Answers(KeyModifiers.None, [ctrlL]), "keys compare without case");
        Check.False(new KeyChord(KeyModifiers.None, "l").Answers(KeyModifiers.Ctrl, [ctrlL]));
    }

    [Test]
    public static void Settings_KeepValidKeysAndRepairOthers()
    {
        var settings = new BarohakaSettings();
        foreach (KeyBinding binding in KeyBindings.All)
        {
            Check.Equal(binding.Default, binding.Get(settings), $"{binding.Id} starts at its default");
            Check.True(KeyChord.TryParse(binding.Default, out _), $"{binding.Id}'s default reads");
        }
        Check.Equal(KeyBindings.All.Length, KeyBindings.All.Select(b => b.Id).Distinct().Count(), "ids are distinct");

        settings.Camera.CycleBinding = "shift+ctrl+K";
        settings.Map.ToggleBinding = "Ctrl+";
        settings.Spawn.MenuBinding = null!;
        IReadOnlyList<string> changed = settings.Normalize();
        Check.Equal("Ctrl+Shift+K", settings.Camera.CycleBinding);
        Check.Equal("M", settings.Map.ToggleBinding, "an unreadable key goes back to the default");
        Check.Equal("F3", settings.Spawn.MenuBinding);
        Check.True(changed.Contains("Keys.map") && changed.Contains("Keys.spawn") && !changed.Contains("Keys.cycle"));
        Check.False(settings.General.FreeCamera, "the free camera is off by default");
    }
}
