namespace Barohaka.Core.Ballistics;

/// <summary>
/// Constants of Barotrauma 1.15.40.0 that decide where a projectile goes. Each one mirrors a literal in the game
/// (named in the comment); docs/03-aim-model.md derives the flight model from them. Sim units: 1 sim = 100 display px = 1 m.
/// </summary>
public static class GamePhysics
{
    /// <summary>Fixed physics step: <c>GameMain.World.Step(1f / 60f)</c> in <c>GameScreen.Update</c>.</summary>
    public const float TickSeconds = 1f / 60f;

    /// <summary>World gravity, sim/s² (negative is down).</summary>
    public const float Gravity = -9.82f;

    /// <summary>Launch speed cap of <c>PhysicsBody.ApplyLinearImpulse(impulse, 60.8f)</c> in <c>Projectile.DoLaunch</c>.</summary>
    public const float MaxLaunchSpeed = 60.8f;

    /// <summary><c>Turret.Launch</c> adds the submarine's velocity only if the sum is below this squared speed.</summary>
    public const float CarrierInheritSpeedSquared = 3686.4f;

    /// <summary><c>Item.UpdateTransform</c> clamps each velocity axis to ±64.</summary>
    public const float AxisSpeedLimit = 64f;

    /// <summary>Default <c>maxVelocity</c> of <c>PhysicsBody.ApplyForce(force)</c>, used by buoyancy.</summary>
    public const float ForceSpeedLimit = 64f;

    /// <summary><c>Projectile.Update</c> drops <c>IsBullet</c> (and stops dealing damage) below this squared speed.</summary>
    public const float DeactivationSpeedSquared = 25f;

    /// <summary>Farseer <c>Settings.MaxTranslation</c>: the most a body moves in one step, sim units.</summary>
    public const float MaxTranslationPerTick = 2f;

    /// <summary><c>Projectile.WaterDragCoefficient</c>, set on launch.</summary>
    public const float WaterDragCoefficient = 0.1f;

    /// <summary>Drag multiplier while <c>IsBullet</c> is set (<c>Item.ApplyWaterForces</c>).</summary>
    public const float BulletDragFactor = 0.1f;

    /// <summary>Default item body density; with it, buoyancy cancels gravity underwater.</summary>
    public const float DefaultDensity = 10f;

    /// <summary>
    /// Farseer <c>LinearDamping</c> of item bodies unless their XML says otherwise (<c>Item</c> reads "lineardamping",
    /// default 0.1): every step the velocity is scaled by <c>1 − dt·damping</c> after the forces (<c>Island.Solve</c>).
    /// </summary>
    public const float DefaultLinearDamping = 0.1f;

    /// <summary>Hitscan range cap: <c>Math.Min(HitScanMaxRange, 50000f)</c> display px, in sim units.</summary>
    public const float MaxHitscanRange = 500f;

    /// <summary>Display pixels per sim unit (<c>ConvertUnits.SetDisplayUnitToSimUnitRatio(100f)</c>).</summary>
    public const float DisplayPerSim = 100f;

    /// <summary><c>Throwable.WaterDragCoefficient</c>: a thrown item's water drag while it flies.</summary>
    public const float ThrownWaterDragCoefficient = 0.5f;

    /// <summary><c>Throwable.Update</c>: the throw's impulse is the item's mass times this times <c>ThrowForce</c>, along the aim.</summary>
    public const float ThrowImpulseFactor = 3f;

    /// <summary><c>Throwable.Update</c>: a throw aimed down loses up to this share of its force (all of it straight down).</summary>
    public const float ThrowDownwardLoss = 0.7f;

    /// <summary><c>ApplyLinearImpulse(…, 64f)</c> in <c>Throwable.Update</c>: a thrown item's speed cap.</summary>
    public const float MaxThrowSpeed = 64f;

    /// <summary><c>Throwable.Update</c>: a thrown item stops flying below this squared speed (it then lands on platforms too).</summary>
    public const float RestSpeedSquared = 0.01f;

    /// <summary><c>Throwable.Update</c>: a thrown item counts as a bullet (a tenth of the water drag) until slower than this, squared.</summary>
    public const float BulletSpeedSquared = 25f;
}
