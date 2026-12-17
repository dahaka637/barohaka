using Barohaka.Client.Platform;
using Barohaka.Client.Platform.Input;
using Barohaka.Client.Presentation;
using Barohaka.Core.Runtime;
using Barohaka.Core.Settings;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Barohaka.Client.Features.Interface;

/// <summary>
/// The quick options (G1): the menu's key (F4) opens a window drawn by the mod, in its own look, with the options changed
/// in play by section in two columns: a click flips a switch or steps a value forward, a right click steps it back, a
/// hint shows when the mouse rests. The key, Escape, the close button or a click outside close it; while a key is being
/// set, the next key is that key's and Escape or a click outside gives it up. The character neither moves nor uses its
/// hands while it is open (the mod's keys are held too); the game goes on, it never pauses. Built once.
/// </summary>
internal sealed class QuickWindowFeature(ClientContext context) : Feature, ITicked, IGuiLayer
{
    /// <summary>How long the mouse rests on an option before its hint shows, seconds.</summary>
    private const double HintDelay = 0.45;

    private readonly QuickOptions options = new(context);
    private readonly List<(Box Box, string Title)> headings = [];
    private readonly List<(Box Box, QuickOption Option)> rows = [];
    private UiKit? ui;
    private GUICustomComponent? root;
    private Level? openedIn;
    private int[]? columnOf;
    private string? hint, hintShown;
    private bool toggle;
    private double hintSince;

    public override string Name => "quick";

    public override bool IsWanted(ModSettings settings) => true;

    private bool IsOpen => root is { Visible: true };

    protected internal override void OnDisable()
    {
        Close();
        if (root is not null)
        {
            root.RectTransform.Parent = null;
        }
        root = null;
    }

    protected internal override void OnPaused() => Close();

    protected internal override void OnRoundChanged() => Close();

    /// <summary>The key's press, once per tick (the GUI runs every frame, also while a single-player game is paused).</summary>
    public void Tick(ClientContext context, float deltaTime) => toggle |= context.Keys.Pressed(KeyBindings.Menu);

    /// <summary>Every frame, after the game's GUI list: the key, and while open the window's own logic.</summary>
    public void AddToGuiUpdateList()
    {
        bool pressed = toggle;
        toggle = false;
        bool playing = Screen.Selected == GameMain.GameScreen && !GUI.PauseMenuOpen && !GUI.SettingsMenuOpen && Character.Controlled is not null;
        if (!IsOpen)
        {
            if (!pressed || !playing || InputGuard.Typing)
            {
                return; // never over a chat box being typed in (a mouse-bound key gets through while typing)
            }
            Open();
        }
        else if (!playing || Level.Loaded != openedIn || options.Keys.Capturing is null && (pressed || PlayerInput.KeyHit(Keys.Escape)))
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
        catch
        {
            Close(); // a failing window closes, giving the keys back, before the breaker counts it
            throw;
        }
        root!.AddToGUIUpdateList();
    }

    private void Open()
    {
        ui ??= new UiKit(context.Hud.Pen, context.Hud.Texts);
        // The whole screen, so the game's GUI under it takes no click; drawn over everything else of the mod.
        root ??= new GUICustomComponent(new RectTransform(Vector2.One, GUI.Canvas), (sb, _) => Draw(sb)) { CanBeFocused = true };
        root.Visible = true;
        openedIn = Level.Loaded;
        ui.Forget();
        hint = hintShown = null;
        context.Keys.WindowOpen = true;
    }

    /// <summary>The game draws the window without a guard: a failure closes it and counts against the breaker, never reaching the game.</summary>
    private void Draw(SpriteBatch sb)
    {
        try
        {
            ui!.Opaque(sb, Paint);
        }
        catch (Exception e)
        {
            Close();
            context.Report(this, e);
        }
    }

    private void Close()
    {
        options.Keys.Stop();
        if (root is not null)
        {
            root.Visible = false;
        }
        context.Keys.WindowOpen = false;
    }

    private readonly record struct Frame(Box Window, Box Header, Box Close, Box Keys, Box Footer);

    /// <summary>The window centred, the sections in two columns (each to the shorter one, in order), every row's box.</summary>
    private Frame Lay(out string title, out Vector2 titleSize)
    {
        float s = ui!.S, pad = 26f * s, rowHeight = 30f * s, headingHeight = 28f * s, sectionGap = 16f * s, columnGap = 36f * s;
        title = context.Texts.Get("quick.title").ToUpperInvariant();
        titleSize = GUIStyle.SubHeadingFont.MeasureString(title);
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
        float left = 0f, right = 0f;
        for (int i = 0; i < sections.Length; i++)
        {
            float add = headingHeight + sections[i].Options.Length * rowHeight;
            if (columnOf[i] == 0)
            {
                left += (left > 0f ? sectionGap : 0f) + add;
            }
            else
            {
                right += (right > 0f ? sectionGap : 0f) + add;
            }
        }
        float width = MathF.Min(GameMain.GraphicsWidth * 0.94f, 2f * 370f * s + columnGap + 2f * pad);
        float columnWidth = (width - 2f * pad - columnGap) / 2f, headerHeight = 40f * s, footerHeight = 22f * s;
        float windowHeight = MathF.Min(GameMain.GraphicsHeight * 0.94f, 20f * s + headerHeight + 18f * s + MathF.Max(left, right) + 18f * s + footerHeight + 18f * s);
        var window = new Box((GameMain.GraphicsWidth - width) / 2f, (GameMain.GraphicsHeight - windowHeight) / 2f, width, windowHeight);
        var (header, rest) = window.Inset(pad, 20f * s).SplitTop(headerHeight, 18f * s);
        var (footer, body) = rest.SplitBottom(footerHeight, 18f * s);
        var (close, beside) = header.SplitRight(header.H);
        var (_, keys) = beside.SplitLeft(titleSize.X, 24f * s);
        headings.Clear();
        rows.Clear();
        float leftY = body.Y, rightY = body.Y;
        for (int i = 0; i < sections.Length; i++)
        {
            ref float y = ref columnOf[i] == 0 ? ref leftY : ref rightY;
            float x = body.X + columnOf[i] * (columnWidth + columnGap);
            y += y > body.Y ? sectionGap : 0f;
            headings.Add((new Box(x, y, columnWidth, headingHeight), sections[i].Title));
            y += headingHeight;
            foreach (QuickOption option in sections[i].Options)
            {
                rows.Add((new Box(x, y, columnWidth, rowHeight), option));
                y += rowHeight;
            }
        }
        return new Frame(window, header, close.Inset(8f * s), keys, footer);
    }

    /// <summary>The clicks of this frame; false when the window is to close (its button, or a click outside it).</summary>
    private bool Update()
    {
        // The mouse is the window's unless a game dialog is over it.
        ui!.Read(GUI.MouseOn is null || GUI.IsMouseOn(root));
        Frame f = Lay(out _, out _);
        hint = null;
        if (ui.Clicked(f.Close))
        {
            return false;
        }
        if (options.Keys.Capturing is { } waiting)
        {
            // A key is awaited: the next key sets it, Escape or a click elsewhere gives up, a click on it again too.
            Box row = rows.Find(r => r.Option == waiting).Box;
            if (options.Keys.Read(row) && ui.Clicked(row))
            {
                options.Keys.Stop();
            }
            ui.Clicked(new Box(0f, 0f, GameMain.GraphicsWidth, GameMain.GraphicsHeight)); // the click is the capture's, nobody else's
            return true;
        }
        bool back = PlayerInput.SecondaryMouseButtonClicked();
        foreach (var (box, option) in rows)
        {
            bool onTrack = false;
            if (option.Steps is not null)
            {
                // A slider: a press on its track sets it and a drag moves it; a click on its label steps it.
                var track = options.Track(option, box.Right - 8f * ui.S, ui.S);
                var grip = new Box(track.From - 10f * ui.S, box.Y, track.To - track.From + 20f * ui.S, box.H);
                if (ui.Dragging(grip))
                {
                    options.SlideTo(option, ui.Mouse.X, track);
                }
                onTrack = ui.PressedIn(grip);
            }
            if (onTrack)
            {
                ui.Clicked(box); // the press that set it is no step as well
            }
            else if (ui.Clicked(box))
            {
                options.Click(option, 1);
            }
            if (back && ui.Over(box))
            {
                options.Click(option, -1);
            }
            string tip = option.Binding is not null ? "settings.keys.tooltip" : option.Key + ".tooltip";
            if (ui.Over(box) && context.Texts.Get(tip) is var tooltip && tooltip != tip)
            {
                hint = tooltip;
            }
        }
        if (hint != hintShown)
        {
            (hintShown, hintSince) = (hint, Timing.TotalTime);
        }
        // A click outside is a press outside: a drag that started in the window (a slider) may end anywhere.
        return !ui.Clicked(new Box(0f, 0f, GameMain.GraphicsWidth, GameMain.GraphicsHeight)) || ui.PressedIn(f.Window);
    }

    private void Paint(SpriteBatch sb)
    {
        UiKit kit = ui!;
        Pen pen = kit.Pen;
        Frame f = Lay(out string title, out Vector2 titleSize);
        float s = kit.S, line = kit.Line;
        ModSettings settings = context.Settings;
        pen.Fill(sb, Vector2.Zero, new Vector2(GameMain.GraphicsWidth, GameMain.GraphicsHeight), Theme.Shadow * 0.4f);
        kit.Plate(sb, f.Window, Theme.Friendly, 0.92f);
        pen.Text(sb, GUIStyle.SubHeadingFont, title, new Vector2(f.Header.X, f.Header.Center.Y), Theme.Friendly, new Vector2(0f, 0.5f), titleSize);
        kit.Label(sb, context.Texts.Format("quick.keys", context.Keys.NameOf(KeyBindings.Menu)), new Vector2(f.Keys.Right, f.Header.Center.Y), Theme.Ink * 0.45f,
            new Vector2(1f, 0.5f), f.Keys.W);
        bool overClose = kit.Over(f.Close);
        Color cross = overClose ? Theme.Hostile : Theme.Ink * 0.6f;
        Box x = f.Close.Inset(f.Close.W * 0.28f);
        pen.Line(sb, x.Min, x.Max, cross, line * 1.4f, shadow: false);
        pen.Line(sb, new Vector2(x.X, x.Bottom), new Vector2(x.Right, x.Y), cross, line * 1.4f, shadow: false);
        pen.Brackets(sb, f.Close.Min, f.Close.Max, 5f * s, cross * (overClose ? 1f : 0.6f), line);
        float under = f.Header.Bottom + 9f * s;
        pen.Line(sb, new Vector2(f.Window.X + 14f * s, under), new Vector2(f.Window.Right - 14f * s, under), Theme.Friendly * 0.22f, line, shadow: false);
        foreach (var (box, heading) in headings)
        {
            kit.Heading(sb, box, context.Texts.Get(heading).ToUpperInvariant());
        }
        foreach (var (box, option) in rows)
        {
            if (kit.Over(box))
            {
                pen.Fill(sb, box.Min, box.Max, Theme.Ink * 0.08f);
            }
            // The label gets what its control leaves.
            float room = box.W - 16f * s - options.ControlWidth(option, settings, s) - 14f * s;
            kit.Label(sb, context.Texts.Get(option.Key), new Vector2(box.X + 8f * s, box.Center.Y), Theme.Ink * 0.9f, new Vector2(0f, 0.5f), room);
            options.DrawControl(sb, pen, option, settings, box.Right - 8f * s, box.Center.Y, s, line);
        }
        float top = f.Footer.Y - 8f * s;
        pen.Line(sb, new Vector2(f.Window.X + 14f * s, top), new Vector2(f.Window.Right - 14f * s, top), Theme.Friendly * 0.12f, line, shadow: false);
        kit.Label(sb, context.Texts.Get("quick.more.mod"), new Vector2(f.Footer.X, f.Footer.Center.Y), Theme.Ink * 0.5f, new Vector2(0f, 0.5f), f.Footer.W);
        if (hintShown is { Length: > 0 } text && Timing.TotalTime - hintSince >= HintDelay)
        {
            kit.Tooltip(sb, text);
        }
    }
}
