using Barohaka.Core.Settings;
using Barotrauma;
using Microsoft.Xna.Framework;
using XnaKeys = Microsoft.Xna.Framework.Input.Keys;

namespace Barohaka.Client.Platform.Settings;

/// <summary>
/// The mod's page built with the game's public widgets, laid out as the Settings menu lays its own (no reflection into
/// the menu): headings, sliders with their value, and key rows that wait for a key when clicked, as the game's Controls
/// tab does. Every change goes to the pending copy.
/// </summary>
internal sealed class SettingsForm(ModSettings pending, Texts texts)
{
    private readonly List<(GUIButton Button, KeyBinding Binding)> keyButtons = [];
    private (GUIButton Button, KeyBinding Binding)? capturing;
    private bool captureFresh;
    private XnaKeys? loneModifier;

    /// <summary>True while a key button waits for a key.</summary>
    public bool Capturing => capturing is not null;

    /// <summary>Reads the key being captured every frame while <paramref name="content"/> is shown (inside the game's GUI update: nothing escapes).</summary>
    public void Attach(GUIComponent content, Action<Exception> report) =>
        _ = new GUICustomComponent(new RectTransform(Vector2.Zero, content.RectTransform), onUpdate: (_, _) =>
        {
            try
            {
                Capture();
            }
            catch (Exception e)
            {
                report(e);
            }
        });

    public void Label(GUILayoutGroup parent, string key) => _ = new GUITextBlock(Row(parent), texts.Get(key), null, GUIStyle.SubHeadingFont);

    public static void Spacer(GUILayoutGroup parent) => _ = new GUIFrame(new RectTransform(new Vector2(1f, 0.03f), parent.RectTransform, Anchor.CenterLeft), null);

    /// <summary>A slider from <paramref name="min"/> to <paramref name="max"/> in <paramref name="steps"/>, its value beside it.</summary>
    public void Slide(GUILayoutGroup parent, string key, float min, float max, int steps, float value, Action<float> set)
    {
        _ = new GUITextBlock(Row(parent), texts.Get(key), null, GUIStyle.SmallFont);
        var line = new GUILayoutGroup(Row(parent), isHorizontal: true);
        var slider = new GUIScrollBar(new RectTransform(new Vector2(0.72f, 1f), line.RectTransform), 1f, null, "GUISlider")
        {
            Range = new Vector2(min, max),
            BarScrollValue = value,
            Step = 1f / (steps - 1),
            BarSize = 0.05f,
        };
        var label = new GUITextBlock(new RectTransform(new Vector2(0.28f, 1f), line.RectTransform), Text(value), null, null, Alignment.Center);
        slider.OnMoved = (bar, _) =>
        {
            label.Text = Text(bar.BarScrollValue);
            set(bar.BarScrollValue);
            return true;
        };

        static string Text(float v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Every key, one row each, with repeated keys in red.</summary>
    public void Keys(GUILayoutGroup parent)
    {
        foreach (KeyBinding binding in KeyBindings.All)
        {
            var row = new GUILayoutGroup(Row(parent), isHorizontal: true) { Stretch = true };
            string tooltip = texts.Get("settings.keys.tooltip");
            _ = new GUITextBlock(new RectTransform(new Vector2(0.55f, 1f), row.RectTransform), texts.Get(LabelKey(binding)), null, GUIStyle.SmallFont) { ToolTip = tooltip };
            var button = new GUIButton(new RectTransform(new Vector2(0.45f, 1f), row.RectTransform), Shown(binding), Alignment.Center, "GUITextBoxNoIcon") { ToolTip = tooltip };
            button.OnClicked = (_, _) =>
            {
                StartCapture(button, binding);
                return true;
            };
            keyButtons.Add((button, binding));
        }
        MarkRepeatedKeys();
    }

    /// <summary>Stops waiting for a key (the menu closed or the page went away).</summary>
    public void StopCapture()
    {
        if (capturing is { } current)
        {
            current.Button.Selected = false;
            current.Button.Text = Shown(current.Binding);
        }
        capturing = null;
        loneModifier = null;
    }

    private static RectTransform Row(GUILayoutGroup parent) => new(new Vector2(1f, 0.06f), parent.RectTransform, Anchor.CenterLeft);

    private string Shown(KeyBinding binding) => binding.Get(pending) ?? binding.Default;

    private static string LabelKey(KeyBinding binding) => binding.Id switch
    {
        "menu" => "settings.key.menu.public",
        "lock" => "settings.key.lock",
        "map" => "settings.key.map",
        "range" => "settings.key.range",
        _ => "settings.key.sight",
    };

    private void StartCapture(GUIButton button, KeyBinding binding)
    {
        bool again = capturing is { } current && current.Button == button;
        StopCapture();
        if (again)
        {
            return; // a second click on the same button gives up
        }
        (capturing, captureFresh, loneModifier) = ((button, binding), true, null);
        button.Selected = true;
        button.Text = texts.Get("settings.keys.press");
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
            (key, held) = (lone.ToString(), KeyModifiers.None); // a modifier pressed and let go alone: the modifier itself
        }
        if (key is null)
        {
            // A click elsewhere gives up; a click on the waiting button is its own (a second click gives up there).
            if ((PlayerInput.PrimaryMouseButtonClicked() || PlayerInput.SecondaryMouseButtonClicked()) && !current.Button.Rect.Contains(PlayerInput.MousePosition))
            {
                StopCapture();
            }
            return;
        }
        current.Binding.Set(pending, new KeyChord(held, key).ToString());
        StopCapture();
        MarkRepeatedKeys();
    }

    private static bool IsModifier(XnaKeys key) => key is XnaKeys.LeftControl or XnaKeys.RightControl or XnaKeys.LeftShift or XnaKeys.RightShift
        or XnaKeys.LeftAlt or XnaKeys.RightAlt;

    /// <summary>A key given to two of the mod's actions shows in red on both (both would act on it).</summary>
    private void MarkRepeatedKeys()
    {
        foreach (var (button, binding) in keyButtons)
        {
            string mine = Shown(binding);
            bool repeated = keyButtons.Count(other => string.Equals(Shown(other.Binding), mine, StringComparison.OrdinalIgnoreCase)) > 1;
            button.TextColor = repeated ? GUIStyle.Red : GUIStyle.TextColorNormal;
        }
    }
}
