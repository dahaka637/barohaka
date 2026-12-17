using Barohaka.Core.Settings;

namespace Barohaka.Client.Platform.Input;

/// <summary>
/// The mod's keys, read once per tick by the runtime: each key's press edge, the press going to the chord that needs most
/// of the held modifiers (<see cref="KeyChord.Answers"/>). Features ask <see cref="Pressed"/>; none reads the keyboard itself.
/// A mod window that has the keys (the quick options) holds them all.
/// </summary>
internal sealed class KeyReader
{
    private readonly Dictionary<string, Binding> bindings = new(StringComparer.Ordinal);
    private readonly HashSet<string> pressed = new(StringComparer.Ordinal);
    private KeyChord[] inUse = [];

    /// <summary>True while a mod window has the keys.</summary>
    public bool WindowOpen { get; set; }

    /// <summary>One tick: every key's edge from <paramref name="settings"/> (re-read only when its text changes, so a held key is no new press).</summary>
    public void Update(ModSettings settings)
    {
        bool changed = false;
        foreach (KeyBinding key in KeyBindings.All)
        {
            string text = key.Get(settings) ?? key.Default;
            if (!bindings.TryGetValue(key.Id, out Binding? binding) || binding.Source != text)
            {
                bindings[key.Id] = Binding.Parse(text);
                changed = true;
            }
        }
        if (changed)
        {
            inUse = bindings.Values.Select(b => b.Chord).Where(c => c.Key.Length > 0).ToArray();
        }
        pressed.Clear();
        KeyModifiers held = Binding.Held();
        bool blocked = InputGuard.MenuOrUnfocused;
        bool typing = InputGuard.Typing;
        foreach (var (id, binding) in bindings)
        {
            // A mod window holds every key but its own (the menu's key closes the window it opened).
            if (binding.Pressed(held, inUse) && !blocked && !(WindowOpen && id != KeyBindings.Menu.Id) && !(typing && !binding.IsMouse))
            {
                pressed.Add(id);
            }
        }
    }

    /// <summary>True on the tick <paramref name="key"/> was pressed.</summary>
    public bool Pressed(KeyBinding key) => pressed.Contains(key.Id);

    /// <summary>The chord <paramref name="key"/> is set to, as the player reads it ("Ctrl+L").</summary>
    public string NameOf(KeyBinding key) => bindings.TryGetValue(key.Id, out Binding? binding) ? binding.Name : key.Default;
}
