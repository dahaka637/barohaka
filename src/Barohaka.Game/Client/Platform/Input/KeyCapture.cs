using Barohaka.Core.Settings;
using Barotrauma;
using Microsoft.Xna.Framework;
using XnaKeys = Microsoft.Xna.Framework.Input.Keys;

namespace Barohaka.Client.Platform.Input;

/// <summary>
/// Waits for the next key, as the game's Controls tab does: a key with the modifiers held ("Ctrl+L"), a modifier alone
/// once released ("LeftAlt"), or the middle, fourth or fifth mouse button. Escape, or a left or right click off the waiting
/// control, gives up. A key already held when it starts (walking, running) counts only once let go and pressed again. The
/// Mod settings page and the quick options both set keys through it.
/// </summary>
internal sealed class KeyCapture
{
    private readonly HashSet<XnaKeys> stale = [];
    private bool fresh;
    private XnaKeys? loneModifier;

    /// <summary>True while a key is awaited.</summary>
    public bool Active { get; private set; }

    public void Start()
    {
        (Active, fresh, loneModifier) = (true, true, null);
        stale.Clear();
    }

    public void Stop() => (Active, loneModifier) = (false, null);

    /// <summary>
    /// This frame's reading while active: the chord pressed ("Ctrl+L"), or null; <paramref name="cancelled"/> when the
    /// player gave up. <paramref name="onControl"/> says whether a point is on the waiting control (a click there is its own).
    /// </summary>
    public string? Read(Func<Vector2, bool> onControl, out bool cancelled)
    {
        cancelled = false;
        if (!Active)
        {
            return null;
        }
        XnaKeys[] pressed = PlayerInput.GetKeyboardState.GetPressedKeys();
        if (fresh)
        {
            fresh = false; // the click that started it, and the keys held then
            stale.UnionWith(pressed);
            return null;
        }
        stale.IntersectWith(pressed); // a key let go is the player's again
        pressed = pressed.Where(k => !stale.Contains(k)).ToArray();
        if (pressed.Contains(XnaKeys.Escape))
        {
            cancelled = true;
            return null;
        }
        KeyModifiers held = Binding.Held() & ~Modifiers(stale);
        string? key = pressed.Where(k => !IsModifier(k) && k != XnaKeys.None).Select(k => k.ToString()).FirstOrDefault()
            ?? (PlayerInput.MidButtonClicked() ? "MiddleMouse" : PlayerInput.Mouse4ButtonClicked() ? "Mouse4" : PlayerInput.Mouse5ButtonClicked() ? "Mouse5" : null);
        if (key is null && pressed.FirstOrDefault(IsModifier) is var modifier && IsModifier(modifier))
        {
            loneModifier = modifier;
            return null;
        }
        if (key is null && loneModifier is { } lone)
        {
            (key, held) = (lone.ToString(), KeyModifiers.None); // a modifier pressed and let go alone: the modifier itself
        }
        if (key is null)
        {
            cancelled = (PlayerInput.PrimaryMouseButtonClicked() || PlayerInput.SecondaryMouseButtonClicked()) && !onControl(PlayerInput.MousePosition);
            return null;
        }
        return new KeyChord(held, key).ToString();
    }

    private static KeyModifiers Modifiers(HashSet<XnaKeys> keys) =>
        (keys.Contains(XnaKeys.LeftControl) || keys.Contains(XnaKeys.RightControl) ? KeyModifiers.Ctrl : 0)
        | (keys.Contains(XnaKeys.LeftShift) || keys.Contains(XnaKeys.RightShift) ? KeyModifiers.Shift : 0)
        | (keys.Contains(XnaKeys.LeftAlt) || keys.Contains(XnaKeys.RightAlt) ? KeyModifiers.Alt : 0);

    private static bool IsModifier(XnaKeys key) => key is XnaKeys.LeftControl or XnaKeys.RightControl or XnaKeys.LeftShift or XnaKeys.RightShift
        or XnaKeys.LeftAlt or XnaKeys.RightAlt;
}
