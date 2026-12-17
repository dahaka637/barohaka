namespace Barohaka.Core.Settings;

/// <summary>
/// The fields of the mod's page in the game's Mod settings (docs/adr/0015): the keys and the overlay's size and opacity.
/// Applying or comparing the page touches nothing else; the menu edits a copy.
/// </summary>
public static class ModSettingsPage
{
    /// <summary>The page's values of <paramref name="from"/> into <paramref name="to"/>, which is returned.</summary>
    public static ModSettings Take(ModSettings from, ModSettings to)
    {
        foreach (KeyBinding binding in KeyBindings.All)
        {
            binding.Set(to, binding.Get(from) ?? binding.Default);
        }
        to.Hud.Scale = from.Hud.Scale;
        to.Hud.Opacity = from.Hud.Opacity;
        return to;
    }

    /// <summary>True when the page shows something else for <paramref name="a"/> than for <paramref name="b"/>.</summary>
    public static bool Differs(ModSettings a, ModSettings b)
    {
        if (a.Hud.Scale != b.Hud.Scale || a.Hud.Opacity != b.Hud.Opacity)
        {
            return true;
        }
        foreach (KeyBinding binding in KeyBindings.All)
        {
            if (!string.Equals(binding.Get(a), binding.Get(b), StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A copy of <paramref name="settings"/> the menu can edit, through the file's own format.</summary>
    public static ModSettings Copy(ModSettings settings)
    {
        SettingsCodec.Read(SettingsCodec.Write(settings), out ModSettings copy, out _, out _);
        return copy;
    }
}
