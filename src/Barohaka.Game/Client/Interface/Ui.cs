using Barohaka.Rendering;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Interface;

/// <summary>A rectangle on screen, pixels.</summary>
internal readonly record struct Box(float X, float Y, float W, float H)
{
    public Vector2 Min => new(X, Y);

    public Vector2 Max => new(X + W, Y + H);

    public float Right => X + W;

    public float Bottom => Y + H;

    public Vector2 Center => new(X + W / 2f, Y + H / 2f);

    public bool Contains(Vector2 point) => point.X >= X && point.X < X + W && point.Y >= Y && point.Y < Y + H;

    public Box Inset(float d) => new(X + d, Y + d, MathF.Max(W - 2f * d, 0f), MathF.Max(H - 2f * d, 0f));

    public Box Inset(float horizontal, float vertical) => new(X + horizontal, Y + vertical, MathF.Max(W - 2f * horizontal, 0f), MathF.Max(H - 2f * vertical, 0f));

    /// <summary>The strip of <paramref name="height"/> at the top, and what is left under it after <paramref name="gap"/>.</summary>
    public (Box Top, Box Remaining) SplitTop(float height, float gap = 0f) =>
        (new Box(X, Y, W, height), new Box(X, Y + height + gap, W, MathF.Max(H - height - gap, 0f)));

    /// <summary>The strip of <paramref name="height"/> at the bottom, and what is left above it after <paramref name="gap"/>.</summary>
    public (Box Bottom, Box Remaining) SplitBottom(float height, float gap = 0f) =>
        (new Box(X, Y + H - height, W, height), new Box(X, Y, W, MathF.Max(H - height - gap, 0f)));

    /// <summary>The column of <paramref name="width"/> on the left, and what is left beside it after <paramref name="gap"/>.</summary>
    public (Box Left, Box Remaining) SplitLeft(float width, float gap = 0f) =>
        (new Box(X, Y, width, H), new Box(X + width + gap, Y, MathF.Max(W - width - gap, 0f), H));

    /// <summary>The column of <paramref name="width"/> on the right, and what is left beside it after <paramref name="gap"/>.</summary>
    public (Box Right, Box Remaining) SplitRight(float width, float gap = 0f) =>
        (new Box(X + W - width, Y, width, H), new Box(X, Y, MathF.Max(W - width - gap, 0f), H));
}

/// <summary>How a button reads: a plain action, the page's main action, a destructive one, or one waiting for its second click.</summary>
internal enum ButtonKind : byte { Plain, Primary, Danger, Armed }

/// <summary>
/// The F3 window's immediate-mode kit, in the mod's own look (the free camera's menu and the map: a dark plate, thin
/// brackets, bone ink, amber for what is chosen or primary, vermilion for danger). Input is read once per update
/// (<see cref="Read"/>) and a click or a wheel turn goes to the first element that takes it, so overlapping elements (a
/// list under an open pop-up) never both react. A click counts only where the button also went down (the end of a drag
/// is no click) and only while the mouse is on the window (not on a game dialog over it). Every text is measured and
/// shortened with an ellipsis to its room. Sizes follow the game's interface scale, as its fonts do.
/// </summary>
internal sealed class Ui(TextCache text)
{
    public float S { get; private set; } = 1f;

    public Vector2 Mouse { get; private set; }

    public bool Held { get; private set; }

    private bool click, clickTaken, wheelTaken;
    private int wheel;
    private static readonly Vector2 Nowhere = new(-1e5f, -1e5f);
    // Where the mouse button last went down: a release elsewhere (the end of a drag) is no click.
    private Vector2 pressedAt = Nowhere;
    private readonly Dictionary<(string Text, int Width), string> fitted = [];
    private readonly Dictionary<(string Text, int Width), string[]> wrapped = [];

    public TextCache Text => text;

    /// <summary>The mouse for this frame; <paramref name="mouseOnWindow"/> false (a game dialog is over it) reads no mouse at all.</summary>
    public void Read(bool mouseOnWindow)
    {
        if (S != GUI.Scale)
        {
            // Another size of the fonts: every fitted or wrapped text again.
            fitted.Clear();
            wrapped.Clear();
        }
        S = GUI.Scale;
        clickTaken = wheelTaken = false;
        if (!mouseOnWindow)
        {
            Mouse = Nowhere;
            click = Held = false;
            wheel = 0;
            return;
        }
        Mouse = PlayerInput.MousePosition;
        if (PlayerInput.PrimaryMouseButtonDown())
        {
            pressedAt = Mouse;
        }
        click = PlayerInput.PrimaryMouseButtonClicked();
        Held = PlayerInput.PrimaryMouseButtonHeld();
        wheel = PlayerInput.ScrollWheelSpeed;
    }

    /// <summary>Forgets a press made before the window opened.</summary>
    public void Forget() => pressedAt = Nowhere;

    /// <summary>True when no text box has the keyboard, or one of <paramref name="own"/> has it (not the chat, say).</summary>
    public static bool KeyboardFor(GUITextBox? own = null, GUITextBox? other = null)
    {
        object? subscriber = GUI.KeyboardDispatcher.Subscriber;
        return subscriber is null || ReferenceEquals(subscriber, own) || ReferenceEquals(subscriber, other);
    }

    public bool Over(Box box) => box.Contains(Mouse);

    /// <summary>True once per click inside <paramref name="box"/>; the click is then taken.</summary>
    public bool Clicked(Box box)
    {
        if (clickTaken || !click || !Over(box) || !box.Contains(pressedAt))
        {
            return false;
        }
        clickTaken = true;
        return true;
    }

    /// <summary>The wheel's notches over <paramref name="box"/> (positive away from the player), taken.</summary>
    public int Wheel(Box box)
    {
        if (wheelTaken || wheel == 0 || !Over(box))
        {
            return 0;
        }
        wheelTaken = true;
        return Math.Sign(wheel) * Math.Max(1, Math.Abs(wheel) / 120);
    }

    /// <summary><paramref name="value"/> shortened with an ellipsis to fit <paramref name="width"/> pixels (small font).</summary>
    public string Fit(string value, float width)
    {
        if (string.IsNullOrEmpty(value) || text.Measure(value).X <= width)
        {
            return value;
        }
        var key = (value, (int)width);
        if (fitted.TryGetValue(key, out string? cut))
        {
            return cut;
        }
        int low = 0, high = value.Length;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            // Measured by the font itself: the shared cache would fill with every trial.
            if (GUIStyle.SmallFont.MeasureString(string.Concat(value.AsSpan(0, middle).TrimEnd(), "…")).X <= width)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }
        cut = low == 0 ? "…" : string.Concat(value.AsSpan(0, low).TrimEnd(), "…");
        if (fitted.Count > 4096)
        {
            fitted.Clear();
        }
        fitted[key] = cut;
        return cut;
    }

    /// <summary>The width a button needs to show <paramref name="label"/> whole, with its margins.</summary>
    public float Need(string label) => text.Measure(label).X + 28f * S;

    /// <summary>
    /// <paramref name="area"/> cut into boxes side by side, <paramref name="gap"/> apart, each in proportion to what it needs
    /// (<see cref="Need"/>): wider alike when there is room to spare, narrower alike when there is not.
    /// </summary>
    public static Box[] Spread(Box area, float gap, params float[] needs)
    {
        float total = needs.Sum(), room = MathF.Max(area.W - gap * (needs.Length - 1), 0f), x = area.X;
        var boxes = new Box[needs.Length];
        for (int i = 0; i < needs.Length; i++)
        {
            float width = total <= 0f ? room / needs.Length : room * needs[i] / total;
            boxes[i] = new Box(x, area.Y, width, area.H);
            x += width + gap;
        }
        return boxes;
    }

    /// <summary><paramref name="value"/> wrapped to <paramref name="width"/> pixels (small font), its own line breaks kept.</summary>
    public string[] Wrap(string value, float width)
    {
        var key = (value, (int)width);
        if (!wrapped.TryGetValue(key, out string[]? lines))
        {
            if (wrapped.Count > 256)
            {
                wrapped.Clear();
            }
            lines = value.Length == 0 ? [] : value.Split('\n').SelectMany(line => ToolBox.WrapText((LocalizedString)line, width, GUIStyle.SmallFont).Value.Split('\n')).ToArray();
            wrapped[key] = lines;
        }
        return lines;
    }

    // ---- Painting -------------------------------------------------------------------------------------------------

    public float Line => MathF.Max(1f, Theme.Stroke * S);

    /// <summary>The window's plate: dark, a hairline edge, bracketed corners.</summary>
    public void Plate(SpriteBatch sb, Box box, Color accent, float alpha = 0.9f)
    {
        Draw.Fill(sb, box.Min, box.Max, Theme.Shadow * alpha);
        Draw.Line(sb, box.Min, new Vector2(box.Right, box.Y), accent * 0.25f, Line, shadow: false);
        Draw.Line(sb, new Vector2(box.X, box.Bottom), box.Max, accent * 0.25f, Line, shadow: false);
        Draw.Line(sb, box.Min, new Vector2(box.X, box.Bottom), accent * 0.25f, Line, shadow: false);
        Draw.Line(sb, new Vector2(box.Right, box.Y), box.Max, accent * 0.25f, Line, shadow: false);
        Draw.Brackets(sb, box.Min, box.Max, 14f * S, accent, Line * 1.3f);
    }

    /// <summary>A sunken well for a list or a card.</summary>
    public void Well(SpriteBatch sb, Box box)
    {
        Draw.Fill(sb, box.Min, box.Max, Theme.Shadow * 0.45f);
        Draw.Brackets(sb, box.Min, box.Max, 6f * S, Theme.Ink * 0.25f, Line);
    }

    /// <summary>A section's heading: small capitals in the accent, a hairline to the right.</summary>
    public void Heading(SpriteBatch sb, Box box, string title)
    {
        string fit = Fit(title, box.W);
        Vector2 size = text.Measure(fit);
        Draw.Text(sb, GUIStyle.SmallFont, fit, new Vector2(box.X, box.Center.Y), Theme.Friendly * 0.9f, new Vector2(0f, 0.5f), size);
        if (size.X + 10f * S < box.W)
        {
            Draw.Line(sb, new Vector2(box.X + size.X + 8f * S, box.Center.Y), new Vector2(box.Right, box.Center.Y), Theme.Friendly * 0.2f, Line, shadow: false);
        }
    }

    /// <summary>Text fitted to <paramref name="width"/>, anchored like <see cref="Draw.Text"/>.</summary>
    public void Label(SpriteBatch sb, string value, Vector2 at, Color color, Vector2 anchor, float width)
    {
        string fit = Fit(value, width);
        Draw.Text(sb, GUIStyle.SmallFont, fit, at, color, anchor, text.Measure(fit));
    }

    /// <summary>Text wrapped into <paramref name="box"/> from its top; when some is left out, the last line ends with an ellipsis.</summary>
    public void Paragraph(SpriteBatch sb, Box box, string value, Color color)
    {
        string[] lines = Wrap(value, box.W);
        float height = text.Measure("Ag").Y;
        int room = Math.Max(0, (int)(box.H / height));
        for (int i = 0; i < Math.Min(room, lines.Length); i++)
        {
            string line = i == room - 1 && lines.Length > room ? Fit(lines[i] + " …", box.W) : lines[i];
            Draw.Text(sb, GUIStyle.SmallFont, line, new Vector2(box.X, box.Y + i * height), color, Vector2.Zero, text.Measure(line));
        }
    }

    /// <summary>A button: a faint plate, brackets in its kind's colour (brighter under the mouse), its label centred and fitted.</summary>
    public void Button(SpriteBatch sb, Box box, string label, ButtonKind kind = ButtonKind.Plain, bool enabled = true)
    {
        bool hover = enabled && Over(box);
        Color accent = !enabled ? Theme.Ink * 0.3f
            : kind switch
            {
                ButtonKind.Primary => Theme.Lock,
                ButtonKind.Danger => Theme.Hostile,
                ButtonKind.Armed => Theme.Lock * (0.7f + 0.3f * MathF.Sin((float)Timing.TotalTime * 8f)),
                _ => Theme.Ink * 0.75f,
            };
        Draw.Fill(sb, box.Min, box.Max, (kind is ButtonKind.Primary or ButtonKind.Armed && enabled ? Theme.Lock : Theme.Ink) * (hover ? 0.16f : 0.06f));
        Draw.Brackets(sb, box.Min, box.Max, MathF.Min(8f * S, box.H / 2.5f), hover ? accent : accent * 0.8f, Line * (hover ? 1.4f : 1f));
        Color ink = !enabled ? Theme.Ink * 0.35f : kind == ButtonKind.Plain ? Theme.Ink * (hover ? 1f : 0.85f) : accent;
        Label(sb, label, box.Center, ink, new Vector2(0.5f, 0.5f), box.W - 12f * S);
    }

    /// <summary>A small tag (a slot, a count): its text in <paramref name="color"/> on a faint plate; returns its width.</summary>
    public float Tag(SpriteBatch sb, Vector2 at, string value, Color color, Vector2 anchor, float maxWidth = float.MaxValue)
    {
        string fit = Fit(value, maxWidth - 10f * S);
        Vector2 size = text.Measure(fit);
        var box = new Box(at.X - (size.X + 10f * S) * anchor.X, at.Y - (size.Y + 4f * S) * anchor.Y, size.X + 10f * S, size.Y + 4f * S);
        Draw.Fill(sb, box.Min, box.Max, color * 0.14f);
        Draw.Line(sb, new Vector2(box.X, box.Y), new Vector2(box.X, box.Bottom), color * 0.8f, Line * 1.5f, shadow: false);
        Draw.Text(sb, GUIStyle.SmallFont, fit, box.Center, color, new Vector2(0.5f, 0.5f), size);
        return box.W;
    }

    /// <summary>An item's icon fitted into <paramref name="box"/>, in the item's own colour.</summary>
    public static void Icon(SpriteBatch sb, ItemPrefab? prefab, Box box, float alpha = 1f)
    {
        if (prefab is null || (prefab.InventoryIcon ?? prefab.Sprite) is not { } sprite || sprite.size.X <= 0f || sprite.size.Y <= 0f)
        {
            return;
        }
        float scale = MathF.Min(box.W / sprite.size.X, box.H / sprite.size.Y);
        Color color = prefab.InventoryIcon is not null ? prefab.InventoryIconColor : prefab.SpriteColor;
        sprite.Draw(sb, box.Center, color * alpha, sprite.size / 2f, 0f, scale);
    }

    /// <summary>A hint by the mouse: <paramref name="value"/> wrapped on a dark plate, kept on the screen.</summary>
    public void Tooltip(SpriteBatch sb, string value)
    {
        string[] lines = Wrap(value, 360f * S);
        float lineHeight = text.Measure("Ag").Y, widest = 0f;
        foreach (string line in lines)
        {
            widest = MathF.Max(widest, text.Measure(line).X);
        }
        Vector2 pad = new(10f * S, 7f * S), size = new Vector2(widest, lines.Length * lineHeight) + pad * 2f;
        float x = MathF.Min(Mouse.X + 16f * S, GameMain.GraphicsWidth - size.X - 4f * S);
        float y = Mouse.Y + 22f * S;
        if (y + size.Y > GameMain.GraphicsHeight - 4f * S)
        {
            y = Mouse.Y - 10f * S - size.Y;
        }
        var box = new Box(x, y, size.X, size.Y);
        Draw.Fill(sb, box.Min, box.Max, Theme.Shadow * 0.94f);
        Draw.Brackets(sb, box.Min, box.Max, 5f * S, Theme.Ink * 0.55f, Line);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            Draw.Text(sb, GUIStyle.SmallFont, line, new Vector2(box.X + pad.X, box.Y + pad.Y + i * lineHeight), Theme.Ink * 0.9f, Vector2.Zero, text.Measure(line));
        }
    }

    /// <summary>Paints a window at full opacity whatever the HUD's own opacity is; a failure is logged under <paramref name="area"/>.</summary>
    public static void Opaque(SpriteBatch sb, Action<SpriteBatch> paint, string area)
    {
        float opacity = Draw.Opacity;
        Draw.Opacity = 1f;
        try
        {
            paint(sb);
        }
        catch (Exception e)
        {
            Diagnostics.Log.Error(area, e);
        }
        finally
        {
            Draw.Opacity = opacity;
        }
    }

    /// <summary>A thin scroll bar along <paramref name="track"/> for rows <paramref name="first"/>.. of <paramref name="total"/>.</summary>
    public void ScrollBar(SpriteBatch sb, Box track, int first, int visible, int total)
    {
        if (total <= visible || total == 0)
        {
            return;
        }
        Draw.Fill(sb, track.Min, track.Max, Theme.Ink * 0.08f);
        float height = MathF.Max(track.H * visible / total, 14f * S);
        float top = track.Y + (track.H - height) * first / MathF.Max(total - visible, 1);
        Draw.Fill(sb, new Vector2(track.X, top), new Vector2(track.Right, top + height), Theme.Ink * (Over(track) ? 0.55f : 0.35f));
    }
}

/// <summary>
/// A list scrolled by whole rows (no partly drawn row to clip): the wheel over it, a drag on its bar, and kept around the
/// chosen row when the keyboard moves it.
/// </summary>
internal sealed class Rows
{
    public int First { get; private set; }

    private bool dragging;

    /// <summary>Rows that fit in <paramref name="height"/>.</summary>
    public static int Fit(float height, float row) => Math.Max(1, (int)(height / row));

    public void Update(Ui ui, Box list, Box bar, int total, int visible)
    {
        First -= ui.Wheel(list) * 3;
        if (ui.Held && (dragging || ui.Over(bar)) && total > visible)
        {
            dragging = true;
            float t = Math.Clamp((ui.Mouse.Y - bar.Y) / MathF.Max(bar.H, 1f), 0f, 1f);
            First = (int)MathF.Round(t * (total - visible));
        }
        else if (!ui.Held)
        {
            dragging = false;
        }
        Clamp(total, visible);
    }

    public void Clamp(int total, int visible) => First = Math.Clamp(First, 0, Math.Max(0, total - visible));

    /// <summary>Scrolls just enough for row <paramref name="index"/> to be in view.</summary>
    public void Show(int index, int total, int visible)
    {
        if (index < First)
        {
            First = index;
        }
        else if (index >= First + visible)
        {
            First = index - visible + 1;
        }
        Clamp(total, visible);
    }

    public void Top() => First = 0;
}

/// <summary>
/// A text field: the game's own text box (typing, accents, the clipboard, selection with the mouse) with no frame of its
/// own, laid over a well the window draws, its text in the window's ink. Its placeholder is drawn by the window while it
/// is empty and not focused.
/// </summary>
internal sealed class TextField
{
    public TextField(GUIComponent parent, int maxLength)
    {
        Box = new GUITextBox(new RectTransform(new Point(10, 10), parent.RectTransform), "", Theme.Ink, GUIStyle.SmallFont, Alignment.CenterLeft,
            style: null, color: Color.Transparent, createPenIcon: false)
        {
            MaxTextLength = maxLength,
            OverflowClip = true,
            CaretColor = Theme.Lock,
            SelectionColor = Theme.Lock * 0.35f,
            HoverColor = Color.Transparent,
            SelectedColor = Color.Transparent,
            PressedColor = Color.Transparent,
        };
        // Given no style, the game still styles the box's inner frame as a plain GUIFrame (the panel's sprites and
        // colour, the search and quantity fields looked like the game's) and its text block after the game's text box:
        // their backgrounds come off, so only the window's well shows (the styles' own sprite tables are left alone).
        Bare(Box.Frame);
        Bare(Box.TextBlock);
        GUITextBlock text = Box.TextBlock;
        text.TextColor = text.HoverTextColor = text.SelectedTextColor = text.HoverSelectedTextColor = Theme.Ink;
    }

    private static void Bare(GUIComponent component)
    {
        component.sprites = null;
        component.Color = component.HoverColor = component.SelectedColor = component.PressedColor = component.DisabledColor = Color.Transparent;
        component.OutlineColor = Color.Transparent;
    }

    public GUITextBox Box { get; }

    public string Text
    {
        get => Box.Text;
        set => Box.Text = value;
    }

    public bool Focused => Box.Selected;

    /// <summary>Lays the box over <paramref name="where"/> (screen pixels) for this frame, a few pixels in from the well's edge.</summary>
    public void Place(Box where, float s)
    {
        Box.RectTransform.AbsoluteOffset = new Point((int)(where.X + 6f * s), (int)where.Y);
        Box.RectTransform.NonScaledSize = new Point(Math.Max(1, (int)(where.W - 12f * s)), Math.Max(1, (int)where.H));
    }

    /// <summary>The well under the field and, when empty and unfocused, its placeholder.</summary>
    public void Paint(SpriteBatch sb, Ui ui, Box where, string placeholder)
    {
        Draw.Fill(sb, where.Min, where.Max, Theme.Shadow * 0.5f);
        Color edge = Focused ? Theme.Lock : ui.Over(where) ? Theme.Ink * 0.6f : Theme.Ink * 0.3f;
        Draw.Line(sb, new Vector2(where.X, where.Bottom), where.Max, edge, ui.Line * (Focused ? 1.5f : 1f), shadow: false);
        if (Text.Length == 0 && !Focused)
        {
            ui.Label(sb, placeholder, new Vector2(where.X + 8f * ui.S, where.Center.Y), Theme.Ink * 0.4f, new Vector2(0f, 0.5f), where.W - 16f * ui.S);
        }
    }
}
