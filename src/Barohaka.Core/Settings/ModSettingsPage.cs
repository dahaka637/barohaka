namespace Barohaka.Core.Settings;

/// <summary>
/// The fields of the public edition's page in the game's Mod settings (docs/adr/0015): the keys and the overlay's size
/// and opacity. Applying or comparing the page touches nothing else.
/// </summary>
public static class ModSettingsPage
{
    /// <summary>The page's values of <paramref name="from"/> into <paramref name="to"/>, which is returned.</summary>
    public static BarohakaSettings Take(BarohakaSettings from, BarohakaSettings to, IEnumerable<KeyBinding> keys)
    {
        foreach (KeyBinding binding in keys)
        {
            binding.Set(to, binding.Get(from));
        }
        to.Hud.Scale = from.Hud.Scale;
        to.Hud.Opacity = from.Hud.Opacity;
        return to;
    }

    /// <summary>True when the page shows something else for <paramref name="a"/> than for <paramref name="b"/>.</summary>
    public static bool Differs(BarohakaSettings a, BarohakaSettings b, IEnumerable<KeyBinding> keys) =>
        a.Hud.Scale != b.Hud.Scale || a.Hud.Opacity != b.Hud.Opacity
        || keys.Any(binding => !string.Equals(binding.Get(a), binding.Get(b), StringComparison.Ordinal));
}
