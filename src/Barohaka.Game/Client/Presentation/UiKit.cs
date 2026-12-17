using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Presentation;

/// <summary>
/// The mod's window kit, immediate-mode, in its own look (a dark plate, thin brackets, bone ink, the accent for what is
/// chosen): input read once per update (<see cref="Read"/>), a click going to the first element that takes it, counted
/// only where the button also went down and while the mouse is on the window; every text measured and shortened with an
/// ellipsis to its room. Sizes follow the game's interface scale, as its fonts do. Drawn with the runtime's pen.
/// </summary>
internal sealed class UiKit(Pen pen, TextCache text)
{
    private static readonly Vector2 Nowhere = new(-1e5f, -1e5f);

    private readonly Dictionary<(string Text, int Width), string> fitted = [];
    private readonly Dictionary<(string Text, int Width), string[]> wrapped = [];
    private Vector2 pressedAt = Nowhere;
    private bool click, clickTaken;

    public float S { get; private set; } = 1f;

    public Vector2 Mouse { get; private set; }

    public Pen Pen => pen;

    public TextCache Text => text;

    public float Line => MathF.Max(1f, Theme.Stroke * S);

    /// <summary>The mouse for this frame; <paramref name="mouseOnWindow"/> false (a game dialog over it) reads none.</summary>
    public void Read(bool mouseOnWindow)
    {
        if (S != GUI.Scale)
        {
            fitted.Clear(); // another size of the fonts: every fitted or wrapped text again
            wrapped.Clear();
        }
        S = GUI.Scale;
        clickTaken = false;
        if (!mouseOnWindow)
        {
            (Mouse, click) = (Nowhere, false);
            return;
        }
        Mouse = PlayerInput.MousePosition;
        if (PlayerInput.PrimaryMouseButtonDown())
        {
            pressedAt = Mouse;
        }
        click = PlayerInput.PrimaryMouseButtonClicked();
    }

    /// <summary>Forgets a press made before the window opened.</summary>
    public void Forget() => pressedAt = Nowhere;

    public bool Over(Box box) => box.Contains(Mouse);

    /// <summary>True while the button is held after a press made inside <paramref name="box"/> (a drag that started there).</summary>
    public bool Dragging(Box box) => Mouse != Nowhere && PlayerInput.PrimaryMouseButtonHeld() && box.Contains(pressedAt);

    /// <summary>True when the last press was made inside <paramref name="box"/>.</summary>
    public bool PressedIn(Box box) => box.Contains(pressedAt);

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
        return fitted[key] = cut;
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

    /// <summary>The window's plate: dark, a hairline edge, bracketed corners.</summary>
    public void Plate(SpriteBatch sb, Box box, Color accent, float alpha = 0.9f)
    {
        pen.Fill(sb, box.Min, box.Max, Theme.Shadow * alpha);
        pen.Line(sb, box.Min, new Vector2(box.Right, box.Y), accent * 0.25f, Line, shadow: false);
        pen.Line(sb, new Vector2(box.X, box.Bottom), box.Max, accent * 0.25f, Line, shadow: false);
        pen.Line(sb, box.Min, new Vector2(box.X, box.Bottom), accent * 0.25f, Line, shadow: false);
        pen.Line(sb, new Vector2(box.Right, box.Y), box.Max, accent * 0.25f, Line, shadow: false);
        pen.Brackets(sb, box.Min, box.Max, 14f * S, accent, Line * 1.3f);
    }

    /// <summary>A section's heading: small capitals in the accent, a hairline to the right.</summary>
    public void Heading(SpriteBatch sb, Box box, string title)
    {
        string fit = Fit(title, box.W);
        Vector2 size = text.Measure(fit);
        pen.Text(sb, GUIStyle.SmallFont, fit, new Vector2(box.X, box.Center.Y), Theme.Friendly * 0.9f, new Vector2(0f, 0.5f), size);
        if (size.X + 10f * S < box.W)
        {
            pen.Line(sb, new Vector2(box.X + size.X + 8f * S, box.Center.Y), new Vector2(box.Right, box.Center.Y), Theme.Friendly * 0.2f, Line, shadow: false);
        }
    }

    /// <summary>Text fitted to <paramref name="width"/>, anchored like <see cref="Pen.Text"/>.</summary>
    public void Label(SpriteBatch sb, string value, Vector2 at, Color color, Vector2 anchor, float width)
    {
        string fit = Fit(value, width);
        pen.Text(sb, GUIStyle.SmallFont, fit, at, color, anchor, text.Measure(fit));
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
        float x = MathF.Min(Mouse.X + 16f * S, GameMain.GraphicsWidth - size.X - 4f * S), y = Mouse.Y + 22f * S;
        if (y + size.Y > GameMain.GraphicsHeight - 4f * S)
        {
            y = Mouse.Y - 10f * S - size.Y;
        }
        var box = new Box(x, y, size.X, size.Y);
        pen.Fill(sb, box.Min, box.Max, Theme.Shadow * 0.94f);
        pen.Brackets(sb, box.Min, box.Max, 5f * S, Theme.Ink * 0.55f, Line);
        for (int i = 0; i < lines.Length; i++)
        {
            pen.Text(sb, GUIStyle.SmallFont, lines[i], new Vector2(box.X + pad.X, box.Y + pad.Y + i * lineHeight), Theme.Ink * 0.9f, Vector2.Zero, text.Measure(lines[i]));
        }
    }

    /// <summary>Paints a window at full opacity whatever the HUD's own opacity is.</summary>
    public void Opaque(SpriteBatch sb, Action<SpriteBatch> paint)
    {
        float opacity = pen.Opacity;
        pen.Opacity = 1f;
        try
        {
            paint(sb);
        }
        finally
        {
            pen.Opacity = opacity;
        }
    }
}
