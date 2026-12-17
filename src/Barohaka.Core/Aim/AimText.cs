using Barohaka.Core.Ballistics;
using Barohaka.Core.World;

namespace Barohaka.Core.Aim;

/// <summary>Which words the aim's HUD shows (text keys, barohaka.*): a weapon's readiness, and what blocks a shot.</summary>
public static class AimText
{
    /// <summary>
    /// The readiness's key, and the tenths of a second left to show with it (-1 for none): between two shots a state with
    /// the time left (RELOADING 0.8 s), never an order; empty and unpowered as words; ready says nothing (null).
    /// </summary>
    public static (string? Key, int Tenths) Readiness(WeaponReadiness readiness, float secondsLeft) => readiness switch
    {
        WeaponReadiness.Reloading when secondsLeft >= 0.05f => ("aim.reloading.seconds", (int)MathF.Round(secondsLeft * 10f)),
        WeaponReadiness.Reloading => ("aim.reloading", -1),
        WeaponReadiness.NoAmmo => ("aim.noammo", -1),
        WeaponReadiness.NoPower => ("aim.nopower", -1),
        _ => (null, -1),
    };

    /// <summary>
    /// What blocks a shot, as a key and the structure's own word to put in it (or null): a turret's own hull is the own
    /// hull; a wall inside the own submarine, for a held weapon, is a wall; any other structure is named (an outpost, a
    /// wreck…), never the own hull; terrain or a body is just blocked.
    /// </summary>
    public static (string Key, string? Structure) Blocked(StructureKind? by, bool heldWeapon) => by switch
    {
        StructureKind.Own when !heldWeapon => ("aim.status.ownHull", null),
        StructureKind.Own or null => ("aim.status.blocked", null),
        { } kind => ("aim.status.blockedby", StructureRules.TextKey(kind)),
    };

    /// <summary>Why no shot reaches a target, as a key; null for a hit (or nothing solved yet).</summary>
    public static string? Status(AimStatus status) => status switch
    {
        AimStatus.OutOfRange => "aim.status.outofrange",
        AimStatus.OutsideArc => "aim.status.outsidearc",
        AimStatus.TooClose => "aim.status.tooclose",
        AimStatus.Outrun => "aim.status.outrun",
        AimStatus.NoConvergence => "aim.status.unsupported",
        _ => null,
    };
}
