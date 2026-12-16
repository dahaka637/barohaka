namespace Barohaka.Core.Settings;

/// <summary>Modifier keys a chord needs held.</summary>
[Flags]
public enum KeyModifiers : byte
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary>Either Control key.</summary>
    Ctrl = 1,

    /// <summary>Either Shift key.</summary>
    Shift = 2,

    /// <summary>Either Alt key.</summary>
    Alt = 4,
}

/// <summary>
/// A key or mouse button with the modifiers it needs, as the settings write it: "M", "Mouse4", "Ctrl+L", "Shift+Alt+F5".
/// The key's own name is the game's (a keyboard key or a mouse button name); this type only splits, orders and compares
/// the parts, so it stays free of the game.
/// </summary>
public readonly record struct KeyChord(KeyModifiers Modifiers, string Key)
{
    /// <summary>Reads "Ctrl+Shift+L" (any order and case of the modifiers, spaces ignored); false for no key or an unknown modifier.</summary>
    public static bool TryParse(string? text, out KeyChord chord)
    {
        chord = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }
        string[] parts = text.Split('+', StringSplitOptions.TrimEntries);
        var modifiers = KeyModifiers.None;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            KeyModifiers modifier = ModifierNamed(parts[i]);
            if (modifier == KeyModifiers.None)
            {
                return false;
            }
            modifiers |= modifier;
        }
        string key = parts[^1];
        if (key.Length == 0 || ModifierNamed(key) != KeyModifiers.None)
        {
            return false; // "Ctrl+" or "Ctrl+Shift": modifiers with no key
        }
        chord = new KeyChord(modifiers, key);
        return true;
    }

    private static KeyModifiers ModifierNamed(string name) => name.ToLowerInvariant() switch
    {
        "ctrl" or "control" => KeyModifiers.Ctrl,
        "shift" => KeyModifiers.Shift,
        "alt" => KeyModifiers.Alt,
        _ => KeyModifiers.None,
    };

    /// <summary>The settings' text: modifiers in a fixed order (Ctrl, Shift, Alt), then the key.</summary>
    public override string ToString() =>
        (Modifiers.HasFlag(KeyModifiers.Ctrl) ? "Ctrl+" : "") + (Modifiers.HasFlag(KeyModifiers.Shift) ? "Shift+" : "")
        + (Modifiers.HasFlag(KeyModifiers.Alt) ? "Alt+" : "") + Key;

    /// <summary>
    /// Whether this chord answers a press of its key with <paramref name="held"/> down, among <paramref name="inUse"/>: it
    /// needs every modifier it names, and gives way to another chord on the same key that needs more of the held ones
    /// (Ctrl+L over L). A chord without modifiers works whatever is held (running with Shift, crouching with Ctrl).
    /// </summary>
    public bool Answers(KeyModifiers held, IEnumerable<KeyChord> inUse)
    {
        if ((Modifiers & held) != Modifiers)
        {
            return false;
        }
        int mine = Count(Modifiers);
        foreach (KeyChord other in inUse)
        {
            if (string.Equals(other.Key, Key, StringComparison.OrdinalIgnoreCase) && (other.Modifiers & held) == other.Modifiers && Count(other.Modifiers) > mine)
            {
                return false;
            }
        }
        return true;
    }

    private static int Count(KeyModifiers modifiers) => System.Numerics.BitOperations.PopCount((uint)modifiers);
}

/// <summary>One of Barohaka's keys: where the settings keep it and what it is by default.</summary>
public sealed record KeyBinding(string Id, string Default, Func<BarohakaSettings, string> Get, Action<BarohakaSettings, string> Set);

/// <summary>Every key Barohaka reads, in the order the settings tab lists them.</summary>
public static class KeyBindings
{
    /// <summary>Quick options, or the free camera when it is on (F4).</summary>
    public static readonly KeyBinding Menu = new("menu", "F4", s => s.Camera.ToggleBinding, (s, v) => s.Camera.ToggleBinding = v);
    /// <summary>Aimlock on and off (mouse button 4).</summary>
    public static readonly KeyBinding Lock = new("lock", "Mouse4", s => s.Aim.LockBinding, (s, v) => s.Aim.LockBinding = v);
    /// <summary>Tactical map open and shut (M).</summary>
    public static readonly KeyBinding Map = new("map", "M", s => s.Map.ToggleBinding, (s, v) => s.Map.ToggleBinding = v);
    /// <summary>The map's range (N).</summary>
    public static readonly KeyBinding Range = new("range", "N", s => s.Map.RangeBinding, (s, v) => s.Map.RangeBinding = v);
    /// <summary>Smart vision on and off (F).</summary>
    public static readonly KeyBinding Sight = new("sight", "F", s => s.Camera.SightBinding, (s, v) => s.Camera.SightBinding = v);
    /// <summary>Sight modes in turn (Ctrl+L).</summary>
    public static readonly KeyBinding Cycle = new("cycle", "Ctrl+L", s => s.Camera.CycleBinding, (s, v) => s.Camera.CycleBinding = v);
    /// <summary>Spawn menu (F3).</summary>
    public static readonly KeyBinding Spawn = new("spawn", "F3", s => s.Spawn.MenuBinding, (s, v) => s.Spawn.MenuBinding = v);

    /// <summary>All of them (the special edition's).</summary>
    public static readonly KeyBinding[] All = [Menu, Lock, Map, Range, Sight, Cycle, Spawn];

    /// <summary>The public edition's (docs/adr/0015): no sight cycle (two sight modes, F switches) and no spawn menu.</summary>
    public static readonly KeyBinding[] Public = [Menu, Lock, Map, Range, Sight];
}
