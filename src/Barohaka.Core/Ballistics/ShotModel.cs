namespace Barohaka.Core.Ballistics;

/// <summary>How a weapon's round flies. Built by the game adapter from the loaded projectile and launcher.</summary>
/// <param name="LaunchSpeed">Projectile plus launcher <c>LaunchImpulse</c>, sim/s, before the <see cref="GamePhysics.MaxLaunchSpeed"/> cap.</param>
/// <param name="Density">Item body density; <see cref="GamePhysics.DefaultDensity"/> makes the round neutrally buoyant.</param>
/// <param name="GravityScale">Farseer <c>GravityScale</c> of the round's body.</param>
/// <param name="InheritsCarrierVelocity">True for turrets: <c>Turret.Launch</c> adds the submarine's velocity.</param>
/// <param name="Hitscan">Instant ray instead of a physical body.</param>
/// <param name="HitscanRange">Ray length for hitscan rounds, sim units.</param>
/// <param name="SpreadRadians">Total random spread (launcher plus round), radians; 0 for a perfect weapon.</param>
/// <param name="RopePull">Harpoons: the rope's <c>ProjectilePullForce</c> over the round's mass, sim/s², pulling it back
/// toward the launcher every tick (<c>Rope.Update</c>); 0 without a rope.</param>
/// <param name="RopeLength">The rope's <c>MaxLength</c>, sim units: past it the rope snaps and the pull ends.</param>
/// <param name="LinearDamping">The round body's Farseer <c>LinearDamping</c>, 1/s (<see cref="GamePhysics.DefaultLinearDamping"/>).</param>
/// <param name="WaterDrag">The body's <c>WaterDragCoefficient</c>: a launched round's, or a thrown item's
/// (<see cref="GamePhysics.ThrownWaterDragCoefficient"/>).</param>
public readonly record struct ShotModel(
    float LaunchSpeed,
    float Density = GamePhysics.DefaultDensity,
    float GravityScale = 1f,
    bool InheritsCarrierVelocity = true,
    bool Hitscan = false,
    float HitscanRange = GamePhysics.MaxHitscanRange,
    float SpreadRadians = 0f,
    float RopePull = 0f,
    float RopeLength = 0f,
    float LinearDamping = GamePhysics.DefaultLinearDamping,
    float WaterDrag = GamePhysics.WaterDragCoefficient)
{
    /// <summary>The per-step velocity factor from <see cref="LinearDamping"/> (<c>Island.Solve</c>).</summary>
    public float DampingFactor => Math.Clamp(1f - GamePhysics.TickSeconds * LinearDamping, 0f, 1f);

    /// <summary>True when a rope pulls the round back while it flies.</summary>
    public bool HasRope => RopePull > 0f && RopeLength > 0f;

    /// <summary>Launch speed after the game's cap.</summary>
    public float EffectiveLaunchSpeed => MathF.Min(LaunchSpeed, GamePhysics.MaxLaunchSpeed);

    /// <summary>Net vertical acceleration underwater (gravity plus buoyancy), sim/s².</summary>
    public float SubmergedNetLift => GamePhysics.Gravity * GravityScale + -GamePhysics.Gravity * GravityScale * GamePhysics.DefaultDensity / Density;

    /// <summary>Quadratic drag coefficient underwater for a bullet: deceleration = <c>k·v²</c>.</summary>
    public float SubmergedDragK => WaterDrag * GamePhysics.BulletDragFactor * GamePhysics.DefaultDensity / Density;

    /// <summary>
    /// True when the round flies in a straight line underwater: buoyancy cancels gravity, so the only forces are drag and
    /// damping along the velocity. The solver then has a one-dimensional speed profile and needs no trajectory search. A
    /// rope pulls toward the turret's pivot, off the path whenever the carrier moves or the muzzle is offset sideways, so
    /// roped rounds always take the integrator (every vanilla one is dense and curves anyway).
    /// </summary>
    public bool IsStraightUnderwater => MathF.Abs(SubmergedNetLift) < 1e-3f && !HasRope;

    /// <summary>False when the numbers cannot describe a flight (zero or invalid speed or density).</summary>
    public bool IsValid => float.IsFinite(LaunchSpeed) && float.IsFinite(Density) && float.IsFinite(GravityScale)
        && Density > 0f && (Hitscan ? HitscanRange > 0f : LaunchSpeed > 0f)
        && float.IsFinite(RopePull) && float.IsFinite(RopeLength) && RopePull >= 0f && RopeLength >= 0f
        && float.IsFinite(LinearDamping) && LinearDamping >= 0f && float.IsFinite(WaterDrag) && WaterDrag >= 0f;
}
