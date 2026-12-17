namespace Barohaka.Core.Settings;

/// <summary>One of Barohaka's keys: where the settings keep it and what it is by default.</summary>
public sealed record KeyBinding(string Id, string Default, Func<ModSettings, string?> Get, Action<ModSettings, string> Set);

/// <summary>Every key Barohaka reads, in the order the settings page lists them.</summary>
public static class KeyBindings
{
    /// <summary>Quick options (F4).</summary>
    public static readonly KeyBinding Menu = new("menu", "F4", s => s.Camera.ToggleBinding, (s, v) => s.Camera.ToggleBinding = v);

    /// <summary>Aimlock on and off (mouse button 4).</summary>
    public static readonly KeyBinding Lock = new("lock", "Mouse4", s => s.Aim.LockBinding, (s, v) => s.Aim.LockBinding = v);

    /// <summary>Tactical map open and shut (M).</summary>
    public static readonly KeyBinding Map = new("map", "M", s => s.Map.ToggleBinding, (s, v) => s.Map.ToggleBinding = v);

    /// <summary>The map's range (N).</summary>
    public static readonly KeyBinding Range = new("range", "N", s => s.Map.RangeBinding, (s, v) => s.Map.RangeBinding = v);

    /// <summary>Smart vision on and off (F).</summary>
    public static readonly KeyBinding Sight = new("sight", "F", s => s.Camera.SightBinding, (s, v) => s.Camera.SightBinding = v);

    /// <summary>All of them.</summary>
    public static readonly KeyBinding[] All = [Menu, Lock, Map, Range, Sight];
}
