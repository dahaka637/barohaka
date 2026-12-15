using Barotrauma;
using Microsoft.Xna.Framework;

namespace Barohaka.Rendering;

/// <summary>
/// Measured, formatted strings reused across frames, so per-frame labels (distances, times) allocate nothing after warm-up.
/// Cleared when the language or the UI scale changes.
/// </summary>
internal sealed class TextCache
{
    /// <summary>Entries kept before the cache resets itself.</summary>
    private const int Capacity = 4096;

    private readonly Dictionary<(string Format, int Value), (string Text, Vector2 Size)> numbers = new();
    private readonly Dictionary<(string Format, int Value), (string Text, Vector2 Size)> tenths = new();
    private readonly Dictionary<string, Vector2> sizes = new(StringComparer.Ordinal);
    private GUIFont? font;

    public void Reset(GUIFont newFont)
    {
        font = newFont;
        numbers.Clear();
        tenths.Clear();
        sizes.Clear();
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
