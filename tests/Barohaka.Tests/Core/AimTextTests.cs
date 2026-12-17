using Barohaka.Core.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.Core.World;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class AimTextTests
{
    [Test]
    public static void Readiness_IsAStateWithTheTimeLeft()
    {
        Check.Equal(("aim.reloading.seconds", 8), AimText.Readiness(WeaponReadiness.Reloading, 0.84f), "tenths of a second left");
        Check.Equal(("aim.reloading", -1), AimText.Readiness(WeaponReadiness.Reloading, 0f), "no time known: the word alone");
        Check.Equal(("aim.noammo", -1), AimText.Readiness(WeaponReadiness.NoAmmo, 3f));
        Check.Equal(("aim.nopower", -1), AimText.Readiness(WeaponReadiness.NoPower, 0f));
        Check.Equal(((string?)null, -1), AimText.Readiness(WeaponReadiness.Ready, 0f), "ready: nothing to say");
    }

    [Test]
    public static void Blocked_NamesTheStructure_NeverTheOwnHullForAnotherOne()
    {
        Check.Equal(("aim.status.ownHull", (string?)null), AimText.Blocked(StructureKind.Own, heldWeapon: false), "a turret's own hull");
        Check.Equal(("aim.status.blocked", (string?)null), AimText.Blocked(StructureKind.Own, heldWeapon: true), "a wall inside the own submarine is a wall");
        Check.Equal(("aim.status.blockedby", (string?)"structure.outpost"), AimText.Blocked(StructureKind.Outpost, heldWeapon: false), "an outpost is an outpost");
        Check.Equal(("aim.status.blockedby", (string?)"structure.wreck"), AimText.Blocked(StructureKind.Wreck, heldWeapon: true));
        Check.Equal(("aim.status.blocked", (string?)null), AimText.Blocked(null, heldWeapon: false), "terrain, a body");
    }

    [Test]
    public static void Status_SaysWhyNoShotReaches_AndNothingForAHit()
    {
        Check.Equal("aim.status.outofrange", AimText.Status(AimStatus.OutOfRange));
        Check.Equal("aim.status.outsidearc", AimText.Status(AimStatus.OutsideArc));
        Check.Equal("aim.status.tooclose", AimText.Status(AimStatus.TooClose));
        Check.Equal("aim.status.outrun", AimText.Status(AimStatus.Outrun));
        Check.Equal("aim.status.unsupported", AimText.Status(AimStatus.NoConvergence));
        Check.Equal((string?)null, AimText.Status(AimStatus.Hit), "a hit needs no reason");
        Check.Equal((string?)null, AimText.Status(AimStatus.None));
    }
}
