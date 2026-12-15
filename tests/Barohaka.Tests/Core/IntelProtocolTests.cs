using Barohaka.Core.Intel;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class IntelProtocolTests
{
    [Test]
    public static void Line_RoundTrips()
    {
        string round = IntelProtocol.RoundKey("AbCd1234");
        Check.Equal(8, round.Length);
        Check.Equal(round, IntelProtocol.RoundKey("AbCd1234"), "the same seed gives the same key everywhere");
        Check.False(round == IntelProtocol.RoundKey("AbCd1235"));
        string line = IntelProtocol.Format(round, [512, 77, 512]);
        Check.Equal($"[F3I] {round} 77,512", line);
        Check.True(IntelProtocol.TryParse(line, out string back, out List<ushort> ids));
        Check.Equal(round, back);
        Check.Equal("77,512", string.Join(",", ids));
    }

    [Test]
    public static void Line_CarriesNone()
    {
        string line = IntelProtocol.Format(IntelProtocol.RoundKey("x"), []);
        Check.True(line.EndsWith(" -", StringComparison.Ordinal));
        Check.True(IntelProtocol.TryParse(line, out _, out List<ushort> ids));
        Check.Equal(0, ids.Count);
    }

    [Test]
    public static void Line_RefusesOtherLines()
    {
        Check.False(IntelProtocol.TryParse("[F3] 1 delivered 1 1 x", out _, out _));
        Check.False(IntelProtocol.TryParse("[F3I] zz 1", out _, out _));
        Check.False(IntelProtocol.TryParse("[F3I] 0000000g 1", out _, out _));
        Check.False(IntelProtocol.TryParse("[F3I] 00000001 1,x", out _, out _));
        Check.False(IntelProtocol.TryParse("[F3I] 00000001 70000", out _, out _));
        Check.False(IntelProtocol.TryParse("[F3I] 00000001", out _, out _));
        Check.False(IntelProtocol.TryParse(null, out _, out _));
    }
}
