using Barotrauma;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.Presentation;

/// <summary>
/// Measured, formatted strings reused across frames, so per-frame labels (distances, times) allocate nothing after warm-up.
/// Cleared when the language, the UI scale or the game's text scale changes (<see cref="LayoutVersion"/>).
/// </summary>
internal sealed class TextCache
{
    /// <summary>
    /// Changes whenever measured text changes size: the game's language, the UI scale <paramref name="scale"/> the text is
    /// laid out at, and the game's text scale (which sizes its fonts, <c>GUIStyle.RecalculateFonts</c>, and is not in
    /// <c>GUI.Scale</c>).
    /// </summary>
    public static int LayoutVersion(float scale) =>
        HashCode.Combine(GameSettings.CurrentConfig.Language, scale, GameSettings.CurrentConfig.Graphics.TextScale);

    /// <summary>Entries kept before the cache resets itself.</summary>
    private const int Capacity = 4096;

    private readonly Dictionary<(string Format, int Value), (string Text, Vector2 Size)> numbers = new();
    private readonly Dictionary<(string Format, int Value), (string Text, Vector2 Size)> tenths = new();
    private readonly Dictionary<(string Format, int Low, int High), (string Text, Vector2 Size)> ranges = new();
    private readonly Dictionary<(string Text, int Count), (string Text, Vector2 Size)> times = new();
    private readonly Dictionary<string, Vector2> sizes = new(StringComparer.Ordinal);
    private GUIFont? font;

    public void Reset(GUIFont newFont)
    {
        font = newFont;
        numbers.Clear();
        tenths.Clear();
        ranges.Clear();
        times.Clear();
        sizes.Clear();
    }

    /// <summary>One label for several of the same: "Crawler Egg ×4".</summary>
    public (string Text, Vector2 Size) Times(string text, int count)
    {
        var key = (text, count);
        if (times.TryGetValue(key, out var entry))
        {
            return entry;
        }
        if (times.Count >= Capacity)
        {
            times.Clear();
        }
        string label = text + " ×" + count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        entry = (label, Measure(label));
        times[key] = entry;
        return entry;
    }

    /// <summary>Formats a span of whole values with a composite format such as "{0} m": "5–8 m"; one value when they agree.</summary>
    public (string Text, Vector2 Size) Range(string format, int low, int high)
    {
        if (low == high)
        {
            return Number(format, low);
        }
        var key = (format, low, high);
        if (ranges.TryGetValue(key, out var entry))
        {
            return entry;
        }
        if (ranges.Count >= Capacity)
        {
            ranges.Clear();
        }
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        string text = string.Format(culture, format, low.ToString(culture) + "–" + high.ToString(culture));
        entry = (text, Measure(text));
        ranges[key] = entry;
        return entry;
    }

    /// <summary>Formats <paramref name="value"/> with a composite format such as "{0} m".</summary>
    public (string Text, Vector2 Size) Number(string format, int value)
    {
        if (numbers.TryGetValue((format, value), out var entry))
        {
            return entry;
        }
        if (numbers.Count >= Capacity)
        {
            numbers.Clear();
        }
        string text = string.Format(System.Globalization.CultureInfo.InvariantCulture, format, value);
        entry = (text, Measure(text));
        numbers[(format, value)] = entry;
        return entry;
    }

    /// <summary>Formats a value given in tenths with one decimal, e.g. 14 → "1.4 s" for the format "{0} s".</summary>
    public (string Text, Vector2 Size) Tenths(string format, int value)
    {
        var key = (format, value);
        if (this.tenths.TryGetValue(key, out var entry))
        {
            return entry;
        }
        if (this.tenths.Count >= Capacity)
        {
            this.tenths.Clear();
        }
        string text = string.Format(System.Globalization.CultureInfo.InvariantCulture, format,
            (value / 10f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
        entry = (text, Measure(text));
        this.tenths[key] = entry;
        return entry;
    }

    public Vector2 Measure(string text)
    {
        if (sizes.TryGetValue(text, out Vector2 size))
        {
            return size;
        }
        if (sizes.Count >= Capacity)
        {
            sizes.Clear();
        }
        size = font?.MeasureString(text) ?? Vector2.Zero;
        sizes[text] = size;
        return size;
    }
}
