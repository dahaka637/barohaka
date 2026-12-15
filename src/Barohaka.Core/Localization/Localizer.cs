using System.Text.Json;

namespace Barohaka.Core.Localization;

/// <summary>
/// The mod's own texts, per language, with a fallback chain: current language → English → the key itself. Texts live in
/// flat JSON files (<c>content/lang/&lt;code&gt;.json</c>) so a translation never touches code.
/// </summary>
public sealed class Localizer
{
    /// <summary>Language every text must exist in.</summary>
    public const string FallbackLanguage = "en";

    private readonly Dictionary<string, Dictionary<string, string>> languages = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string>? current;
    private Dictionary<string, string>? fallback;

    /// <summary>Code of the active language.</summary>
    public string Language { get; private set; } = FallbackLanguage;

    /// <summary>Increments whenever the active language or its texts change, so callers can refresh cached strings.</summary>
    public int Version { get; private set; }

    /// <summary>Codes of the loaded languages.</summary>
    public IEnumerable<string> Languages => languages.Keys;

    /// <summary>Adds (or replaces) a language from a flat JSON object. Returns false, with the reason, on bad JSON.</summary>
    public bool TryLoad(string code, string json, out string? error)
    {
        error = null;
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                error = "root is not an object";
                return false;
            }
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.String)
                {
                    entries[property.Name] = property.Value.GetString()!;
                }
            }
        }
        catch (JsonException e)
        {
            error = e.Message;
            return false;
        }
        languages[code] = entries;
        Select(Language);
        return true;
    }

    /// <summary>Activates <paramref name="code"/> (falls back to English if it is not loaded).</summary>
    public void Select(string code)
    {
        string chosen = languages.ContainsKey(code) ? code : FallbackLanguage;
        languages.TryGetValue(chosen, out current);
        languages.TryGetValue(FallbackLanguage, out fallback);
        Language = chosen;
        Version++;
    }

    /// <summary>The text for <paramref name="key"/>.</summary>
    public string Get(string key) =>
        current is not null && current.TryGetValue(key, out string? text) ? text
        : fallback is not null && fallback.TryGetValue(key, out text) ? text
        : key;

    /// <summary>The text for <paramref name="key"/> with <c>{0}</c>, <c>{1}</c>… replaced. Allocates: not for per-frame use.</summary>
    public string Format(string key, params object[] arguments) => string.Format(System.Globalization.CultureInfo.InvariantCulture, Get(key), arguments);

    /// <summary>Keys present in English but missing from <paramref name="code"/> (used by tests to keep translations complete).</summary>
    public IEnumerable<string> MissingKeys(string code)
    {
        if (!languages.TryGetValue(code, out var target) || fallback is null)
        {
            return fallback?.Keys ?? Enumerable.Empty<string>();
        }
        return fallback.Keys.Where(key => !target.ContainsKey(key));
    }
}
