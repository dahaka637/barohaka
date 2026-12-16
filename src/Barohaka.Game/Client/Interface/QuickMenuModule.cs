using Barohaka.Core.Settings;
using Barohaka.Input;
using Barohaka.Localization;
using Barohaka.Rendering;
using Barohaka.Runtime;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Barohaka.Interface;

/// <summary>
/// The quick options: the vision's key (F4) opens them while the free camera is off. A window in the mod's own look (the
/// spawn menu's kit) with the options changed in play, by section in two columns, saved like the settings tab: a click
/// flips a switch or steps a value forward, a right click steps it back. The key, Escape, the close button or a click
/// outside close it. The character neither moves nor uses its hands while it is open (the game's hotbar keys still
/// work); the game goes on (it never pauses).
/// </summary>
internal sealed class QuickMenuModule(ClientContext context) : Module, IGuiLayer
{
    /// <summary>How long the mouse rests on an option before its hint shows, seconds.</summary>
    private const double HintDelay = 0.45;

    private readonly QuickOptions options = new(context);
    private readonly Ui ui = new(context.TextCache);
    private GUICustomComponent? root;
    private Binding? key;
    private Level? openedIn;
    private int[]? columnOf;

    private readonly List<(Box Box, string Title)> headings = [];
    private readonly List<(Box Box, QuickOption Option)> rows = [];

    private string? hint, hintShown;
    private double hintSince;

    private int textVersion = -1;
    private string textKey = "", title = "", keys = "", more = "";
    private Vector2 titleSize;

    public override string Name => "quick";

    public override bool IsWanted(BarohakaSettings settings) => settings.General.Vision && !settings.General.FreeCamera;

    internal bool IsOpen => root is { Visible: true };

    protected internal override void OnDisable()
    {
        Close();
        if (root is not null)
        {
            root.RectTransform.Parent = null;
        }
        root = null;
    }

    protected internal override void OnRoundChanged() => Close();

    /// <summary>Every frame, before the game's GUI: the key, and while open the window's own logic.</summary>
    public void AddToGuiUpdateList()
    {
        key = Binding.Track(key, context.Settings.Current.Camera.ToggleBinding);
        bool pressed = key.Pressed();
        bool playing = Screen.Selected == GameMain.GameScreen && !GUI.PauseMenuOpen && !GUI.SettingsMenuOpen;
        if (!IsOpen)
        {
            if (!pressed || !playing || InputGuard.Blocked)
            {
                return;
            }
            Open();
        }
        else if (!playing || Level.Loaded != openedIn || pressed && !InputGuard.Typing || PlayerInput.KeyHit(Keys.Escape))
        {
            Close();
            return;
        }
        Character.DisableControls = true;
        try
        {
            if (!Update())
            {
                Close();
                return;
            }
        }
        catch (Exception e)
        {
            // A failing window closes (giving the keys back) before it reaches the breaker.
            Close();
            context.ReportFailure(this, e);
            return;
        }
        root!.AddToGUIUpdateList();
    }

    private void Open()
    {
        // The whole screen, so the game's GUI under it takes no click; drawn over everything else of the mod.
        root ??= new GUICustomComponent(new RectTransform(Vector2.One, GUI.Canvas), (sb, _) => Ui.Opaque(sb, Paint, Name)) { CanBeFocused = true };
        root.Visible = true;
        openedIn = Level.Loaded;
        ui.Forget();
        hint = hintShown = null;
        InputGuard.Window = this;
    }

    private void Close()
    {
        if (root is not null)
        {
            root.Visible = false;
        }
        if (InputGuard.Window == this)
        {
            InputGuard.Window = null;
        }
    }

    // ---- Layout -----------------------------------------------------------------------------------------------------

    private readonly record struct Frame(Box Window, Box Header, Box Close, Box Keys, Box Footer);

    /// <summary>The window centred, the sections in two columns (each to the shorter one, in order), every row's box.</summary>
    private Frame Lay()
    {
        RefreshTexts();
        float s = ui.S, pad = 26f * s, rowHeight = 30f * s, headingHeight = 28f * s, sectionGap = 16f * s, columnGap = 36f * s;
        QuickOptions.Section[] sections = options.Sections;
        if (columnOf is null)
        {
            columnOf = new int[sections.Length];
            int[] filled = new int[2];
            for (int i = 0; i < sections.Length; i++)
            {
                columnOf[i] = filled[0] <= filled[1] ? 0 : 1;
                filled[columnOf[i]] += sections[i].Options.Length + 1;
            }
        }
        float[] height = new float[2];
        for (int i = 0; i < sections.Length; i++)
        {
            height[columnOf[i]] += (height[columnOf[i]] > 0f ? sectionGap : 0f) + headingHeight + sections[i].Options.Length * rowHeight;
        }
        float width = MathF.Min(GameMain.GraphicsWidth * 0.94f, 2f * 370f * s + columnGap + 2f * pad);
        float columnWidth = (width - 2f * pad - columnGap) / 2f;
        float headerHeight = 40f * s, footerHeight = 22f * s;
        float windowHeight = MathF.Min(GameMain.GraphicsHeight * 0.94f, 20f * s + headerHeight + 18f * s + MathF.Max(height[0], height[1]) + 18f * s + footerHeight + 18f * s);
        var window = new Box((GameMain.GraphicsWidth - width) / 2f, (GameMain.GraphicsHeight - windowHeight) / 2f, width, windowHeight);
        var (header, rest) = window.Inset(pad, 20f * s).SplitTop(headerHeight, 18f * s);
        var (footer, body) = rest.SplitBottom(footerHeight, 18f * s);
        var (close, beside) = header.SplitRight(header.H);
        var (_, keysBox) = beside.SplitLeft(titleSize.X, 24f * s);

        headings.Clear();
        rows.Clear();
        float[] y = [body.Y, body.Y];
        for (int i = 0; i < sections.Length; i++)
        {
            int column = columnOf[i];
            float x = body.X + column * (columnWidth + columnGap);
            if (y[column] > body.Y)
            {
                y[column] += sectionGap;
            }
            headings.Add((new Box(x, y[column], columnWidth, headingHeight), sections[i].Title));
            y[column] += headingHeight;
            foreach (QuickOption option in sections[i].Options)
            {
                rows.Add((new Box(x, y[column], columnWidth, rowHeight), option));
                y[column] += rowHeight;
            }
        }
        return new Frame(window, header, close.Inset(8f * s), keysBox, footer);
    }

    // ---- Update -----------------------------------------------------------------------------------------------------

    /// <summary>The clicks of this frame; false when the window is to close (its button, or a click outside it).</summary>
    private bool Update()
    {
        // The mouse is the window's unless a game dialog is over it (last frame's answer, which holds while a button is held).
        ui.Read(GUI.MouseOn is null || GUI.IsMouseOn(root));
        Frame f = Lay();
        hint = null;
        if (ui.Clicked(f.Close))
        {
            return false;
        }
        bool back = PlayerInput.SecondaryMouseButtonClicked();
        foreach (var (box, option) in rows)
        {
            if (ui.Clicked(box))
            {
                options.Click(option, 1);
            }
            else if (back && ui.Over(box))
            {
                options.Click(option, -1);
            }
            if (ui.Over(box) && Texts.Get(option.Key + ".tooltip") is var tooltip && tooltip != option.Key + ".tooltip")
            {
                hint = tooltip;
            }
        }
        if (hint != hintShown)
        {
            hintShown = hint;
            hintSince = Timing.TotalTime;
        }
        return !ui.Clicked(new Box(0f, 0f, GameMain.GraphicsWidth, GameMain.GraphicsHeight)) || f.Window.Contains(ui.Mouse);
    }

    // ---- Drawing ----------------------------------------------------------------------------------------------------

    private void Paint(SpriteBatch sb)
    {
        Frame f = Lay();
        float s = ui.S, line = ui.Line;
        BarohakaSettings settings = context.Settings.Current;
        Draw.Fill(sb, Vector2.Zero, new Vector2(GameMain.GraphicsWidth, GameMain.GraphicsHeight), Theme.Shadow * 0.4f);
        ui.Plate(sb, f.Window, Theme.Friendly, 0.92f);

        // Header: the title, the keys, the close button; a hairline under it.
        Draw.Text(sb, GUIStyle.SubHeadingFont, title, new Vector2(f.Header.X, f.Header.Center.Y), Theme.Friendly, new Vector2(0f, 0.5f), titleSize);
        ui.Label(sb, keys, new Vector2(f.Keys.Right, f.Header.Center.Y), Theme.Ink * 0.45f, new Vector2(1f, 0.5f), f.Keys.W);
        bool overClose = ui.Over(f.Close);
        Color cross = overClose ? Theme.Hostile : Theme.Ink * 0.6f;
        Box x = f.Close.Inset(f.Close.W * 0.28f);
        Draw.Line(sb, x.Min, x.Max, cross, line * 1.4f, shadow: false);
        Draw.Line(sb, new Vector2(x.X, x.Bottom), new Vector2(x.Right, x.Y), cross, line * 1.4f, shadow: false);
        Draw.Brackets(sb, f.Close.Min, f.Close.Max, 5f * s, cross * (overClose ? 1f : 0.6f), line);
        float under = f.Header.Bottom + 9f * s;
        Draw.Line(sb, new Vector2(f.Window.X + 14f * s, under), new Vector2(f.Window.Right - 14f * s, under), Theme.Friendly * 0.22f, line, shadow: false);

        foreach (var (box, heading) in headings)
        {
            ui.Heading(sb, box, Texts.Get(heading).ToUpperInvariant());
        }
        foreach (var (box, option) in rows)
        {
            if (ui.Over(box))
            {
                Draw.Fill(sb, box.Min, box.Max, Theme.Ink * 0.08f);
            }
            // The label gets what its control leaves (a switch is narrow, a value or the reset button wider).
            float room = box.W - 16f * s - options.ControlWidth(option, settings, s) - 14f * s;
            ui.Label(sb, Texts.Get(option.Key), new Vector2(box.X + 8f * s, box.Center.Y), Theme.Ink * 0.9f, new Vector2(0f, 0.5f), room);
            options.DrawControl(sb, option, settings, box.Right - 8f * s, box.Center.Y, s, line);
        }

        float top = f.Footer.Y - 8f * s;
        Draw.Line(sb, new Vector2(f.Window.X + 14f * s, top), new Vector2(f.Window.Right - 14f * s, top), Theme.Friendly * 0.12f, line, shadow: false);
        ui.Label(sb, more, new Vector2(f.Footer.X, f.Footer.Center.Y), Theme.Ink * 0.5f, new Vector2(0f, 0.5f), f.Footer.W);

        if (hintShown is { Length: > 0 } text && Timing.TotalTime - hintSince >= HintDelay)
        {
            ui.Tooltip(sb, text);
        }
    }

    private void RefreshTexts()
    {
        int version = Rendering.TextCache.LayoutVersion(ui.S);
        string bound = context.Settings.Current.Camera.ToggleBinding;
        if (textVersion == version && textKey == bound)
        {
            return;
        }
        textVersion = version;
        textKey = bound;
        title = Texts.Get("quick.title").ToUpperInvariant();
        titleSize = GUIStyle.SubHeadingFont.MeasureString(title);
        keys = Texts.Localizer.Format("quick.keys", bound);
        // Where the rest is: the special edition's own tab, or the game's Mod settings (docs/adr/0015).
        more = Texts.Get(Edition.Special ? "quick.more" : "quick.more.mod");
    }
}
