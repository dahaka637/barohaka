using Barohaka.Core.Resilience;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class HandoverTests
{
    [Test]
    public static void Exiting_NeverHandsBack()
    {
        Check.False(Handover.HandsBack(exiting: true, playerListHasBarohaka: null));
        Check.False(Handover.HandsBack(exiting: true, playerListHasBarohaka: true));
        Check.False(Handover.HandsBack(exiting: true, playerListHasBarohaka: false));
    }

    [Test]
    public static void ServerList_HandsBackOnlyWhenThePlayersOwnListLacksTheMod()
    {
        Check.False(Handover.HandsBack(exiting: false, playerListHasBarohaka: true), "joining a server without it: nothing runs");
        Check.True(Handover.HandsBack(exiting: false, playerListHasBarohaka: false), "leaving a server that carried it");
    }

    [Test]
    public static void NoBackup_IsThePlayersOwnChange()
    {
        Check.True(Handover.HandsBack(exiting: false, playerListHasBarohaka: null), "disabled in the mods menu");
    }
}
