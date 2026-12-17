using System.Globalization;
using Barotrauma;

namespace Barohaka.Client.Platform;

/// <summary>
/// The mod's texts, from the game's own text packs (content/texts, docs/adr/0021) under the prefix "barohaka.". The game
/// follows its language as it changes and falls back to English; a key in no pack at all reads as itself, so it shows.
/// One game string per key, made once.
/// </summary>
internal sealed class Texts
{
    private const string Prefix = "barohaka.";

    private readonly Dictionary<string, LocalizedString> strings = new(StringComparer.Ordinal);

    /// <summary>The text of <paramref name="key"/> in the game's language.</summary>
    public string Get(string key)
    {
        if (!strings.TryGetValue(key, out LocalizedString? text))
        {
            strings[key] = text = TextManager.Get(Prefix + key);
        }
        string value = text.Value;
        return value.Length == 0 ? key : value;
    }

    /// <summary>The text of <paramref name="key"/> with its {0}, {1} … filled in.</summary>
    public string Format(string key, params object[] args) => string.Format(CultureInfo.CurrentCulture, Get(key), args);
}
