using System.Reflection;
using Barohaka.Core.Localization;
using Barohaka.Diagnostics;
using Barotrauma;

namespace Barohaka.Localization;

/// <summary>
/// The mod's texts, loaded from the JSON files embedded in the assembly. Follows the game's language unless the settings
/// name one; languages without a translation fall back to English (docs/04-visual-language.md §6).
/// </summary>
internal static class Texts
{
    /// <summary>Game language names (TextPack identifiers) → our file codes.</summary>
    private static readonly Dictionary<string, string> GameLanguages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["English"] = "en",
        ["Brazilian Portuguese"] = "pt-BR",
        ["Castilian Spanish"] = "es",
        ["Latinamerican Spanish"] = "es",
        ["French"] = "fr",
        ["German"] = "de",
        ["Russian"] = "ru",
        ["Polish"] = "pl",
        ["Simplified Chinese"] = "zh-CN",
        ["Traditional Chinese"] = "zh-TW",
        ["Japanese"] = "ja",
        ["Korean"] = "ko",
        ["Turkish"] = "tr",
    };

    public static Localizer Localizer { get; } = new();

    public static string Get(string key) => Localizer.Get(key);

    public static void Load()
    {
        Assembly assembly = typeof(Texts).Assembly;
        foreach (string resource in assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith("lang.", StringComparison.Ordinal) || !resource.EndsWith(".json", StringComparison.Ordinal))
            {
                continue;
            }
            string code = resource["lang.".Length..^".json".Length];
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            if (!Localizer.TryLoad(code, reader.ReadToEnd(), out string? error))
            {
                Log.Error("texts", $"{resource}: {error}");
            }
        }
    }

    /// <summary>Selects the language from the setting ("auto" follows the game).</summary>
    public static void Select(string setting)
    {
        string code = setting;
        if (string.Equals(setting, "auto", StringComparison.OrdinalIgnoreCase))
        {
            string game = GameSettings.CurrentConfig.Language.Value.Value ?? "";
            code = GameLanguages.TryGetValue(game, out string? mapped) ? mapped : Localizer.FallbackLanguage;
        }
        if (code != Localizer.Language)
        {
            Localizer.Select(code);
        }
    }
}
