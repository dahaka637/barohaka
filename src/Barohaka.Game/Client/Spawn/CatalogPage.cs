using System.Globalization;
using Barohaka.Core.Settings;
using Barohaka.Core.Spawning;
using Barohaka.Interface;
using Barohaka.Localization;
using Barohaka.Rendering;
using Barohaka.Runtime;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Barohaka.Spawn;

/// <summary>
/// The F3 window's catalogue: every loaded item (mods included), searched by name, identifier or mod (several words,
/// accents ignored, after a short pause in typing), filtered by category (favourites among them) and source, in a list of
/// icon, name, identifier and source; the chosen item's card with its icon, description, a quantity remembered per item,
/// its favourite switch and the two ways to spawn it. The arrow keys move the choice, Enter spawns it in the inventory.
/// </summary>
internal sealed class CatalogPage(ClientContext context, Ui ui, SpawnWindow window, Action<ItemPrefab, int, bool> spawn)
{
    private const double SearchDelay = 0.15;

    /// <summary>The favourites "category" in the category list.</summary>
    private const int FavoritesCategory = -1;

    private const float RowHeight = 46f;

    private ItemPrefab[] items = [], filtered = [];
    // Each item's source and its folded name, identifier and source (what the search looks in), as items.
    private string[] origins = [], keys = [];
    private string[] sources = [];
    private readonly List<(string Label, int Value)> categoryOptions = [];
    private int builtForPrefabCount = -1, builtForLanguage = -1, builtForTexts = -1;
    private readonly Dictionary<string, int> amounts = new(StringComparer.OrdinalIgnoreCase);
    private int category, source;
    private ItemPrefab? selected;
    private bool searchDirty;
    private double searchChangedAt;
    private readonly Rows rows = new();
    private int visibleRows = 10;
    private TextField search = null!, quantity = null!;

    /// <summary>What the card shows of the chosen item that takes work to make: its description in plain text, its categories.</summary>
    private sealed record Card(ItemPrefab Item, int Version, string Description, string[] Categories, string QuantityLabel);

    private Card? card;

    private readonly record struct Layout(Box Search, Box Favorites, Box Category, Box Source, Box Clear, Box Counter, Box List, Box Bar,
        Box Card, Box CardIcon, Box CardText, Box Minus, Box Quantity, Box Plus, Box ToInventory, Box AtCursor, Box Star);

    public void Attach(GUIComponent parent)
    {
        search = new TextField(parent, 64);
        quantity = new TextField(parent, 3);
        search.Box.OnTextChanged += (_, _) =>
        {
            searchDirty = true;
            searchChangedAt = Timing.TotalTime;
            return true;
        };
        quantity.Box.OnTextChanged += (box, value) =>
        {
            string digits = new(value.Where(char.IsDigit).ToArray());
            if (digits != value)
            {
                box.Text = digits;
            }
            // Only what the player types is remembered for the item (the window also writes the field).
            else if (box.Selected && selected is not null && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int amount))
            {
                amounts[selected.Identifier.Value] = Math.Clamp(amount, 1, SpawnSettings.MaxQuantity);
            }
            return true;
        };
        quantity.Box.OnDeselected += (box, _) => box.Text = Amount.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Shown or hidden with its tab: its text fields go with it; shown, the search takes the keyboard.</summary>
    public void Show(bool shown)
    {
        search.Box.Visible = quantity.Box.Visible = shown;
        if (shown)
        {
            Rebuild();
            if (searchDirty)
            {
                Filter(newSearch: true);
            }
            FocusSearch();
        }
        else
        {
            search.Box.Deselect();
            quantity.Box.Deselect();
        }
    }

    public void FocusSearch() => search.Box.Select(search.Text.Length);

    private static string DisplayName(ItemPrefab item) => SpawnModule.DisplayName(item);

    private static string Source(ItemPrefab item) => item.GetParentModPackageOrThisPackage()?.Name ?? "Vanilla";

    private static string CategoryName(MapEntityCategory value) =>
        TextManager.Get("mapentitycategory." + value.ToString().ToLowerInvariant()).Fallback(value.ToString()).Value;

    /// <summary>The favourites as a set, read again when the settings change.</summary>
    private HashSet<string> Favorites
    {
        get
        {
            if (favoritesVersion != context.Settings.Version)
            {
                favoritesVersion = context.Settings.Version;
                favoriteSet = context.Settings.Current.Spawn.Favorites.ToHashSet(StringComparer.OrdinalIgnoreCase);
                counter = null;
            }
            return favoriteSet;
        }
    }

    private HashSet<string> favoriteSet = [];
    private int favoritesVersion = -1;

    private int Amount => selected is not null && amounts.TryGetValue(selected.Identifier.Value, out int remembered)
        ? remembered : context.Settings.Current.Spawn.Quantity;

    /// <summary>The item list again when the game's items or language, or the mod's language, changed.</summary>
    private void Rebuild()
    {
        if (builtForPrefabCount == ItemPrefab.Prefabs.Count() && builtForLanguage == TextManager.LanguageVersion && builtForTexts == Texts.Localizer.Version)
        {
            return;
        }
        string? selectedId = selected?.Identifier.Value;
        string? sourceName = source > 0 && source <= sources.Length ? sources[source - 1] : null;
        items = ItemPrefab.Prefabs.OrderBy(DisplayName, StringComparer.CurrentCultureIgnoreCase).ToArray();
        builtForPrefabCount = ItemPrefab.Prefabs.Count();
        builtForLanguage = TextManager.LanguageVersion;
        builtForTexts = Texts.Localizer.Version;
        origins = items.Select(Source).ToArray();
        keys = items.Select((p, i) => SearchText.Fold(DisplayName(p) + "\n" + p.Identifier.Value + "\n" + origins[i])).ToArray();
        sources = origins.Distinct().OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase).ToArray();
        source = sourceName is null ? 0 : Array.IndexOf(sources, sourceName) + 1;
        categoryOptions.Clear();
        categoryOptions.Add((Texts.Get("spawn.category.all"), 0));
        categoryOptions.Add(("★ " + Texts.Get("spawn.category.favorites"), FavoritesCategory));
        foreach (MapEntityCategory value in Enum.GetValues<MapEntityCategory>())
        {
            if (value != MapEntityCategory.None && items.Any(p => (p.Category & value) != 0))
            {
                categoryOptions.Add((CategoryName(value), (int)value));
            }
        }
        if (!categoryOptions.Any(o => o.Value == category))
        {
            category = 0;
        }
        selected = items.FirstOrDefault(p => p.Identifier.Value == selectedId);
        card = null;
        Filter();
    }

    /// <summary>
    /// The list again: the category, the source, and every word of the search in the name, the identifier or the source
    /// (accents and case ignored). A new search chooses its first result, so Enter spawns what the list shows first; the
    /// other filters keep the choice while it still fits, scrolled into view.
    /// </summary>
    private void Filter(bool newSearch = false)
    {
        searchDirty = false;
        string[] words = SearchText.Words(search.Text);
        HashSet<string> favorites = Favorites;
        string? from = source > 0 && source <= sources.Length ? sources[source - 1] : null;
        var found = new List<ItemPrefab>();
        for (int i = 0; i < items.Length; i++)
        {
            ItemPrefab item = items[i];
            bool inCategory = category == FavoritesCategory ? favorites.Contains(item.Identifier.Value) : category == 0 || ((int)item.Category & category) != 0;
            if (inCategory && (from is null || origins[i] == from) && SearchText.Matches(keys[i], words))
            {
                found.Add(item);
            }
        }
        filtered = found.ToArray();
        counter = null;
        if (newSearch || selected is not null && Array.IndexOf(filtered, selected) < 0)
        {
            selected = null;
        }
        selected ??= filtered.FirstOrDefault();
        rows.Top();
        rows.Show(selected is null ? 0 : Array.IndexOf(filtered, selected), filtered.Length, visibleRows);
        quantity.Text = Amount.ToString(CultureInfo.InvariantCulture);
    }

    private Layout Lay(Box page)
    {
        float s = ui.S, gap = 10f * s;
        var (left, card) = page.SplitLeft(page.W * 0.6f, 16f * s);
        var (searchRow, rest) = left.SplitTop(34f * s, gap);
        var (favorites, searchBox) = searchRow.SplitRight(MathF.Min(ui.Need(FavoritesLabel), searchRow.W * 0.4f), gap);
        var (filterRow, listArea) = rest.SplitTop(30f * s, gap);
        var (categoryBox, afterCategory) = filterRow.SplitLeft(MathF.Min(210f * s, filterRow.W * 0.36f), gap);
        var (sourceBox, afterSource) = afterCategory.SplitLeft(MathF.Min(210f * s, afterCategory.W * 0.55f), gap);
        var (clear, counter) = afterSource.SplitLeft(MathF.Min(ui.Need(Texts.Get("spawn.clear")), afterSource.W * 0.6f), gap);
        var (bar, list) = listArea.SplitRight(5f * s, 4f * s);

        Box inner = card.Inset(14f * s);
        var (buttons, cardTop) = inner.SplitBottom(34f * 2f * s + gap, gap);
        var (toInventory, atCursor) = buttons.SplitTop(34f * s, gap);
        var (quantityRow, cardTop2) = cardTop.SplitBottom(32f * s, gap);
        var (minus, quantityRest) = quantityRow.SplitRight(MathF.Min(150f * s, quantityRow.W)).Right.SplitLeft(32f * s, 4f * s);
        var (plus, quantityBox) = quantityRest.SplitRight(32f * s, 4f * s);
        var (iconRow, text) = cardTop2.SplitTop(MathF.Min(110f * s, cardTop2.H * 0.4f), gap);
        float starNeed = MathF.Max(ui.Need("★ " + Texts.Get("spawn.unfavorite")), ui.Need("+ " + Texts.Get("spawn.favorite")));
        var (star, icon) = iconRow.SplitRight(MathF.Min(starNeed, iconRow.W * 0.55f), gap);
        star = star.SplitTop(30f * s).Top;
        return new Layout(searchBox, favorites, categoryBox, sourceBox, clear, counter, list, bar, card, icon, text, minus, quantityBox, plus,
            toInventory, atCursor, star);
    }

    private static string FavoritesLabel => "★ " + Texts.Get("spawn.category.favorites");

    public void Update(Box page)
    {
        Layout l = Lay(page);
        search.Place(l.Search, ui.S);
        quantity.Place(l.Quantity, ui.S);
        quantity.Box.Visible = selected is not null && search.Box.Visible;
        // Enter right after typing spawns from the list as typed, not from the one before. The keys act only while no text
        // box but the page's own has the keyboard (the chat's Enter and arrows are the chat's).
        bool keys = Ui.KeyboardFor(search.Box, quantity.Box);
        if (searchDirty && (Timing.TotalTime - searchChangedAt >= SearchDelay || keys && PlayerInput.KeyHit(Keys.Enter)))
        {
            Filter(newSearch: true);
        }
        if (window.PopupOpen)
        {
            return;
        }

        // Filters.
        if (ui.Clicked(l.Favorites))
        {
            category = category == FavoritesCategory ? 0 : FavoritesCategory;
            Filter();
        }
        if (ui.Clicked(l.Category))
        {
            window.OpenPopup(l.Category, categoryOptions, category, value =>
            {
                category = value;
                Filter();
            });
        }
        if (ui.Clicked(l.Source))
        {
            var options = new List<(string, int)> { (Texts.Get("spawn.packages.all"), 0) };
            options.AddRange(sources.Select((name, i) => (name, i + 1)));
            window.OpenPopup(l.Source, options, source, value =>
            {
                source = value;
                Filter();
            });
        }
        if (ui.Clicked(l.Clear))
        {
            category = source = 0;
            search.Text = "";
            Filter();
            FocusSearch();
        }
        window.Hint(l.Clear, "spawn.clear.tooltip");
        window.Hint(l.Search, "spawn.search.tooltip");
        window.HintText(l.Counter, Counter);

        // The list: the wheel, the bar, a click chooses, the keyboard moves the choice.
        int visible = visibleRows = Rows.Fit(l.List.H, RowHeight * ui.S);
        rows.Update(ui, l.List, l.Bar, filtered.Length, visible);
        for (int i = 0; i < visible && rows.First + i < filtered.Length; i++)
        {
            ItemPrefab entry = filtered[rows.First + i];
            Box row = Row(l.List, i);
            if (ui.Clicked(row))
            {
                Choose(entry);
            }
            if (ui.Over(row))
            {
                window.HintText(row, DisplayName(entry) + "\n" + entry.Identifier.Value + "\n" + Source(entry));
            }
        }
        int index = selected is null ? -1 : Array.IndexOf(filtered, selected);
        if (filtered.Length > 0 && Ui.KeyboardFor(search.Box))
        {
            int step = PlayerInput.KeyHit(Keys.Down) ? 1 : PlayerInput.KeyHit(Keys.Up) ? -1 : PlayerInput.KeyHit(Keys.PageDown) ? visible
                : PlayerInput.KeyHit(Keys.PageUp) ? -visible : 0;
            if (step != 0)
            {
                index = Math.Clamp(index + step, 0, filtered.Length - 1);
                Choose(filtered[index]);
                rows.Show(index, filtered.Length, visible);
            }
        }

        // The card.
        if (selected is { } item)
        {
            int wheel = ui.Wheel(l.Quantity);
            if (ui.Clicked(l.Minus))
            {
                wheel = -1;
            }
            if (ui.Clicked(l.Plus))
            {
                wheel = 1;
            }
            if (wheel != 0)
            {
                SetAmount(Amount + wheel * (PlayerInput.IsShiftDown() ? 10 : 1));
            }
            if (ui.Clicked(l.ToInventory) || keys && PlayerInput.KeyHit(Keys.Enter))
            {
                spawn(item, Amount, false);
            }
            if (ui.Clicked(l.AtCursor))
            {
                spawn(item, Amount, true);
            }
            if (ui.Clicked(l.Star))
            {
                ToggleFavorite(item);
            }
            window.Hint(l.ToInventory, "spawn.toInventory.tooltip");
            window.Hint(l.Star, "spawn.favorite.tooltip");
        }
    }

    private Box Row(Box list, int i) => new(list.X, list.Y + i * RowHeight * ui.S, list.W, RowHeight * ui.S - 2f * ui.S);

    private void Choose(ItemPrefab item)
    {
        if (selected == item)
        {
            return;
        }
        quantity.Box.Deselect();
        selected = item;
        quantity.Text = Amount.ToString(CultureInfo.InvariantCulture);
    }

    private void SetAmount(int amount)
    {
        if (selected is null)
        {
            return;
        }
        amount = Math.Clamp(amount, 1, SpawnSettings.MaxQuantity);
        amounts[selected.Identifier.Value] = amount;
        quantity.Text = amount.ToString(CultureInfo.InvariantCulture);
    }

    private void ToggleFavorite(ItemPrefab item)
    {
        string id = item.Identifier.Value;
        context.Settings.Update(s =>
        {
            if (s.Spawn.Favorites.RemoveAll(f => string.Equals(f, id, StringComparison.OrdinalIgnoreCase)) == 0)
            {
                s.Spawn.Favorites.Add(id);
            }
        });
        if (category == FavoritesCategory)
        {
            int first = rows.First;
            Filter();
            rows.Show(first, filtered.Length, 1);
        }
    }

    public void Paint(SpriteBatch sb, Box page)
    {
        Layout l = Lay(page);
        float s = ui.S;
        HashSet<string> favorites = Favorites;
        search.Paint(sb, ui, l.Search, Texts.Get("spawn.search.placeholder"));
        ui.Button(sb, l.Favorites, FavoritesLabel, category == FavoritesCategory ? ButtonKind.Primary : ButtonKind.Plain);
        string categoryLabel = categoryOptions.FirstOrDefault(o => o.Value == category).Label ?? "";
        window.Dropdown(sb, l.Category, categoryLabel, category != 0);
        window.Dropdown(sb, l.Source, source == 0 ? Texts.Get("spawn.packages.all") : sources[source - 1], source != 0);
        ui.Button(sb, l.Clear, Texts.Get("spawn.clear"), ButtonKind.Plain, category != 0 || source != 0 || search.Text.Length > 0);
        ui.Label(sb, Counter, new Vector2(l.Counter.Right, l.Counter.Center.Y), Theme.Ink * 0.55f, new Vector2(1f, 0.5f), l.Counter.W);

        // The list.
        ui.Well(sb, new Box(l.List.X - 4f * s, l.List.Y - 4f * s, l.List.W + l.Bar.W + 12f * s, l.List.H + 8f * s));
        int visible = Rows.Fit(l.List.H, RowHeight * s);
        for (int i = 0; i < visible && rows.First + i < filtered.Length; i++)
        {
            ItemPrefab item = filtered[rows.First + i];
            Box row = Row(l.List, i);
            bool chosen = item == selected, hover = ui.Over(row) && !window.PopupOpen;
            if (chosen || hover)
            {
                Draw.Fill(sb, row.Min, row.Max, (chosen ? Theme.Lock : Theme.Ink) * (chosen ? 0.12f : 0.06f));
            }
            if (chosen)
            {
                Draw.Line(sb, row.Min, new Vector2(row.X, row.Bottom), Theme.Lock, ui.Line * 2f, shadow: false);
            }
            Ui.Icon(sb, item, new Box(row.X + 8f * s, row.Y + 4f * s, row.H - 8f * s, row.H - 8f * s));
            float textX = row.X + row.H + 8f * s;
            var (sourceBox, nameBox) = new Box(textX, row.Y, row.Right - textX - 8f * s, row.H).SplitRight(MathF.Min(170f * s, row.W * 0.3f), 8f * s);
            bool favorite = favorites.Contains(item.Identifier.Value);
            string name = (favorite ? "★ " : "") + DisplayName(item);
            ui.Label(sb, name, new Vector2(nameBox.X, row.Y + row.H * 0.32f), chosen ? Theme.Lock : favorite ? Theme.LaserLocked : Theme.Ink, new Vector2(0f, 0.5f), nameBox.W);
            ui.Label(sb, item.Identifier.Value, new Vector2(nameBox.X, row.Y + row.H * 0.72f), Theme.Ink * 0.45f, new Vector2(0f, 0.5f), nameBox.W);
            ui.Label(sb, Source(item), new Vector2(sourceBox.Right, row.Center.Y), Theme.Friendly * 0.7f, new Vector2(1f, 0.5f), sourceBox.W);
        }
        if (filtered.Length == 0)
        {
            ui.Paragraph(sb, l.List.Inset(20f * s), Texts.Get(category == FavoritesCategory ? "spawn.empty.favorites" : "spawn.empty"), Theme.Ink * 0.5f);
        }
        ui.ScrollBar(sb, l.Bar, rows.First, visible, filtered.Length);

        DrawCard(sb, l, favorites);
    }

    private void DrawCard(SpriteBatch sb, Layout l, HashSet<string> favorites)
    {
        float s = ui.S;
        ui.Well(sb, l.Card);
        if (selected is not { } item)
        {
            ui.Paragraph(sb, l.Card.Inset(24f * s), Texts.Get("spawn.pick"), Theme.Ink * 0.5f);
            return;
        }
        Ui.Icon(sb, item, l.CardIcon);
        bool favorite = favorites.Contains(item.Identifier.Value);
        ui.Button(sb, l.Star, (favorite ? "★ " : "+ ") + Texts.Get(favorite ? "spawn.unfavorite" : "spawn.favorite"), favorite ? ButtonKind.Primary : ButtonKind.Plain);

        // Name (larger), identifier, source and categories, then the description wrapped to the room left.
        Box text = l.CardText;
        string name = FitLarge(DisplayName(item), text.W);
        Vector2 nameSize = GUIStyle.Font.MeasureString(name);
        Draw.Text(sb, GUIStyle.Font, name, text.Min, Theme.Ink, Vector2.Zero, nameSize);
        float y = text.Y + nameSize.Y + 2f * s;
        ui.Label(sb, item.Identifier.Value, new Vector2(text.X, y), Theme.Ink * 0.5f, Vector2.Zero, text.W);
        y += ui.Text.Measure("Ag").Y + 6f * s;
        Card shown = CardOf(item);
        float x = text.X;
        x += ui.Tag(sb, new Vector2(x, y), Source(item), Theme.Friendly, Vector2.Zero, text.W) + 6f * s;
        foreach (string category in shown.Categories)
        {
            if (x < text.Right - 40f * s)
            {
                x += ui.Tag(sb, new Vector2(x, y), category, Theme.Ink * 0.75f, Vector2.Zero, text.Right - x) + 6f * s;
            }
        }
        y += ui.Text.Measure("Ag").Y + 12f * s;
        ui.Paragraph(sb, new Box(text.X, y, text.W, MathF.Max(text.Bottom - y, 0f)), shown.Description, Theme.Ink * 0.75f);

        // Quantity and the two ways to spawn.
        ui.Label(sb, shown.QuantityLabel, new Vector2(l.Card.X + 14f * s, l.Quantity.Center.Y), Theme.Friendly * 0.9f,
            new Vector2(0f, 0.5f), l.Minus.X - l.Card.X - 24f * s);
        ui.Button(sb, l.Minus, "−", ButtonKind.Plain, Amount > 1);
        quantity.Paint(sb, ui, l.Quantity, "1");
        ui.Button(sb, l.Plus, "+", ButtonKind.Plain, Amount < SpawnSettings.MaxQuantity);
        ui.Button(sb, l.ToInventory, Texts.Get("spawn.toInventory"), ButtonKind.Primary);
        ui.Button(sb, l.AtCursor, Texts.Get("spawn.atCursor"));
    }

    /// <summary>The card's texts for <paramref name="item"/>: made when the item or the language changes.</summary>
    private Card CardOf(ItemPrefab item)
    {
        int version = TextManager.LanguageVersion * 31 + Texts.Localizer.Version;
        if (card is not { } known || known.Item != item || known.Version != version)
        {
            string text = string.IsNullOrWhiteSpace(item.Description?.Value) ? "" : RichString.Rich(item.Description).SanitizedValue;
            string[] categories = Enum.GetValues<MapEntityCategory>().Where(v => v != MapEntityCategory.None && (item.Category & v) != 0).Select(CategoryName).ToArray();
            card = known = new Card(item, version, text, categories, Texts.Get("spawn.quantity").ToUpperInvariant());
        }
        return known;
    }

    /// <summary>How many items are listed, of how many, and how many are favourites (formatted once per filtering).</summary>
    private string Counter
    {
        get
        {
            HashSet<string> set = Favorites;
            return counter ??= Texts.Localizer.Format("spawn.count", filtered.Length, items.Length, items.Count(p => set.Contains(p.Identifier.Value)));
        }
    }

    private string? counter;

    /// <summary><paramref name="value"/> in the larger font, shortened to <paramref name="width"/>; the last one kept.</summary>
    private string FitLarge(string value, float width)
    {
        if (large is { } known && known.Value == value && known.Width == (int)width)
        {
            return known.Fit;
        }
        string fit = "…";
        if (GUIStyle.Font.MeasureString(value).X <= width)
        {
            fit = value;
        }
        else
        {
            for (int length = value.Length - 1; length > 0; length--)
            {
                string cut = string.Concat(value.AsSpan(0, length).TrimEnd(), "…");
                if (GUIStyle.Font.MeasureString(cut).X <= width)
                {
                    fit = cut;
                    break;
                }
            }
        }
        large = (value, (int)width, fit);
        return fit;
    }

    private (string Value, int Width, string Fit)? large;
}
