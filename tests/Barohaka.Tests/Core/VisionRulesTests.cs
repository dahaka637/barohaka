using Barohaka.Core.Vision;
using Barohaka.Core.World;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class VisionRulesTests
{
    [Test]
    public static void ANewLife_TurnsTheVisionOff_ButNotAnotherCrewMemberOrTheVisorPutBack()
    {
        Check.True(VisionRules.NewLife(living: true, sameAsLast: false, lastGone: true), "respawned: the last one is dead");
        Check.True(VisionRules.NewLife(living: true, sameAsLast: false, lastGone: true), "a round's first character: none before");
        Check.False(VisionRules.NewLife(living: true, sameAsLast: false, lastGone: false), "switched to another living crew member");
        Check.False(VisionRules.NewLife(living: true, sameAsLast: true, lastGone: false), "the same life (the visor taken off and put back)");
        Check.False(VisionRules.NewLife(living: false, sameAsLast: false, lastGone: true), "dead or spectating: no life yet");
    }

    [Test]
    public static void ABody_CoolsFastAtFirst_AndIsColdBy90Seconds()
    {
        Check.Equal(0f, VisionRules.Cold(0f));
        Check.True(VisionRules.Cold(45f) > 0.7f, "half the time: three quarters cold");
        Check.Equal(1f, VisionRules.Cold(90f));
        Check.Equal(1f, VisionRules.Cold(500f));
        Check.Equal(0f, VisionRules.Cold(-1f), "never warmer than just dead");
    }

    [Test]
    public static void Exposure_IsShadowHalfLightOrExposed()
    {
        Check.Equal(Exposure.Shadow, VisionRules.Band(0.1f));
        Check.Equal(Exposure.Dim, VisionRules.Band(0.15f));
        Check.Equal(Exposure.Dim, VisionRules.Band(0.44f));
        Check.Equal(Exposure.Lit, VisionRules.Band(0.45f));
    }

    [Test]
    public static void AZonesKind_ComesFromItsObject_ThenWhatItDoes()
    {
        Check.Equal(HazardKind.Web, HazardRules.KindOf("web3", damaging: false, infects: false));
        Check.Equal(HazardKind.Gas, HazardRules.KindOf("rockcavevents", damaging: true, infects: false), "the caves' gas, before vents");
        Check.Equal(HazardKind.Vent, HazardRules.KindOf("blacksmoker", damaging: true, infects: false));
        Check.Equal(HazardKind.Vent, HazardRules.KindOf("lavavent", damaging: true, infects: false));
        Check.Equal(HazardKind.Spores, HazardRules.KindOf("ballastfloraspores", damaging: false, infects: true));
        Check.Equal(HazardKind.Spores, HazardRules.KindOf("modded", damaging: false, infects: true), "a modded object by what it does");
        Check.Equal(HazardKind.Damage, HazardRules.KindOf("modded", damaging: true, infects: false));
        Check.Equal(HazardKind.Current, HazardRules.KindOf("watercurrent1", damaging: false, infects: false));
    }
}

public static class DoorRulesTests
{
    [Test]
    public static void ADoorToAPlayer_IsShownOnTheStatusMonitor_NotHidden_NotSealedForGood()
    {
        Check.True(DoorRules.Passable(showInStatusMonitor: true, hidden: false, nonInteractable: false, stuck: 0f));
        Check.False(DoorRules.Passable(showInStatusMonitor: false, hidden: false, nonInteractable: false, stuck: 0f), "a duct block");
        Check.False(DoorRules.Passable(showInStatusMonitor: true, hidden: true, nonInteractable: false, stuck: 0f), "an outpost junction disabled");
        Check.False(DoorRules.Passable(showInStatusMonitor: true, hidden: false, nonInteractable: true, stuck: 100f), "sealed into the wall");
        Check.True(DoorRules.Passable(showInStatusMonitor: true, hidden: false, nonInteractable: true, stuck: 40f), "locked, not sealed");
        Check.True(DoorRules.Passable(showInStatusMonitor: true, hidden: false, nonInteractable: false, stuck: 100f), "welded shut by a player: still a door");
    }
}
