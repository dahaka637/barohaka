using System.Globalization;
using Barohaka.Core.Loadouts;
using Barohaka.Interface;
using Barohaka.Localization;
using Barohaka.Rendering;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Barohaka.Spawn;

/// <summary>
/// The F3 window's loadouts. On the left, the inventory the character carries now (always first, live) and the saved
/// loadouts, each with its name, size and the icons of what is worn. On the right, the chosen one's name (editable) and
/// everything in it in one list, head to toe, then the hands, then the inventory's slots, each with what it holds nested
/// under it and a tag saying where it goes: cyan for what is worn, amber for the hands, bone for the inventory's slots.
/// Save the current inventory as a new loadout, overwrite one with it, delete one, rename one, or equip one: the inventory
/// is emptied (the ID card stays) and the loadout's items made in their slots, at once in singleplayer, by the server's
/// own <c>f3loadout</c> command in multiplayer (<see cref="LoadoutProtocol"/>). Equipping, overwriting and deleting take a
/// second click to confirm.
/// </summary>
internal sealed class LoadoutPage(Ui ui, SpawnWindow window)
{
    /// <summary>How long a button waits for its confirming click, seconds.</summary>
    private const double ConfirmSeconds = 4;

    /// <summary>How long the server has to answer, seconds.</summary>
    private const double ReplySeconds = 5;

    private const float KitHeight = 60f, LineHeight = 32f;

    /// <summary>Where each kind of slot comes in the list: head to toe, then the hands; the inventory's slots after.</summary>
    private static readonly string[] WornOrder = ["Head", "OuterClothes", "InnerClothes", "Headset", "Bag", "HealthInterface", "Card", "RightHand", "LeftHand"];

    private readonly LoadoutStore store = new();
    private readonly Rows kitRows = new(), lineRows = new();
    private TextField name = null!;

    // The chosen loadout (null: the current inventory) and whose name the field shows (a rename goes to it).
    private Loadout? selected;
    private Loadout? nameShownFor;
    private List<LoadoutItem> current = [];
    private string currentSignature = "";
    private double capturedAt;

    /// <summary>One line of the shown list: an item, how deep it is nested, its title and (at the top level) its slot's tag.</summary>
    private readonly record struct Line(LoadoutItem Item, ItemPrefab? Prefab, int Depth, string Title, string Tag, Color TagColor);

    /// <summary>What a loadout's row and header show, worked out once per item list.</summary>
    private sealed record View(string Summary, ItemPrefab?[] Worn, int Missing, List<Line> Lines, string Info);

    private readonly Dictionary<List<LoadoutItem>, View> views = [];
    private int viewsVersion = -1;

    // A button waiting for its confirming click.
    private string? armed;
    private Loadout? armedFor;
    private double armedAt;

    // The last multiplayer request.
    // Numbered from a different start each session, so an answer still in the console from an earlier one never matches.
    private int ticket = Environment.TickCount & 0xFFFF, pendingTicket;
    private double pendingSince;
    private string pendingName = "";

    private readonly record struct Layout(Box KitsHeading, Box KitsWell, Box Kits, Box KitsBar, Box SaveNew, Box Name, Box Info, Box LinesHeading,
        Box LinesWell, Box Lines, Box LinesBar, Box Buttons);

    public void Attach(GUIComponent parent)
    {
        name = new TextField(parent, LoadoutBook.MaxNameLength);
        name.Box.OnEnterPressed = (box, _) =>
        {
            box.Deselect();
            return true;
        };
        name.Box.OnDeselected += (_, _) => Guarded(Rename);
    }

    /// <summary>Shown or hidden with its tab; shown, the loadouts are read (once) and the inventory again.</summary>
    public void Show(bool shown)
    {
        name.Box.Visible = shown;
        if (!shown)
        {
            name.Box.Deselect(); // a half-typed rename is kept
            return;
        }
        store.EnsureLoaded();
        if (selected is not null && !Loadouts.Contains(selected))
        {
            selected = null;
        }
        Capture();
        ShowName();
    }

    private List<Loadout> Loadouts => store.Book.Loadouts;

    /// <summary>Every frame, open or not: the server's answer to the last request.</summary>
    public void Poll()
    {
        if (pendingTicket != 0)
        {
            CheckServerReply();
        }
        else
        {
            // Answers to nothing waiting (older requests). Clear replaces the queue's segment even when empty: asked first.
            if (!SpawnModule.LoadoutReplies.IsEmpty)
            {
                SpawnModule.LoadoutReplies.Clear();
            }
        }
    }

    private void Capture()
    {
        capturedAt = Timing.TotalTime;
        List<LoadoutItem> fresh = Snapshot();
        string signature = LoadoutProtocol.TryEncode(fresh, out string payload) ? payload : fresh.Count.ToString(CultureInfo.InvariantCulture);
        if (signature != currentSignature)
        {
            current = fresh;
            currentSignature = signature;
        }
    }

    private static List<LoadoutItem> Snapshot() => Character.Controlled is { } me ? LoadoutKit.Capture(me) : [];

    private Layout Lay(Box page)
    {
        float s = ui.S, gap = 10f * s;
        var (left, right) = page.SplitLeft(MathF.Max(page.W * 0.34f, 240f * s), 20f * s);
        var (kitsHeading, leftRest) = left.SplitTop(22f * s, 8f * s);
        var (saveNew, kitsArea) = leftRest.SplitBottom(34f * s, gap);
        var (kitsBar, kits) = kitsArea.Inset(4f * s).SplitRight(5f * s, 4f * s);
        var (nameBox, rightRest) = right.SplitTop(36f * s, 6f * s);
        var (info, rightRest2) = rightRest.SplitTop(20f * s, 12f * s);
        var (linesHeading, rightRest3) = rightRest2.SplitTop(22f * s, 8f * s);
        // The current inventory has nothing to equip, overwrite or delete: its list takes the room (saving is on the left).
        var (buttons, linesArea) = selected is null ? (new Box(rightRest3.X, rightRest3.Bottom, rightRest3.W, 0f), rightRest3) : rightRest3.SplitBottom(34f * s, gap);
        var (linesBar, lines) = linesArea.Inset(4f * s).SplitRight(5f * s, 4f * s);
        return new Layout(kitsHeading, kitsArea, kits, kitsBar, saveNew, nameBox, info, linesHeading, linesArea, lines, linesBar, buttons);
    }

    // ---- Update -----------------------------------------------------------------------------------------------------

    public void Update(Box page)
    {
        Layout l = Lay(page);
        float s = ui.S;
        name.Place(l.Name, s);
        if (armed is not null && Timing.TotalTime - armedAt > ConfirmSeconds)
        {
            Disarm();
        }
        // The current inventory is shown live: read again every second.
        if (Timing.TotalTime - capturedAt > 1.0)
        {
            Capture();
        }
        if (window.PopupOpen)
        {
            return;
        }

        // The loadouts: the wheel, the bar, a click chooses; the arrow keys move the choice while no text box (the name, the
        // chat) has the keyboard.
        int entries = 1 + Loadouts.Count, visible = Rows.Fit(l.Kits.H, KitHeight * s);
        kitRows.Update(ui, l.Kits, l.KitsBar, entries, visible);
        for (int i = 0; i < visible && kitRows.First + i < entries; i++)
        {
            Box row = KitRow(l.Kits, i);
            Loadout? entry = Entry(kitRows.First + i);
            if (ui.Clicked(row))
            {
                Choose(entry);
            }
            if (entry is not null && ui.Over(row))
            {
                window.HintText(row, entry.Name + "\n" + When(entry.Saved));
            }
        }
        if (Ui.KeyboardFor())
        {
            int step = PlayerInput.KeyHit(Keys.Down) ? 1 : PlayerInput.KeyHit(Keys.Up) ? -1 : 0;
            if (step != 0)
            {
                int index = Math.Clamp((selected is null ? 0 : Loadouts.IndexOf(selected) + 1) + step, 0, entries - 1);
                Choose(Entry(index));
                kitRows.Show(index, entries, visible);
            }
        }
        if (ui.Clicked(l.SaveNew))
        {
            // From the current inventory's entry, the name typed in the field is the new loadout's.
            SaveNew(selected is null ? name.Text : null);
        }
        window.Hint(l.SaveNew, "loadout.saveNew.tooltip");
        window.Hint(l.Name, "loadout.name.tooltip");

        // The chosen one's list.
        View view = ViewOf(Shown);
        int lineCount = view.Lines.Count, lineVisible = Rows.Fit(l.Lines.H, LineHeight * s);
        lineRows.Update(ui, l.Lines, l.LinesBar, lineCount, lineVisible);
        for (int i = 0; i < lineVisible && lineRows.First + i < lineCount; i++)
        {
            Line line = view.Lines[lineRows.First + i];
            Box row = LineRow(l.Lines, i);
            if (!ui.Over(row))
            {
                continue; // the hints are built only for the line under the mouse
            }
            if (line.Prefab is null)
            {
                window.HintText(row, line.Item.Id + "\n" + Texts.Get("loadout.missing"));
            }
            else if (ui.Fit(line.Title, Parts(row, line).TitleRoom) != line.Title)
            {
                window.HintText(row, line.Title + "\n" + line.Item.Id);
            }
        }

        // The buttons.
        if (selected is null)
        {
            return;
        }
        Box[] buttons = Buttons(l.Buttons);
        if (ui.Clicked(buttons[0]) && Character.Controlled is { IsDead: false } && Confirm("apply"))
        {
            Apply(selected);
        }
        if (ui.Clicked(buttons[1]) && Character.Controlled is not null && Confirm("overwrite"))
        {
            Overwrite(selected);
        }
        if (ui.Clicked(buttons[2]) && Confirm("delete"))
        {
            Delete(selected);
        }
        window.Hint(buttons[0], "loadout.apply.tooltip");
        window.Hint(buttons[1], "loadout.overwrite.tooltip");
    }

    private List<LoadoutItem> Shown => selected?.Items ?? current;

    private Loadout? Entry(int index) => index <= 0 || index > Loadouts.Count ? null : Loadouts[index - 1];

    private Box KitRow(Box list, int i) => new(list.X, list.Y + i * KitHeight * ui.S, list.W, KitHeight * ui.S - 3f * ui.S);

    private Box LineRow(Box list, int i) => new(list.X, list.Y + i * LineHeight * ui.S, list.W, LineHeight * ui.S - 2f * ui.S);

    private float Indent(int depth) => MathF.Min(depth, 5) * 22f * ui.S;

    /// <summary>A line's icon and the room its title has (up to its tag).</summary>
    private (Box Icon, float TitleX, float TitleRoom) Parts(Box row, Line line)
    {
        float s = ui.S, size = row.H - (line.Depth == 0 ? 6f : 10f) * s;
        var icon = new Box(row.X + Indent(line.Depth) + 6f * s, row.Center.Y - size / 2f, size, size);
        float titleX = icon.Right + 8f * s;
        float tag = line.Tag.Length == 0 ? 0f : MathF.Min(ui.Text.Measure(line.Tag).X + 10f * s, row.W * 0.4f) + 12f * s;
        return (icon, titleX, MathF.Max(row.Right - titleX - tag - 6f * s, 0f));
    }

    /// <summary>The buttons under a loadout's list: equipping, overwriting and deleting it.</summary>
    private Box[] Buttons(Box area)
    {
        float gap = 10f * ui.S;
        // Each as wide as its longer label (before and after the first click), so a button waiting for its second click
        // does not move the others.
        return Ui.Spread(area, gap,
            MathF.Max(ui.Need(Texts.Get("loadout.apply")), ui.Need(Texts.Get("loadout.confirm.apply"))),
            MathF.Max(ui.Need(Texts.Get("loadout.overwrite")), ui.Need(Texts.Get("loadout.confirm"))),
            MathF.Max(ui.Need(Texts.Get("loadout.delete")), ui.Need(Texts.Get("loadout.confirm"))));
    }

    private void Choose(Loadout? loadout)
    {
        if (loadout == selected)
        {
            return;
        }
        Rename(); // a name being typed belongs to the loadout it was typed for
        selected = loadout;
        Disarm();
        lineRows.Top();
        ShowName();
    }

    /// <summary>The field shows the chosen loadout's name, or is left empty for the next one's (its placeholder).</summary>
    private void ShowName()
    {
        name.Text = selected?.Name ?? "";
        nameShownFor = selected;
    }

    // ---- Drawing ----------------------------------------------------------------------------------------------------

    public void Paint(SpriteBatch sb, Box page)
    {
        Layout l = Lay(page);
        float s = ui.S;
        bool live = !window.PopupOpen;

        // The loadouts.
        ui.Heading(sb, l.KitsHeading, Texts.Get("loadout.header.saved"));
        ui.Well(sb, l.KitsWell);
        int entries = 1 + Loadouts.Count, visible = Rows.Fit(l.Kits.H, KitHeight * s);
        for (int i = 0; i < visible && kitRows.First + i < entries; i++)
        {
            DrawKit(sb, KitRow(l.Kits, i), Entry(kitRows.First + i), live);
        }
        if (Loadouts.Count == 0 && visible > 1)
        {
            Box room = new(l.Kits.X + 10f * s, l.Kits.Y + KitHeight * s + 10f * s, l.Kits.W - 20f * s, l.Kits.H - KitHeight * s - 20f * s);
            ui.Paragraph(sb, room, Texts.Get("loadout.none"), Theme.Ink * 0.5f);
        }
        ui.ScrollBar(sb, l.KitsBar, kitRows.First, visible, entries);
        ui.Button(sb, l.SaveNew, Texts.Get("loadout.saveNew"), selected is null ? ButtonKind.Primary : ButtonKind.Plain, Character.Controlled is not null);

        // The chosen one: its name, a line about it, then everything in it.
        View view = ViewOf(Shown);
        name.Paint(sb, ui, l.Name, nextName ??= NextName());
        ui.Label(sb, view.Info, new Vector2(l.Info.X + 6f * s, l.Info.Center.Y), view.Missing > 0 ? Theme.Hostile * 0.9f : Theme.Ink * 0.55f,
            new Vector2(0f, 0.5f), l.Info.W - 6f * s);
        ui.Heading(sb, l.LinesHeading, Texts.Get("loadout.header.contents"));
        ui.Well(sb, l.LinesWell);
        int lineVisible = Rows.Fit(l.Lines.H, LineHeight * s);
        for (int i = 0; i < lineVisible && lineRows.First + i < view.Lines.Count; i++)
        {
            DrawLine(sb, LineRow(l.Lines, i), view.Lines[lineRows.First + i], live);
        }
        if (view.Lines.Count == 0)
        {
            ui.Label(sb, Texts.Get("loadout.nothing"), l.Lines.Center, Theme.Ink * 0.45f, new Vector2(0.5f, 0.5f), l.Lines.W - 20f * s);
        }
        ui.ScrollBar(sb, l.LinesBar, lineRows.First, lineVisible, view.Lines.Count);

        if (selected is null)
        {
            return;
        }
        Box[] buttons = Buttons(l.Buttons);
        bool alive = Character.Controlled is { IsDead: false };
        ui.Button(sb, buttons[0], Texts.Get(Armed("apply") ? "loadout.confirm.apply" : "loadout.apply"), Armed("apply") ? ButtonKind.Armed : ButtonKind.Primary, alive);
        ui.Button(sb, buttons[1], Texts.Get(Armed("overwrite") ? "loadout.confirm" : "loadout.overwrite"), Armed("overwrite") ? ButtonKind.Armed : ButtonKind.Plain,
            Character.Controlled is not null);
        ui.Button(sb, buttons[2], Texts.Get(Armed("delete") ? "loadout.confirm" : "loadout.delete"), Armed("delete") ? ButtonKind.Armed : ButtonKind.Danger);
    }

    /// <summary>A loadout's row: its name (a live dot for the current inventory), its size, the icons of what is worn.</summary>
    private void DrawKit(SpriteBatch sb, Box row, Loadout? entry, bool live)
    {
        float s = ui.S;
        bool chosen = entry == selected, hover = live && ui.Over(row);
        List<LoadoutItem> items = entry?.Items ?? current;
        View view = ViewOf(items);
        if (chosen || hover)
        {
            Draw.Fill(sb, row.Min, row.Max, (chosen ? Theme.Lock : Theme.Ink) * (chosen ? 0.12f : 0.06f));
        }
        if (chosen)
        {
            Draw.Line(sb, row.Min, new Vector2(row.X, row.Bottom), Theme.Lock, ui.Line * 2f, shadow: false);
        }
        // The icons of what is worn, right to left from the row's end.
        float icon = MathF.Min(26f * s, row.H * 0.45f), x = row.Right - 8f * s;
        for (int i = Math.Min(view.Worn.Length, 4) - 1; i >= 0; i--)
        {
            x -= icon;
            Ui.Icon(sb, view.Worn[i], new Box(x, row.Center.Y - icon / 2f, icon, icon));
            x -= 4f * s;
        }
        float textX = row.X + 12f * s, room = x - textX - 6f * s;
        string title = entry?.Name ?? Texts.Get("loadout.current");
        Color ink = chosen ? Theme.Lock : entry is null ? Theme.Self : Theme.Ink;
        if (entry is null)
        {
            // The current inventory: a dot that breathes, it is read live.
            float pulse = 0.6f + 0.4f * MathF.Sin((float)Timing.TotalTime * 3f);
            Draw.Dot(sb, new Vector2(textX + 3f * s, row.Y + row.H * 0.34f), 6f * s, Theme.Self * pulse, shadow: false);
            textX += 12f * s;
            room -= 12f * s;
        }
        ui.Label(sb, title, new Vector2(textX, row.Y + row.H * 0.34f), ink, new Vector2(0f, 0.5f), room);
        ui.Label(sb, view.Summary, new Vector2(row.X + 12f * s, row.Y + row.H * 0.72f), view.Missing > 0 ? Theme.Hostile * 0.8f : Theme.Ink * 0.5f,
            new Vector2(0f, 0.5f), x - row.X - 18f * s);
    }

    /// <summary>An item's line: nested ones indented under a guide; its icon, its title, and at the top level its slot's tag.</summary>
    private void DrawLine(SpriteBatch sb, Box row, Line line, bool live)
    {
        float s = ui.S, indent = Indent(line.Depth);
        bool top = line.Depth == 0;
        if (live && ui.Over(row))
        {
            Draw.Fill(sb, row.Min, row.Max, Theme.Ink * 0.05f);
        }
        if (!top)
        {
            // └ from the parent's icon to this one.
            float guide = row.X + indent - 10f * s;
            Draw.Line(sb, new Vector2(guide, row.Y - 2f * s), new Vector2(guide, row.Center.Y), Theme.Ink * 0.22f, ui.Line, shadow: false);
            Draw.Line(sb, new Vector2(guide, row.Center.Y), new Vector2(row.X + indent + 2f * s, row.Center.Y), Theme.Ink * 0.22f, ui.Line, shadow: false);
        }
        var (iconBox, titleX, titleRoom) = Parts(row, line);
        if (line.Prefab is null)
        {
            Draw.Brackets(sb, iconBox.Min, iconBox.Max, 4f * s, Theme.Hostile * 0.8f, ui.Line);
            ui.Label(sb, "?", iconBox.Center, Theme.Hostile, new Vector2(0.5f, 0.5f), iconBox.W);
        }
        else
        {
            Ui.Icon(sb, line.Prefab, iconBox);
        }
        Color ink = line.Prefab is null ? Theme.Hostile : top ? Theme.Ink : Theme.Ink * 0.72f;
        ui.Label(sb, line.Title, new Vector2(titleX, row.Center.Y), ink, new Vector2(0f, 0.5f), titleRoom);
        if (line.Tag.Length > 0)
        {
            ui.Tag(sb, new Vector2(row.Right - 6f * s, row.Center.Y), line.Tag, line.TagColor, new Vector2(1f, 0.5f), row.W * 0.4f);
        }
    }

    // ---- What is shown --------------------------------------------------------------------------------------------

    /// <summary>A list's row text, worn icons, missing count and its lines, worked out once per list (and language).</summary>
    private View ViewOf(List<LoadoutItem> items)
    {
        if (viewsVersion != Texts.Localizer.Version || views.Count > 256)
        {
            views.Clear();
            nextName = null;
            viewsVersion = Texts.Localizer.Version;
        }
        if (views.TryGetValue(items, out View? known))
        {
            return known;
        }
        int total = items.Sum(i => i.Total), equipped = items.Where(i => i.IsEquipped).Sum(i => i.Count), missing = Missing(items);
        var lines = new List<Line>();
        foreach (LoadoutItem item in items.OrderBy(Rank).ThenBy(i => i.Slot))
        {
            Add(item, 0);
        }
        ItemPrefab?[] worn = items.Where(i => i.IsEquipped).OrderBy(Rank).ThenBy(i => i.Slot).Select(Prefab).Where(p => p is not null).ToArray();
        Loadout? owner = Loadouts.FirstOrDefault(l => l.Items == items);
        string info = owner is null ? Format("loadout.info.current", total, equipped) : Format("loadout.info", total, equipped, When(owner.Saved));
        if (missing > 0)
        {
            info += "  ·  " + Format("loadout.info.missing", missing);
        }
        var view = new View(Format("loadout.summary", total, equipped), worn, missing, lines, info);
        views[items] = view;
        return view;

        void Add(LoadoutItem item, int depth)
        {
            ItemPrefab? prefab = Prefab(item);
            string title = (prefab is null ? item.Id : SpawnModule.DisplayName(prefab)) + (item.Count > 1 ? $"  ×{item.Count}" : "")
                + (item.Quality > 0 ? "  " + new string('★', item.Quality) : "");
            var (tag, color) = depth == 0 ? SlotTag(item) : ("", Color.Transparent);
            lines.Add(new Line(item, prefab, depth, title, tag, color));
            foreach (LoadoutItem inside in item.Contents.OrderBy(i => i.Container).ThenBy(i => i.Slot))
            {
                Add(inside, depth + 1);
            }
        }
    }

    private static string[] Kinds(LoadoutItem item) => item.Worn.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Where it comes in the list: its worn slot's place, then the hands, then the inventory's slots.</summary>
    private static int Rank(LoadoutItem item)
    {
        if (!item.IsEquipped)
        {
            return WornOrder.Length + 1;
        }
        string[] kinds = Kinds(item);
        int index = kinds.Length == 0 ? -1 : Array.FindIndex(WornOrder, k => k.Equals(kinds[0], StringComparison.OrdinalIgnoreCase));
        return index < 0 ? WornOrder.Length : index;
    }

    /// <summary>The slot's tag: what is worn in cyan, the hands in amber, the inventory's slots (numbered as the hotbar) in bone.</summary>
    private static (string Tag, Color Color) SlotTag(LoadoutItem item)
    {
        string[] kinds = Kinds(item);
        bool left = kinds.Contains("LeftHand"), right = kinds.Contains("RightHand");
        if (left && right)
        {
            return (Texts.Get("loadout.slot.BothHands"), Theme.Lock);
        }
        if (item.IsEquipped && kinds.Length > 0)
        {
            string key = "loadout.slot." + kinds[0], text = Texts.Get(key);
            return (text == key ? kinds[0] : text, left || right ? Theme.Lock : Theme.Self);
        }
        int number = item.Slot + 1;
        if (Character.Controlled?.Inventory is CharacterInventory inventory && item.Slot < inventory.Capacity)
        {
            number = 1 + Enumerable.Range(0, item.Slot).Count(i => inventory.SlotTypes[i] == InvSlotType.Any);
        }
        return (Format("loadout.slot.Any", number), Theme.Ink * 0.75f);
    }

    private static ItemPrefab? Prefab(LoadoutItem item) =>
        ItemPrefab.Prefabs.TryGet(item.Id.ToIdentifier(), out ItemPrefab? prefab) ? prefab : null;

    private static int Missing(IEnumerable<LoadoutItem> items) =>
        items.Sum(i => Prefab(i) is null ? i.Total : i.Count * Missing(i.Contents));

    private static string When(DateTime saved) => saved.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    private string NextName()
    {
        for (int n = Loadouts.Count + 1; ; n++)
        {
            string candidate = Format("loadout.defaultName", n);
            if (!Loadouts.Any(l => l.Name.Equals(candidate, StringComparison.CurrentCultureIgnoreCase)))
            {
                return candidate;
            }
        }
    }

    // ---- Actions ----------------------------------------------------------------------------------------------------

    private void SaveNew(string? wanted)
    {
        Rename();
        if (Character.Controlled is null)
        {
            window.SetStatus(Texts.Get("spawn.noCharacter"));
            return;
        }
        var loadout = new Loadout
        {
            Name = LoadoutBook.CleanName(string.IsNullOrWhiteSpace(wanted) ? NextName() : wanted, Loadouts.Count + 1),
            Saved = DateTime.UtcNow,
            Items = Snapshot(),
        };
        Loadouts.Add(loadout);
        Save(Format("loadout.status.saved", loadout.Name, loadout.Total));
        selected = loadout;
        Disarm();
        lineRows.Top();
        ShowName();
        kitRows.Show(Loadouts.Count, 1 + Loadouts.Count, 1);
        name.Box.Select(name.Text.Length); // the name can be typed at once
    }

    private void Overwrite(Loadout loadout)
    {
        loadout.Items = Snapshot();
        loadout.Saved = DateTime.UtcNow;
        Save(Format("loadout.status.overwritten", loadout.Name, loadout.Total));
    }

    private void Delete(Loadout loadout)
    {
        Loadouts.Remove(loadout);
        selected = null;
        lineRows.Top();
        ShowName();
        Save(Format("loadout.status.deleted", loadout.Name));
    }

    private void Rename()
    {
        if (nameShownFor is not { } named || !Loadouts.Contains(named))
        {
            return;
        }
        string clean = LoadoutBook.CleanName(name.Text, Loadouts.IndexOf(named) + 1);
        if (clean != named.Name)
        {
            named.Name = clean;
            Save(Format("loadout.status.renamed", clean));
        }
        if (selected == named && name.Text != clean)
        {
            name.Text = clean;
        }
    }

    private void Save(string done)
    {
        nextName = null; // the names changed
        window.SetStatus(store.Save() ? done : Format("loadout.status.notSaved", store.Path));
    }

    /// <summary>The name a new loadout gets when none is typed (the name field's placeholder), made again after any change.</summary>
    private string? nextName;

    /// <summary>Equips <paramref name="loadout"/>: at once in singleplayer, by the server's command in multiplayer.</summary>
    private void Apply(Loadout loadout)
    {
        if (Character.Controlled is not { IsDead: false } me)
        {
            window.SetStatus(Texts.Get("spawn.noCharacter"));
            return;
        }
        if (GameMain.Client is { } client)
        {
            if (!client.IsServerOwner && !client.HasConsoleCommandPermission(LoadoutProtocol.Command.ToIdentifier()))
            {
                window.SetStatus(Format("loadout.status.noPermission", client.Name));
                return;
            }
            if (!LoadoutProtocol.TryBuild(++ticket, loadout.Items, out string command))
            {
                window.SetStatus(Texts.Get("loadout.status.tooBig"));
                return;
            }
            client.SendConsoleCommand(command);
            pendingTicket = ticket;
            pendingSince = Timing.TotalTime;
            pendingName = loadout.Name;
            window.SetStatus(Format("loadout.status.sent", loadout.Name));
            return;
        }
        LoadoutKit.Result result = LoadoutKit.Apply(me, loadout.Items);
        window.SetStatus(Done(loadout.Name, result.Placed, result.Dropped, result.Unknown));
        Capture();
    }

    private static string Done(string loadout, int placed, int dropped, int unknown) => dropped + unknown == 0
        ? Format("loadout.status.applied", loadout, placed)
        : Format("loadout.status.appliedPartial", loadout, placed, dropped, unknown);

    /// <summary>The server's answer, as it reached the console; none within a few seconds means it lacks the command.</summary>
    private void CheckServerReply()
    {
        while (SpawnModule.LoadoutReplies.TryDequeue(out string? line))
        {
            if (LoadoutProtocol.TryParseReply(line, out LoadoutReply reply) && reply.Ticket == pendingTicket)
            {
                pendingTicket = 0;
                window.SetStatus(reply.Outcome switch
                {
                    LoadoutOutcome.Done => Done(pendingName, reply.Placed, reply.Dropped, reply.Unknown),
                    LoadoutOutcome.NoCharacter => Texts.Get("spawn.noCharacter"),
                    LoadoutOutcome.Busy => Texts.Get("loadout.status.busy"),
                    _ => Texts.Get("loadout.status.invalid"),
                });
                return;
            }
        }
        if (Timing.TotalTime - pendingSince > ReplySeconds)
        {
            pendingTicket = 0;
            window.SetStatus(Texts.Get("loadout.status.missing"));
        }
    }

    /// <summary>True on the second click of <paramref name="action"/> for the same loadout within a few seconds.</summary>
    private bool Confirm(string action)
    {
        if (Armed(action) && Timing.TotalTime - armedAt <= ConfirmSeconds)
        {
            Disarm();
            return true;
        }
        armed = action;
        armedFor = selected;
        armedAt = Timing.TotalTime;
        return false;
    }

    private bool Armed(string action) => armed == action && armedFor == selected;

    private void Disarm()
    {
        armed = null;
        armedFor = null;
    }

    private static string Format(string key, params object[] arguments) => Texts.Localizer.Format(key, arguments);

    private static bool Guarded(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Diagnostics.Log.Error("loadouts", e);
        }
        return true;
    }
}
