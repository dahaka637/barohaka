using Barohaka.Core.Settings;

namespace Barohaka;

/// <summary>
/// Which edition this build is (docs/adr/0015): Special, the owner's build installed into the game, or Public, the mod.
/// Fixed when it is compiled (the driver script picks it); the special edition's own code is compiled only into it.
/// </summary>
internal static class Edition
{
#if SPECIAL
    public static readonly bool Special = true;
#else
    public static readonly bool Special = false;
#endif

    /// <summary>The keys this edition reads.</summary>
    public static KeyBinding[] Keys => Special ? KeyBindings.All : KeyBindings.Public;
}
