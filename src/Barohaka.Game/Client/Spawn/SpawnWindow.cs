using Barohaka.Localization;
using Barohaka.Rendering;
using Barohaka.Runtime;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Barohaka.Spawn;

/// <summary>
/// The F3 window, drawn in the mod's own look: a dimmed screen, a dark bracketed plate with the title, the two tabs
/// (catalogue and loadouts), the keys and a close button; the shown page under them and a status line at the bottom.
/// Above everything, a pop-up list (a filter's choices) and the hint of what the mouse rests on. The whole window is one
/// component of the game's GUI (it takes the mouse from the game while open), with the text fields laid over it; its logic
/// runs once per frame from <see cref="Update"/>, before the game's GUI.
/// </summary>
internal sealed class SpawnWindow
{
    /// <summary>How long the mouse rests on something before its hint shows, seconds.</summary>
    private const double HintDelay = 0.45;

    private const int PopupRowsShown = 10;

    private readonly Ui ui;
    private readonly CatalogPage catalog;
    private readonly LoadoutPage loadouts;
    private readonly Action close;
    private GUICustomComponent? root;
    private bool showingLoadouts;
    private string status = "";

    private sealed record Popup(Box Anchor, List<(string Label, int Value)> Options, int Current, Action<int> Pick);

    private Popup? popup;
    private readonly Rows popupRows = new();

    // What the mouse rests on (this frame), what it rested on before and since when, and that text wrapped.
    private string? hint, hintShown;
    private double hintSince;

    private int textVersion = -1;
    private string title = "", catalogTab = "", loadoutTab = "", keys = "";
    private Vector2 titleSize;

    public SpawnWindow(ClientContext context, Action<ItemPrefab, int, bool> spawn, Action close)
    {
        ui = new Ui(context.TextCache);
        catalog = new CatalogPage(context, ui, this, spawn);
        loadouts = new LoadoutPage(ui, this);
        this.close = close;
    }

    public bool IsOpen => root is { Visible: true };

    public bool PopupOpen => popup is not null;

    /// <summary>The loadouts page, whose server answers are awaited even while the window is closed.</summary>
    public LoadoutPage Loadouts => loadouts;

    public void Open(string defaultStatus)
    {
        if (root is null)
        {
            Build();
        }
        root!.Visible = true;
        status = defaultStatus;
        popup = null;
        ui.Forget();
        ShowTab(showingLoadouts);
    }

    public void Close()
    {
        if (root is { Visible: true })
        {
            root.Visible = false;
            catalog.Show(false);
            loadouts.Show(false);
        }
        popup = null;
    }

    /// <summary>Takes the window off the game's GUI for good (the module stops); opening again builds it anew.</summary>
    public void Discard()
    {
        Close();
        if (root is not null)
        {
            root.RectTransform.Parent = null;
        }
        root = null;
    }

    /// <summary>A line for the player: in the status line while open, as a message on screen otherwise.</summary>
    public void SetStatus(string text)
    {
        status = text;
        if (!IsOpen)
        {
            GUI.AddMessage(text, Theme.Ink, 5f);
        }
    }

    /// <summary>Escape: closes the pop-up if one is open (true), else leaves the key to the window's owner.</summary>
    public bool Escape()
    {
        if (popup is null)
        {
            return false;
        }
        popup = null;
        return true;
    }

    private void Build()
    {
        // The window first, then the pages' text fields over it, then the layer with the pop-up and the hint over those.
        root = new GUICustomComponent(new RectTransform(Vector2.One, GUI.Canvas), (sb, _) => Painted(sb, DrawWindow)) { CanBeFocused = true };
        catalog.Attach(root);
        loadouts.Attach(root);
        _ = new GUICustomComponent(new RectTransform(Vector2.One, root.RectTransform), (sb, _) => Painted(sb, DrawTop)) { CanBeFocused = false };
    }

    private void ShowTab(bool loadoutsTab)
    {
        showingLoadouts = loadoutsTab;
        popup = null;
        catalog.Show(!loadoutsTab);
        loadouts.Show(loadoutsTab);
    }

    /// <summary>Puts the window's tree on the game's GUI for this frame.</summary>
    public void AddToGuiUpdateList() => root?.AddToGUIUpdateList();

    // ---- Layout -----------------------------------------------------------------------------------------------------

    private readonly record struct Frame(Box Window, Box Header, Box Page, Box Footer, Box CatalogTab, Box LoadoutTab, Box Keys, Box Close);

    private Frame Lay()
    {
        RefreshTexts();
        float s = ui.S;
        float width = MathF.Min(GameMain.GraphicsWidth * 0.92f, 1220f * s), height = MathF.Min(GameMain.GraphicsHeight * 0.88f, 800f * s);
        var window = new Box((GameMain.GraphicsWidth - width) / 2f, (GameMain.GraphicsHeight - height) / 2f, width, height);
        var (header, rest) = window.Inset(22f * s, 16f * s).SplitTop(42f * s, 16f * s);
        var (footer, page) = rest.SplitBottom(24f * s, 12f * s);
        var (closeBox, beside) = header.SplitRight(header.H);
        var (_, afterTitle) = beside.SplitLeft(titleSize.X, 30f * s);
        var (catalogBox, afterCatalog) = afterTitle.SplitLeft(ui.Need(catalogTab), 4f * s);
        var (loadoutBox, keysBox) = afterCatalog.SplitLeft(ui.Need(loadoutTab), 16f * s);
        return new Frame(window, header, page, footer, catalogBox, loadoutBox, keysBox, closeBox.Inset(8f * s));
    }

    // ---- Update -----------------------------------------------------------------------------------------------------

    public void Update()
    {
        // The mouse is the window's unless a game dialog (a message box, a context menu) is over it; the game finds what
        // is under the mouse in its GUI update, so this is last frame's answer, which holds while a button is held.
        ui.Read(GUI.MouseOn is null || GUI.IsMouseOn(root));
        hint = null;
        Frame f = Lay();

        // The pop-up is on top: it takes the clicks and the wheel first; a click outside it closes it.
        if (popup is { } open)
        {
            Box list = PopupBox(open);
            int visible = Math.Min(open.Options.Count, PopupRowsShown);
            popupRows.Update(ui, list, PopupBar(list), open.Options.Count, visible);
            for (int i = 0; i < visible && popupRows.First + i < open.Options.Count; i++)
            {
                if (ui.Clicked(PopupRow(list, i)))
                {
                    popup = null;
                    open.Pick(open.Options[popupRows.First + i].Value);
                    break;
                }
            }
            if (popup is not null && ui.Clicked(new Box(0f, 0f, GameMain.GraphicsWidth, GameMain.GraphicsHeight)))
            {
                popup = null;
            }
        }

        if (ui.Clicked(f.Close))
        {
            close();
            return;
        }
        if (ui.Clicked(f.CatalogTab) && showingLoadouts)
        {
            ShowTab(loadoutsTab: false);
        }
        if (ui.Clicked(f.LoadoutTab) && !showingLoadouts)
        {
            ShowTab(loadoutsTab: true);
        }
        if (PlayerInput.IsCtrlDown() && PlayerInput.KeyHit(Keys.F))
        {
            if (showingLoadouts)
            {
                ShowTab(loadoutsTab: false);
            }
            catalog.FocusSearch();
        }
        Hint(f.LoadoutTab, "spawn.tab.loadouts.tooltip");

        if (showingLoadouts)
        {
            loadouts.Update(f.Page);
        }
        else
        {
            catalog.Update(f.Page);
        }

        // A status line too long for its room shows whole under the mouse.
        if (ui.Fit(status, f.Footer.W - 16f * ui.S) != status)
        {
            HintText(f.Footer, status);
        }
        if (hint != hintShown)
        {
            hintShown = hint;
            hintSince = Timing.TotalTime;
        }
    }

    /// <summary>Shows <paramref name="key"/>'s text as the hint when the mouse rests on <paramref name="box"/>.</summary>
    public void Hint(Box box, string key)
    {
        if (popup is null && ui.Over(box))
        {
            hint = Texts.Get(key);
        }
    }

    public void HintText(Box box, string text)
    {
        if (popup is null && ui.Over(box))
        {
            hint = text;
        }
    }

    /// <summary>Opens the list of <paramref name="options"/> under <paramref name="anchor"/>; a pick calls <paramref name="pick"/>.</summary>
    public void OpenPopup(Box anchor, List<(string Label, int Value)> options, int current, Action<int> pick)
    {
        popup = new Popup(anchor, options, current, pick);
        popupRows.Top();
        popupRows.Show(Math.Max(0, options.FindIndex(o => o.Value == current)), options.Count, Math.Min(options.Count, PopupRowsShown));
    }

    private Box PopupBox(Popup open)
    {
        float s = ui.S, row = 28f * s;
        float widest = open.Options.Count == 0 ? 0f : open.Options.Max(o => ui.Text.Measure(o.Label).X);
        float width = Math.Clamp(widest + 40f * s, open.Anchor.W, MathF.Max(open.Anchor.W, 460f * s));
        float height = Math.Min(open.Options.Count, PopupRowsShown) * row + 8f * s;
        float x = MathF.Min(open.Anchor.X, GameMain.GraphicsWidth - width - 4f * s);
        float y = open.Anchor.Bottom + 4f * s;
        if (y + height > GameMain.GraphicsHeight - 4f * s)
        {
            y = open.Anchor.Y - 4f * s - height; // no room under it: above
        }
        return new Box(x, y, width, height);
    }

    private Box PopupBar(Box list) => new(list.Right - 7f * ui.S, list.Y + 4f * ui.S, 4f * ui.S, list.H - 8f * ui.S);

    private Box PopupRow(Box list, int i) => new(list.X + 4f * ui.S, list.Y + 4f * ui.S + i * 28f * ui.S, list.W - 16f * ui.S, 28f * ui.S);

    // ---- Drawing ----------------------------------------------------------------------------------------------------

    /// <summary>The window is drawn at full opacity whatever the HUD's own opacity is.</summary>
    private static void Painted(SpriteBatch sb, Action<SpriteBatch> paint)
    {
        float opacity = Draw.Opacity;
        Draw.Opacity = 1f;
        try
        {
            paint(sb);
        }
        catch (Exception e)
        {
            Diagnostics.Log.Error("spawn", e);
        }
        finally
        {
            Draw.Opacity = opacity;
        }
    }

    private void DrawWindow(SpriteBatch sb)
    {
        Frame f = Lay();
        float s = ui.S;
        Draw.Fill(sb, Vector2.Zero, new Vector2(GameMain.GraphicsWidth, GameMain.GraphicsHeight), Theme.Shadow * 0.55f);
        ui.Plate(sb, f.Window, Theme.Friendly, 0.92f);

        // Header: the title, the tabs, the keys, the close button; a hairline under it.
        Draw.Text(sb, GUIStyle.SubHeadingFont, title, new Vector2(f.Header.X, f.Header.Center.Y), Theme.Friendly, new Vector2(0f, 0.5f), titleSize);
        Tab(sb, f.CatalogTab, catalogTab, !showingLoadouts);
        Tab(sb, f.LoadoutTab, loadoutTab, showingLoadouts);
        ui.Label(sb, keys, new Vector2(f.Keys.Right, f.Header.Center.Y), Theme.Ink * 0.45f, new Vector2(1f, 0.5f), f.Keys.W);
        bool overClose = ui.Over(f.Close) && popup is null;
        Color cross = overClose ? Theme.Hostile : Theme.Ink * 0.6f;
        Box x = f.Close.Inset(f.Close.W * 0.28f);
        Draw.Line(sb, x.Min, x.Max, cross, ui.Line * 1.4f, shadow: false);
        Draw.Line(sb, new Vector2(x.X, x.Bottom), new Vector2(x.Right, x.Y), cross, ui.Line * 1.4f, shadow: false);
        Draw.Brackets(sb, f.Close.Min, f.Close.Max, 5f * s, cross * (overClose ? 1f : 0.6f), ui.Line);
        float line = f.Header.Bottom + 8f * s;
        Draw.Line(sb, new Vector2(f.Window.X + 14f * s, line), new Vector2(f.Window.Right - 14f * s, line), Theme.Friendly * 0.22f, ui.Line, shadow: false);

        if (showingLoadouts)
        {
            loadouts.Paint(sb, f.Page);
        }
        else
        {
            catalog.Paint(sb, f.Page);
        }

        // The status line: a mark and the last thing that happened.
        float top = f.Footer.Y - 6f * s;
        Draw.Line(sb, new Vector2(f.Window.X + 14f * s, top), new Vector2(f.Window.Right - 14f * s, top), Theme.Friendly * 0.12f, ui.Line, shadow: false);
        Draw.Dot(sb, new Vector2(f.Footer.X + 3f * s, f.Footer.Center.Y), 5f * s, Theme.Friendly, shadow: false);
        ui.Label(sb, status, new Vector2(f.Footer.X + 14f * s, f.Footer.Center.Y), Theme.Ink * 0.8f, new Vector2(0f, 0.5f), f.Footer.W - 16f * s);
    }

    /// <summary>A tab: its name, amber and underlined when shown, brighter under the mouse.</summary>
    private void Tab(SpriteBatch sb, Box box, string label, bool active)
    {
        bool hover = ui.Over(box) && popup is null;
        if (hover && !active)
        {
            Draw.Fill(sb, box.Min, box.Max, Theme.Ink * 0.06f);
        }
        Color ink = active ? Theme.Lock : Theme.Ink * (hover ? 0.95f : 0.6f);
        ui.Label(sb, label, box.Center, ink, new Vector2(0.5f, 0.5f), box.W - 8f * ui.S);
        if (active)
        {
            Draw.Line(sb, new Vector2(box.X + 4f * ui.S, box.Bottom - 2f * ui.S), new Vector2(box.Right - 4f * ui.S, box.Bottom - 2f * ui.S), Theme.Lock, ui.Line * 1.6f, shadow: false);
        }
    }

    /// <summary>A filter's button: its value and a chevron, amber while it filters something.</summary>
    public void Dropdown(SpriteBatch sb, Box box, string label, bool active)
    {
        float s = ui.S;
        bool open = popup is { } p && p.Anchor == box, hover = (ui.Over(box) && popup is null) || open;
        Color accent = active ? Theme.Lock : Theme.Ink * 0.7f;
        Draw.Fill(sb, box.Min, box.Max, (active ? Theme.Lock : Theme.Ink) * (hover ? 0.12f : 0.05f));
        Draw.Brackets(sb, box.Min, box.Max, MathF.Min(7f * s, box.H / 2.5f), hover ? accent : accent * 0.75f, ui.Line);
        var chevron = new Vector2(box.Right - 12f * s, box.Center.Y + (open ? -2f : 2f) * s);
        Draw.Chevron(sb, chevron, open ? -Vector2.UnitY : Vector2.UnitY, 4f * s, accent, ui.Line, shadow: false);
        ui.Label(sb, label, new Vector2(box.X + 10f * s, box.Center.Y), active ? Theme.Lock : Theme.Ink * 0.9f, new Vector2(0f, 0.5f), box.W - 34f * s);
    }

    private void DrawTop(SpriteBatch sb)
    {
        float s = ui.S;
        if (popup is { } open)
        {
            Box list = PopupBox(open);
            Draw.Fill(sb, list.Min, list.Max, Theme.Shadow * 0.96f);
            Draw.Brackets(sb, list.Min, list.Max, 7f * s, Theme.Friendly * 0.9f, ui.Line);
            int visible = Math.Min(open.Options.Count, PopupRowsShown);
            for (int i = 0; i < visible && popupRows.First + i < open.Options.Count; i++)
            {
                var (label, value) = open.Options[popupRows.First + i];
                Box row = PopupRow(list, i);
                bool current = value == open.Current, hover = ui.Over(row);
                if (hover || current)
                {
                    Draw.Fill(sb, row.Min, row.Max, (current ? Theme.Lock : Theme.Ink) * (hover ? 0.14f : 0.08f));
                }
                if (current)
                {
                    Draw.Line(sb, row.Min, new Vector2(row.X, row.Bottom), Theme.Lock, ui.Line * 2f, shadow: false);
                }
                ui.Label(sb, label, new Vector2(row.X + 10f * s, row.Center.Y), current ? Theme.Lock : Theme.Ink * (hover ? 1f : 0.85f),
                    new Vector2(0f, 0.5f), row.W - 16f * s);
            }
            ui.ScrollBar(sb, PopupBar(list), popupRows.First, visible, open.Options.Count);
        }

        if (hintShown is { Length: > 0 } text && Timing.TotalTime - hintSince >= HintDelay)
        {
            string[] lines = ui.Wrap(text, 360f * s);
            float lineHeight = ui.Text.Measure("Ag").Y, widest = 0f;
            foreach (string line in lines)
            {
                widest = MathF.Max(widest, ui.Text.Measure(line).X);
            }
            Vector2 pad = new(10f * s, 7f * s), size = new Vector2(widest, lines.Length * lineHeight) + pad * 2f;
            float x = MathF.Min(ui.Mouse.X + 16f * s, GameMain.GraphicsWidth - size.X - 4f * s);
            float y = ui.Mouse.Y + 22f * s;
            if (y + size.Y > GameMain.GraphicsHeight - 4f * s)
            {
                y = ui.Mouse.Y - 10f * s - size.Y;
            }
            var box = new Box(x, y, size.X, size.Y);
            Draw.Fill(sb, box.Min, box.Max, Theme.Shadow * 0.94f);
            Draw.Brackets(sb, box.Min, box.Max, 5f * s, Theme.Ink * 0.55f, ui.Line);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                Draw.Text(sb, GUIStyle.SmallFont, line, new Vector2(box.X + pad.X, box.Y + pad.Y + i * lineHeight), Theme.Ink * 0.9f, Vector2.Zero, ui.Text.Measure(line));
            }
        }
    }

    private void RefreshTexts()
    {
        int version = Texts.Localizer.Version * 31 + (int)(ui.S * 1000f);
        if (textVersion == version)
        {
            return;
        }
        textVersion = version;
        title = Texts.Get("spawn.title").ToUpperInvariant();
        titleSize = GUIStyle.SubHeadingFont.MeasureString(title);
        catalogTab = Texts.Get("spawn.tab.catalog");
        loadoutTab = Texts.Get("spawn.tab.loadouts");
        keys = Texts.Get("spawn.keys");
    }
}
