using System.Reflection;
using Barohaka.Core.Settings;
using Barohaka.Localization;
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;
using XnaKeys = Microsoft.Xna.Framework.Input.Keys;

namespace Barohaka.Interface;

/// <summary>
/// The game's own settings widgets (the Settings menu's helpers, so they look native) over a pending copy of Barohaka's
/// settings: headings, ticks, sliders, choices, and key rows that wait for a key when clicked, as the game's Controls tab
/// does. Every change goes to the copy and is reported through <c>changed</c>; the owner decides when the copy is saved.
/// Shared by the special edition's settings tab and the public edition's Mod settings page (docs/adr/0015).
/// </summary>
internal sealed class SettingsForm(BarohakaSettings pending, Action changed)
{
    private static readonly Type? Menu = AccessTools.TypeByName("Barotrauma.SettingsMenu");

    private readonly List<(GUIButton Button, KeyBinding Binding)> keyButtons = [];
    private (GUIButton Button, KeyBinding Binding)? capturing;
    private bool captureFresh;
    private XnaKeys? loneModifier;

    /// <summary>The menu's helpers the form calls; the game tests check them.</summary>
    internal static IEnumerable<(string Name, MemberInfo? Member, string? Postfix)> Targets()
    {
        yield return ("SettingsMenu.Tickbox", Menu is null ? null : AccessTools.Method(Menu, "Tickbox"), null);
        yield return ("SettingsMenu.Slider", Menu is null ? null : AccessTools.Method(Menu, "Slider"), null);
        yield return ("SettingsMenu.Dropdown", Menu is null ? null : AccessTools.Method(Menu, "Dropdown"), null);
        yield return ("SettingsMenu.Label", Menu is null ? null : AccessTools.Method(Menu, "Label"), null);
        yield return ("SettingsMenu.Spacer", Menu is null ? null : AccessTools.Method(Menu, "Spacer"), null);
    }

    /// <summary>The copy the widgets edit.</summary>
    public BarohakaSettings Pending => pending;

    /// <summary>Reads the key being captured every frame while <paramref name="content"/> is shown.</summary>
    public void Attach(GUIComponent content) =>
        _ = new GUICustomComponent(new RectTransform(Vector2.Zero, content.RectTransform), onUpdate: (_, _) =>
        {
            // Inside the game's GUI update: nothing may escape into it.
            try
            {
                Capture();
            }
            catch (Exception e)
            {
                Barohaka.Diagnostics.Log.Error("settings", e);
            }
        });

    public void Label(GUILayoutGroup parent, string key) =>
        AccessTools.Method(Menu, "Label").Invoke(null, [parent, (LocalizedString)Texts.Get(key), GUIStyle.SubHeadingFont]);

    public void Spacer(GUILayoutGroup parent) => AccessTools.Method(Menu, "Spacer").Invoke(null, [parent, 0.03f]);

    public void Tick(GUILayoutGroup parent, string key, bool value, Action<bool> set) =>
        AccessTools.Method(Menu, "Tickbox").Invoke(null, [parent, (LocalizedString)Texts.Get(key), (LocalizedString)Texts.Get(key + ".tooltip"), value, Edit(set)]);

    public void Slide(GUILayoutGroup parent, string key, float min, float max, int steps, float value, Action<float> set)
    {
        Label(parent, key);
        Func<float, string> text = v => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        AccessTools.Method(Menu, "Slider").Invoke(null, [parent, new Vector2(min, max), steps, text, value, Edit(set), null]);
    }

    public void Choice<T>(GUILayoutGroup parent, string key, IReadOnlyList<T> values, T value, Action<T> set, Func<T, string> name)
    {
        Label(parent, key);
        Func<T, LocalizedString> text = v => name(v);
        AccessTools.Method(Menu, "Dropdown").MakeGenericMethod(typeof(T)).Invoke(null, [parent, text, null, values, value, Edit(set)]);
    }

    /// <summary>Every key of <paramref name="bindings"/>, one row each, with repeated keys in red.</summary>
    public void Keys(GUILayoutGroup parent, IEnumerable<KeyBinding> bindings)
    {
        foreach (KeyBinding binding in bindings)
        {
            KeyRow(parent, binding);
        }
        MarkRepeatedKeys();
    }

    /// <summary>Stops waiting for a key (the menu closed or the page went away).</summary>
    public void StopCapture()
    {
        if (capturing is { } current)
        {
            current.Button.Selected = false;
            current.Button.Text = current.Binding.Get(pending);
        }
        capturing = null;
        loneModifier = null;
    }

    /// <summary>A key's label: the public edition's F4 opens the quick options alone (it has no free camera).</summary>
    private static string LabelKey(string id) => !Edition.Special && id == "menu" ? "settings.key.menu.public" : $"settings.key.{id}";

    /// <summary>Wraps a setter so the owner knows the copy changed.</summary>
    private Action<T> Edit<T>(Action<T> set) => value =>
    {
        set(value);
        changed();
    };

    /// <summary>A key's row: its name, and a button showing the key that waits for a new one when clicked (as the game's Controls tab).</summary>
    private void KeyRow(GUILayoutGroup parent, KeyBinding binding)
    {
        var row = new GUILayoutGroup(new RectTransform(new Vector2(1f, 0.06f), parent.RectTransform, Anchor.CenterLeft), isHorizontal: true) { Stretch = true };
        string tooltip = Texts.Get("settings.keys.tooltip");
        _ = new GUITextBlock(new RectTransform(new Vector2(0.55f, 1f), row.RectTransform), (LocalizedString)Texts.Get(LabelKey(binding.Id)), null, GUIStyle.SmallFont)
        {
            ToolTip = tooltip,
        };
        var button = new GUIButton(new RectTransform(new Vector2(0.45f, 1f), row.RectTransform), binding.Get(pending), Alignment.Center, "GUITextBoxNoIcon")
        {
            ToolTip = tooltip,
        };
        button.OnClicked = (_, _) =>
        {
            StartCapture(button, binding);
            return true;
        };
        keyButtons.Add((button, binding));
    }

    private void StartCapture(GUIButton button, KeyBinding binding)
    {
        bool again = capturing is { } current && current.Button == button;
        StopCapture();
        if (again)
        {
            return; // a second click on the same button gives up
        }
        capturing = (button, binding);
        captureFresh = true;
        loneModifier = null;
        button.Selected = true;
        button.Text = Texts.Get("settings.keys.press");
    }

    /// <summary>
    /// The next key while a button waits: a key with the modifiers held ("Ctrl+L"), a modifier alone once released
    /// ("LeftAlt"), or the middle, fourth or fifth mouse button. Escape, or a left or right click elsewhere, gives up.
    /// </summary>
    private void Capture()
    {
        if (capturing is not { } current)
        {
            return;
        }
        if (captureFresh)
        {
            captureFresh = false; // the click that started it
            return;
        }
        XnaKeys[] pressed = PlayerInput.GetKeyboardState.GetPressedKeys();
        if (pressed.Contains(XnaKeys.Escape))
        {
            StopCapture();
            return;
        }
        KeyModifiers held = Input.Binding.Held();
        string? key = pressed.Where(k => !IsModifier(k) && k != XnaKeys.None).Select(k => k.ToString()).FirstOrDefault()
            ?? (PlayerInput.MidButtonClicked() ? "MiddleMouse" : PlayerInput.Mouse4ButtonClicked() ? "Mouse4" : PlayerInput.Mouse5ButtonClicked() ? "Mouse5" : null);
        if (key is null && pressed.FirstOrDefault(IsModifier) is var modifier && IsModifier(modifier))
        {
            loneModifier = modifier;
            return;
        }
        if (key is null && loneModifier is { } lone)
        {
            key = lone.ToString(); // a modifier pressed and let go with nothing else: the modifier itself
            held = KeyModifiers.None;
        }
        if (key is null)
        {
            if (PlayerInput.PrimaryMouseButtonClicked() || PlayerInput.SecondaryMouseButtonClicked())
            {
                StopCapture();
            }
            return;
        }
        string chord = new KeyChord(held, key).ToString();
        Edit<string>(v => current.Binding.Set(pending, v))(chord);
        StopCapture();
        MarkRepeatedKeys();
    }

    private static bool IsModifier(XnaKeys key) => key is XnaKeys.LeftControl or XnaKeys.RightControl
        or XnaKeys.LeftShift or XnaKeys.RightShift or XnaKeys.LeftAlt or XnaKeys.RightAlt;

    /// <summary>A key given to two of Barohaka's actions shows in red on both (both would act on it).</summary>
    private void MarkRepeatedKeys()
    {
        foreach (var (button, binding) in keyButtons)
        {
            string mine = binding.Get(pending);
            bool repeated = keyButtons.Count(other => string.Equals(other.Binding.Get(pending), mine, StringComparison.OrdinalIgnoreCase)) > 1;
            button.TextColor = repeated ? GUIStyle.Red : GUIStyle.TextColorNormal;
        }
    }
}
