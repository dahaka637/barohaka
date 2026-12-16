using Barohaka.Core.Settings;
using Barotrauma;
using Microsoft.Xna.Framework.Input;

namespace Barohaka.Input;

/// <summary>
/// A key or mouse button chosen by the player, with the modifiers it needs ("Ctrl+L"), read as a press edge (the game's
/// mouse "clicked" fires on release, which feels late for a lock). The key is named as the game names it: a keyboard key,
/// or "Mouse4", "Mouse5", "MiddleMouse". A press goes to the chord that needs most of the held modifiers among
/// <see cref="InUse"/> (<see cref="KeyChord.Answers"/>); a name the game does not know never fires.
/// </summary>
internal sealed class Binding
{
    private readonly Func<bool> isDown;
    private bool wasDown;
    private bool simulated;

    private Binding(KeyChord chord, Func<bool> isDown, bool isMouse)
    {
        Chord = chord;
        this.isDown = isDown;
        IsMouse = isMouse;
    }

    /// <summary>Every chord Barohaka reads now, for a press to reach only the most specific one. Set on each settings change.</summary>
    internal static KeyChord[] InUse { get; set; } = [];

    public KeyChord Chord { get; }

    /// <summary>The chord as shown to the player ("Ctrl+L", "Mouse4").</summary>
    public string Name => Chord.ToString();

    /// <summary>A mouse button: a text box holding the keyboard does not stop it.</summary>
    public bool IsMouse { get; }

    /// <summary>The setting text this binding was parsed from.</summary>
    public string Source { get; private init; } = "";

    /// <summary>
    /// Returns <paramref name="current"/> unless the setting text changed. Re-parsing on every settings change would forget
    /// that the key is held, and a held key would read as a new press every tick.
    /// </summary>
    public static Binding Track(Binding? current, string text) => current is not null && current.Source == text ? current : Parse(text);

    /// <summary>Parses a setting text; a key already held at that moment does not count as a press.</summary>
    public static Binding Parse(string text)
    {
        if (!KeyChord.TryParse(text, out KeyChord chord) || !TryResolve(chord.Key, out string name, out Func<bool> down, out bool mouse))
        {
            return new Binding(new KeyChord(KeyModifiers.None, text.Trim()), static () => false, false) { Source = text };
        }
        return new Binding(chord with { Key = name }, down, mouse) { Source = text, wasDown = down() };
    }

    /// <summary>The game's own name for <paramref name="key"/> and how to read it; false for a name it does not know.</summary>
    public static bool TryResolve(string key, out string name, out Func<bool> down, out bool mouse)
    {
        (name, down, mouse) = key.ToLowerInvariant() switch
        {
            "mouse4" or "xbutton1" => ("Mouse4", (Func<bool>)PlayerInput.Mouse4ButtonHeld, true),
            "mouse5" or "xbutton2" => ("Mouse5", PlayerInput.Mouse5ButtonHeld, true),
            "middlemouse" or "mouse3" => ("MiddleMouse", PlayerInput.MidButtonHeld, true),
            _ when Enum.TryParse(key, ignoreCase: true, out Keys parsed) && parsed != Keys.None && Enum.IsDefined(parsed)
                => (parsed.ToString(), () => PlayerInput.KeyDown(parsed), false),
            _ => ("", (Func<bool>)(static () => false), false),
        };
        return name.Length > 0;
    }

    /// <summary>The chords of <paramref name="settings"/> whose module is on, in the game's names (for <see cref="InUse"/>).</summary>
    public static KeyChord[] Chords(BarohakaSettings settings) => Edition.Keys
        .Where(b => b == KeyBindings.Spawn ? settings.General.Spawn : settings.General.Vision)
        .Select(b => KeyChord.TryParse(b.Get(settings), out KeyChord chord) && TryResolve(chord.Key, out string name, out _, out _) ? chord with { Key = name } : default)
        .Where(c => c.Key is { Length: > 0 })
        .ToArray();

    /// <summary>The modifiers held now.</summary>
    public static KeyModifiers Held() =>
        (PlayerInput.IsCtrlDown() ? KeyModifiers.Ctrl : 0) | (PlayerInput.IsShiftDown() ? KeyModifiers.Shift : 0) | (PlayerInput.IsAltDown() ? KeyModifiers.Alt : 0);

    /// <summary>True on the tick the binding goes down with its modifiers held. Call once per tick.</summary>
    public bool Pressed()
    {
        bool down = isDown();
        bool pressed = down && !wasDown && Chord.Answers(Held(), InUse) || simulated;
        wasDown = down;
        simulated = false;
        return pressed;
    }

    /// <summary>Makes the next <see cref="Pressed"/> report a press (scenario harness only).</summary>
    internal void Simulate() => simulated = true;
}
