namespace Barohaka.Core.Settings;

/// <summary>
/// The public edition's fixed values (docs/adr/0015): what a public player has no option for holds its public value,
/// whatever a settings file (an older version's, or the special edition's) says.
/// </summary>
public static class PublicProfile
{
    /// <summary>Puts the public values into <paramref name="settings"/>; true if any changed.</summary>
    public static bool Apply(BarohakaSettings settings)
    {
        bool changed = !settings.General.Vision || settings.General.FreeCamera || settings.General.Spawn
            || settings.Hud.Traitors || settings.Hud.Diagnostics || settings.Camera.Sight == SightMode.FullLight;
        // The vision is the mod itself, and the Barohaka headset is its switch.
        settings.General.Vision = true;
        settings.General.FreeCamera = false;
        settings.General.Spawn = false;
        settings.Hud.Traitors = false;
        settings.Hud.Diagnostics = false;
        // Two sight modes: normal and smart vision.
        if (settings.Camera.Sight == SightMode.FullLight)
        {
            settings.Camera.Sight = SightMode.Normal;
        }
        return changed;
    }
}
