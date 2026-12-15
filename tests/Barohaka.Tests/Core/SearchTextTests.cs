using Barohaka.Core.Spawning;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class SearchTextTests
{
    [Test]
    public static void Fold_DropsCaseAndAccents()
    {
        Check.Equal("acao rapida", SearchText.Fold("Ação Rápida"));
        Check.Equal("grosse", SearchText.Fold("GROSSE"));
        Check.Equal("елка", SearchText.Fold("Ёлка"), "Cyrillic stays Cyrillic, its diaeresis off too");
        Check.Equal("回復", SearchText.Fold("回復"));
    }

    [Test]
    public static void Matches_EveryWordAnywhereInTheKey()
    {
        string key = SearchText.Fold("Curativo\nantibleeding1\nVanilla");
        Check.True(SearchText.Matches(key, SearchText.Words("CURAT  vanil")), "words in any order and case");
        Check.True(SearchText.Matches(key, SearchText.Words("bleeding")), "inside the identifier");
        Check.False(SearchText.Matches(key, SearchText.Words("curativo morfina")), "every word must be there");
        Check.True(SearchText.Matches(key, SearchText.Words("   ")), "an empty search matches everything");
        Check.True(SearchText.Matches(SearchText.Fold("Cápsula de Ácido"), SearchText.Words("acido capsula")), "accents ignored on both sides");
    }
}
