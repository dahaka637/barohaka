using Barohaka.Core.World;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class StructureRulesTests
{
    [Test]
    public static void TheOutpostThePlayerIsIn_IsAnOutpost_NotTheOwnSubmarine()
    {
        // The 2.0.x called a structure "own" when the player stood in it, so an outpost read OWN HULL.
        var outpost = new StructureFacts(PlayersSubmarine: false, SameTeam: true, HasTeam: true, Type: StructureType.Outpost);
        Check.Equal(StructureKind.Outpost, StructureRules.Kind(outpost));
        Check.Equal("structure.outpost", StructureRules.TextKey(StructureKind.Outpost));
    }

    [Test]
    public static void ThePlayersSubmarine_IsOwn_AndATeammatesIsOwnTeam()
    {
        Check.Equal(StructureKind.Own, StructureRules.Kind(new StructureFacts(true, true, true, StructureType.Player)));
        Check.Equal(StructureKind.OwnTeam, StructureRules.Kind(new StructureFacts(false, true, true, StructureType.Player)));
        Check.Equal(StructureKind.Other, StructureRules.Kind(new StructureFacts(false, false, true, StructureType.Player)), "the other team's");
        Check.Equal(StructureKind.Other, StructureRules.Kind(new StructureFacts(false, false, false, StructureType.Ai)), "an AI submarine");
    }

    [Test]
    public static void Places_AreTheirKind_WhoeverOwnsThem()
    {
        Check.Equal(StructureKind.Wreck, StructureRules.Kind(new StructureFacts(false, false, false, StructureType.Wreck)));
        Check.Equal(StructureKind.Ruin, StructureRules.Kind(new StructureFacts(false, false, false, StructureType.Ruin)));
        Check.Equal(StructureKind.Beacon, StructureRules.Kind(new StructureFacts(false, false, false, StructureType.BeaconStation)));
        Check.Equal(StructureKind.Outpost, StructureRules.Kind(new StructureFacts(false, false, false, StructureType.OutpostModule)));
        Check.True(StructureRules.IsPlace(StructureKind.Wreck) && !StructureRules.IsPlace(StructureKind.OwnTeam));
    }

    [Test]
    public static void EveryKind_HasItsOwnWordOnTheHud()
    {
        var keys = Enum.GetValues<StructureKind>().Select(StructureRules.TextKey).ToList();
        Check.Equal(keys.Count, keys.Distinct().Count(), string.Join(", ", keys));
        Check.True(keys.All(k => k.StartsWith("structure.", StringComparison.Ordinal)));
        Check.False(StructureRules.TextKey(StructureKind.Outpost) == StructureRules.TextKey(StructureKind.Own), "an outpost's wall is never the own hull");
    }
}
