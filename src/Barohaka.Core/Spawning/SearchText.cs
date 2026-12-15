using System.Globalization;
using System.Text;

namespace Barohaka.Core.Spawning;

/// <summary>
/// The catalogue's search: text folded once (lower case, accents taken off) so that matching a search is plain ordinal
/// containment, every word of the search somewhere in the item's folded name, identifier or source.
/// </summary>
public static class SearchText
{
    /// <summary><paramref name="value"/> in lower case with its accents (combining marks) taken off: "Ação" → "acao".</summary>
    public static string Fold(string value)
    {
        string decomposed = value.Normalize(NormalizationForm.FormD);
        var folded = new StringBuilder(decomposed.Length);
        foreach (char c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                folded.Append(char.ToLowerInvariant(c));
            }
        }
        return folded.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>The folded words of a search (split on white space).</summary>
    public static string[] Words(string search) =>
        search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Fold).ToArray();

    /// <summary>True when every one of <paramref name="words"/> (folded) is in <paramref name="key"/> (folded).</summary>
    public static bool Matches(string key, string[] words)
    {
        foreach (string word in words)
        {
            if (!key.Contains(word, StringComparison.Ordinal))
            {
                return false;
            }
        }
        return true;
    }
}
