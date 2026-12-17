using System.Text.RegularExpressions;
using System.Xml.Linq;
using Barohaka.Tests.Fixtures;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Content;

/// <summary>The mod's texts, in the game's own text packs (content/texts, docs/adr/0021).</summary>
public static class TextPackTests
{
    /// <summary>The game's languages (its Content/Texts folders).</summary>
    private static readonly string[] Languages =
    [
        "BrazilianPortuguese", "CastilianSpanish", "English", "French", "German", "Japanese", "Korean", "LatinamericanSpanish",
        "Polish", "Russian", "SimplifiedChinese", "TraditionalChinese", "Turkish",
    ];

    /// <summary>The visor's content keys, frozen with its identifiers.</summary>
    private static readonly string[] ContentKeys =
    [
        "entityname.barohaka", "entitydescription.barohaka", "afflictionname.barohaka_enhancedvision",
        "afflictiondescription.barohaka_enhancedvision", "disembarkperk.barohakavisors", "disembarkperkdescription.barohakavisors",
    ];

    private static readonly Regex Placeholder = new(@"\{(\d+)[^}]*\}", RegexOptions.Compiled);
    private static readonly Regex Cited = new(@"[Tt]exts?\.(?:Get|Format)\(""([A-Za-z0-9_.]+)""", RegexOptions.Compiled);

    [Test]
    public static void EveryGameLanguage_HasItsPack()
    {
        string[] files = Directory.GetFiles(Repo.Path("content", "texts"), "*.xml").Select(Path.GetFileNameWithoutExtension).Order().ToArray()!;
        Check.Equal(string.Join(",", Languages), string.Join(",", files));
    }

    [Test]
    public static void EveryKey_IsInEveryLanguage()
    {
        var english = Pack("English").Keys.ToHashSet();
        foreach (string language in Languages)
        {
            var keys = Pack(language).Keys.ToHashSet();
            Check.True(keys.SetEquals(english), $"{language}: missing {string.Join(", ", english.Except(keys))}; extra {string.Join(", ", keys.Except(english))}");
        }
    }

    [Test]
    public static void Placeholders_MatchEnglish()
    {
        Dictionary<string, string> english = Pack("English");
        foreach (string language in Languages)
        {
            foreach (var (key, text) in Pack(language))
            {
                string Holes(string s) => string.Join(",", Placeholder.Matches(s).Select(m => m.Groups[1].Value).Distinct().Order());
                Check.Equal(Holes(english[key]), Holes(text), $"{language} {key}");
            }
        }
    }

    [Test]
    public static void EveryKey_IsTheModsOwn()
    {
        foreach (string key in Pack("English").Keys)
        {
            Check.True(key.StartsWith("barohaka.", StringComparison.Ordinal) || ContentKeys.Contains(key), key);
        }
        Check.True(ContentKeys.All(Pack("English").ContainsKey), "the visor's content texts are there");
    }

    [Test]
    public static void EveryKeyTheCodeCites_Exists()
    {
        var english = Pack("English").Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        string src = Repo.Path("src");
        foreach (string file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains("/obj/") && !f.Contains("/bin/")))
        {
            foreach (Match match in Cited.Matches(File.ReadAllText(file)))
            {
                Check.True(english.Contains("barohaka." + match.Groups[1].Value), $"{Path.GetRelativePath(src, file)}: {match.Groups[1].Value}");
            }
        }
    }

    private static Dictionary<string, string> Pack(string language) =>
        XDocument.Load(Repo.Path("content", "texts", language + ".xml")).Root!.Elements()
            .ToDictionary(e => e.Name.LocalName, e => e.Value, StringComparer.Ordinal);
}
