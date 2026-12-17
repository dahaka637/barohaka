using Barohaka.Core.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.Core.World;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.World.Weapon;

/// <summary>
/// The operated turret or the aimed hand weapon, read once per tick: geometry in world sim units (Y up), the round it will
/// fire, its spring and its readiness. Angles exist in two conventions: world φ (Y up, counter-clockwise) for ballistics
/// and the turret's native BarrelRotation (= −φ) for the spring (docs/03-aim-model.md §2). A struct: a tick allocates
/// nothing to read it.
/// </summary>
internal readonly record struct WeaponState
{
    public WeaponKind Kind { get; init; }
    public Item Item { get; init; }
    public Turret? Turret { get; init; }

    /// <summary>What the weapon stands in (the own submarine, an outpost, a wreck…), by the one definition (StructureRules); null in open water.</summary>
    public StructureKind? Structure { get; init; }

    /// <summary>1 underwater, 0 in a dry room: decides whether rounds fly straight or fall.</summary>
    public float SubmergedFraction { get; init; }

    /// <summary>The submarine whose physics space the round flies in (a held weapon inside one), or null (world space).</summary>
    public Submarine? Frame { get; init; }

    /// <summary>Velocity of that frame, sim/s: targets are solved relative to it.</summary>
    public NumVector2 FrameVelocity { get; init; }

    public Launcher Launcher { get; init; }
    public ShotModel Shot { get; init; }

    /// <summary>The round flies by the modelled physics (a known, ballistic round).</summary>
    public bool ShotKnown { get; init; }

    /// <summary>What the loaded round does on impact, or null without a round.</summary>
    public Attack? Attack { get; init; }

    /// <summary>The loaded (or next) round's item, for the journal; empty without one.</summary>
    public Identifier Round { get; init; }

    /// <summary>A fused round's fragment reach past its burst point, sim units.</summary>
    public float BurstReach { get; init; }

    /// <summary>The round's explosion where it strikes: its harmful reach and its whole reach (EMP too), sim units; 0 without one.</summary>
    public float BlastRadius { get; init; }
    public float DangerRadius { get; init; }

    /// <summary>The weapon's spread for its user and the round's own, full angles, radians.</summary>
    public float LauncherSpread { get; init; }
    public float RoundSpread { get; init; }

    public TurretDynamics Dynamics { get; init; }
    public BarrelState Barrel { get; init; }
    public WeaponReadiness Readiness { get; init; }

    /// <summary>Seconds until it may fire again while <see cref="WeaponReadiness.Reloading"/>; 0 otherwise.</summary>
    public float ReloadSeconds { get; init; }

    /// <summary>The longest flight worth solving, seconds.</summary>
    public float ReachSeconds { get; init; }

    /// <summary>Barrel pivot (a held weapon: its muzzle), world display units (where the game measures the cursor angle from).</summary>
    public Vector2 PivotDisplay { get; init; }

    /// <summary>A held weapon: where the game measures its aim from (the character's aim source), world display units.</summary>
    public Vector2 AimSourceDisplay { get; init; }

    /// <summary>A held weapon: how far it turns past the direction to the cursor (aim angle, equip ease, wobble), radians.</summary>
    public float AimTurn { get; init; }

    /// <summary>Current world launch angle φ of the barrel.</summary>
    public float BarrelAngle => -Barrel.Rotation;
}
