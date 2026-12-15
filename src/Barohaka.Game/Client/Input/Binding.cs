using Barotrauma;
using Microsoft.Xna.Framework.Input;

namespace Barohaka.Input;

/// <summary>
/// A key or mouse button chosen by the player, read as a press edge (the game's mouse "clicked" fires on release, which
/// feels late for a lock). Parsed from the same names the game uses: "Mouse4", "Mouse5", "MiddleMouse" or a key name.
/// </summary>
internal sealed class Binding
{
    private readonly Func<bool> isDown;
    private bool wasDown;
    private bool simulated;

    private Binding(string name, Func<bool> isDown)
    {
        Name = name;
        this.isDown = isDown;
    }

    public string Name { get; }

    /// <summary>A mouse button: a text box holding the keyboard does not stop it.</summary>
    public bool IsMouse => Name is "Mouse4" or "Mouse5" or "MiddleMouse";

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
        string name = text.Trim();
        (string Name, Func<bool> Down) chosen = name.ToLowerInvariant() switch
        {
            "mouse4" or "xbutton1" => ("Mouse4", PlayerInput.Mouse4ButtonHeld),
            "mouse5" or "xbutton2" => ("Mouse5", PlayerInput.Mouse5ButtonHeld),
            "middlemouse" or "mouse3" => ("MiddleMouse", PlayerInput.MidButtonHeld),
            _ when Enum.TryParse(name, ignoreCase: true, out Keys key) && key != Keys.None => (key.ToString(), () => PlayerInput.KeyDown(key)),
            _ => ("Mouse4", PlayerInput.Mouse4ButtonHeld),
        };
        return new Binding(chosen.Name, chosen.Down) { Source = text, wasDown = chosen.Down() };
    }

    /// <summary>True on the tick the binding goes down. Call once per tick.</summary>
    public bool Pressed()
    {
        bool down = isDown();
        bool pressed = down && !wasDown || simulated;
        wasDown = down;
        simulated = false;
        return pressed;
    }

    /// <summary>Makes the next <see cref="Pressed"/> report a press (scenario harness only).</summary>
    internal void Simulate() => simulated = true;
}
