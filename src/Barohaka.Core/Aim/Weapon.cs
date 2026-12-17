namespace Barohaka.Core.Aim;

/// <summary>What fires: a submarine turret or a weapon held by the character; both are predicted and lockable.</summary>
public enum WeaponKind : byte
{
    /// <summary>A turret operated through a periscope.</summary>
    Turret,

    /// <summary>A ranged weapon held and aimed.</summary>
    Handheld,
}

/// <summary>Why a weapon cannot fire right now (shown next to the lead mark).</summary>
public enum WeaponReadiness : byte
{
    /// <summary>It can fire.</summary>
    Ready,

    /// <summary>Between two shots (a state, not an order to reload).</summary>
    Reloading,

    /// <summary>Nothing to fire.</summary>
    NoAmmo,

    /// <summary>A turret without the power to fire.</summary>
    NoPower,
}
