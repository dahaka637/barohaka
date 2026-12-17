using Barohaka.Core.Settings;
using Barotrauma;
using Microsoft.Xna.Framework.Input;

namespace Barohaka.Client.Platform.Input;

/// <summary>
/// A key or mouse button the player chose, with the modifiers it needs ("Ctrl+L"), read as a press edge (the game's mouse
/// "clicked" fires on release, which feels late for a lock). Named as the game names it: a keyboard key, or "Mouse4",
/// "Mouse5", "MiddleMouse"; a name the game does not know never fires.
/// </summary>
internal sealed class Binding
{
    private readonly Func<bool> isDown;
    private bool wasDown;

    private Binding(string source, KeyChord chord, Func<bool> isDown, bool isMouse)
    {
        Source = source;
        Chord = chord;
        Name = chord.ToString();
        this.isDown = isDown;
        IsMouse = isMouse;
        wasDown = isDown(); // a key already held when read does not count as a press
    }

    /// <summary>The setting text it was read from.</summary>
    public string Source { get; }

    /// <summary>The chord, in the game's names.</summary>
    public KeyChord Chord { get; }

    /// <summary>The chord as the player reads it ("Ctrl+L"), made once.</summary>
    public string Name { get; }

    /// <summary>A mouse button: a text box holding the keyboard does not stop it.</summary>
    public bool IsMouse { get; }

    /// <summary>Reads a setting text; one the game cannot read never fires.</summary>
    public static Binding Parse(string text) =>
        KeyChord.TryParse(text, out KeyChord chord) && TryResolve(chord.Key, out string name, out Func<bool> down, out bool mouse)
            ? new Binding(text, chord with { Key = name }, down, mouse)
            : new Binding(text, new KeyChord(KeyModifiers.None, text.Trim()), static () => false, false);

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

    /// <summary>The modifiers held now.</summary>
    public static KeyModifiers Held() =>
        (PlayerInput.IsCtrlDown() ? KeyModifiers.Ctrl : 0) | (PlayerInput.IsShiftDown() ? KeyModifiers.Shift : 0) | (PlayerInput.IsAltDown() ? KeyModifiers.Alt : 0);

    /// <summary>True on the tick it goes down with its modifiers held, when it answers among <paramref name="inUse"/>. Once per tick.</summary>
    public bool Pressed(KeyModifiers held, KeyChord[] inUse)
    {
        bool down = isDown();
        bool pressed = down && !wasDown && Chord.Answers(held, inUse);
        wasDown = down;
        return pressed;
    }
}
