using Barohaka.Client.Platform;
using Barohaka.Client.Platform.Input;
using Barohaka.Client.Presentation;
using Barohaka.Core.Settings;

namespace Barohaka.Client.Features.Interface;

/// <summary>
/// The quick options' key rows: a click waits for a key (<see cref="KeyCapture"/>), the next key sets it in the settings
/// the Mod settings page shows too, Escape or a click elsewhere gives up, a click on it again too.
/// </summary>
internal sealed class QuickKeys(ClientContext context)
{
    private readonly KeyCapture capture = new();

    /// <summary>The key option waiting for a key, or null.</summary>
    public QuickOption? Capturing { get; private set; }

    /// <summary>A click on a key option: it waits for a key; clicked again, it gives up. A right click does nothing.</summary>
    public void Click(QuickOption option, int direction)
    {
        bool again = Capturing == option;
        Stop();
        if (!again && direction > 0)
        {
            Capturing = option;
            capture.Start();
        }
    }

    /// <summary>This frame's reading while a key is awaited on <paramref name="row"/>; true while it still waits.</summary>
    public bool Read(Box row)
    {
        if (Capturing is not { Binding: { } binding })
        {
            return false;
        }
        string? chord = capture.Read(row.Contains, out bool cancelled);
        if (chord is not null)
        {
            context.ChangeSettings(settings => binding.Set(settings, chord));
        }
        if (chord is not null || cancelled)
        {
            Stop();
            return false;
        }
        return true;
    }

    public void Stop()
    {
        Capturing = null;
        capture.Stop();
    }

    /// <summary>What a key option shows: its key, or the prompt while it waits.</summary>
    public string Text(QuickOption option) => Capturing == option ? context.Texts.Get("settings.keys.press") : context.Keys.NameOf(option.Binding!);

    /// <summary>True when another of the mod's keys is set to the same chord (both would act on it).</summary>
    public static bool Repeated(KeyBinding binding, ModSettings settings)
    {
        string mine = binding.Get(settings) ?? binding.Default;
        return KeyBindings.All.Count(other => string.Equals(other.Get(settings) ?? other.Default, mine, StringComparison.OrdinalIgnoreCase)) > 1;
    }
}
