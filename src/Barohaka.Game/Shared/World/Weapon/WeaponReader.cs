using Barohaka.Platform.Bindings;
using Barohaka.Core.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.World;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.World.Weapon;

/// <summary>
/// Reads the weapon the player fires into a <see cref="WeaponState"/> once per tick: the turret operated through a
/// periscope, else the ranged weapon held and aimed. It keeps what lasts across ticks: the rounds' definitions and the
/// held weapon's settled hold.
/// </summary>
internal sealed class WeaponReader
{
    /// <summary>Prediction horizon, seconds: rounds still flying after this are treated as out of range.</summary>
    public const float HorizonSeconds = 12f;

    private readonly RoundDefinitions rounds = new();
    private readonly RoundMedium medium = new();
    private readonly HoldOffset hold = new();

    /// <summary>The definitions of rounds, read from the game's content as they are met.</summary>
    public RoundDefinitions Rounds => rounds;

    /// <summary>Water or air where a round flies.</summary>
    public RoundMedium Medium => medium;

    /// <summary>The weapon <paramref name="me"/> fires now, read; false with none.</summary>
    public bool TryRead(Character me, out WeaponState state)
    {
        if (OperatedTurret(me) is { } turret)
        {
            state = ReadTurret(me, turret);
            return true;
        }
        if (AimedHandheld(me) is { } held)
        {
            state = HeldWeaponReading.Read(me, held, rounds, medium, hold);
            return true;
        }
        // The settled hold is kept while no weapon is read (the aim key up, a weapon reading as gone mid-burst): it starts over
        // only for another weapon or side (HoldOffset), else the arm's swing would come back after every re-aim.
        state = default;
        return false;
    }

    /// <summary>A new round: what was read of the last one goes.</summary>
    public void Clear()
    {
        rounds.Clear();
        hold.Reset();
    }

    /// <summary>The turret <paramref name="character"/> is operating through a periscope, or null.</summary>
    public static Turret? OperatedTurret(Character character) =>
        character.ViewTarget is Item item && character.SelectedItem is not null ? item.GetComponent<Turret>() : null;

    /// <summary>The ranged weapon <paramref name="character"/> is holding and aiming with, or null.</summary>
    public static RangedWeapon? AimedHandheld(Character character)
    {
        if (!character.IsKeyDown(InputType.Aim))
        {
            return null;
        }
        foreach (Item held in character.HeldItems)
        {
            if (held.GetComponent<RangedWeapon>() is { } weapon && held.body is not null)
            {
                return weapon;
            }
        }
        return null;
    }

    /// <summary><paramref name="turret"/> as <paramref name="operatorCharacter"/> works it (its spring from the operator's skill).</summary>
    public WeaponState ReadTurret(Character operatorCharacter, Turret turret)
    {
        Item item = turret.Item;
        Vector2 pivot = PivotOf(turret);
        // Turret.Launch toggles the flip before computing the firing position, so the next shot uses the toggled side.
        Vector2 firingOffset = turret.FiringOffset;
        if (turret.AlternatingFiringOffset ? !WeaponBindings.FlipFiringOffset(turret) : WeaponBindings.FlipFiringOffset(turret))
        {
            firingOffset.X = -firingOffset.X;
        }
        Vector2 offset = new Vector2(-firingOffset.Y, -firingOffset.X) * item.Scale;
        Vector2 carrier = item.Submarine?.PhysicsBody?.LinearVelocity ?? Vector2.Zero;
        Vector2 limits = turret.RotationLimits;
        float min = MathHelper.ToRadians(limits.X), max = MathHelper.ToRadians(limits.Y);
        var arc = max - min >= MathHelper.TwoPi - 1e-4f ? AngleArc.Full : new AngleArc(-(min + max) / 2f, (max - min) / 2f);

        float skill = turret.DegreeOfSuccess(operatorCharacter);
        if (skill < 0.5f)
        {
            skill *= skill;
        }
        float maxSpeed = MathHelper.Lerp(turret.RotationSpeedLowSkill, turret.RotationSpeedHighSkill, skill);
        // Charged weapons turn slower as the charge builds (chaingun: 60 % at full charge), as Turret.UpdateTurretRotation
        // does with MathUtils.EaseIn (1 − cos(t·π/2)).
        float maxCharge = turret.CurrentMaxChargeTime;
        if (maxCharge > 0f)
        {
            float charge = Math.Clamp(WeaponBindings.ChargeTime(turret) / maxCharge, 0f, 1f);
            maxSpeed *= MathHelper.Lerp(1f, turret.FiringRotationSpeedModifier, 1f - MathF.Cos(charge * MathF.PI / 2f));
        }
        float reload = WeaponBindings.ReloadLeft(turret);
        var state = new WeaponState
        {
            Kind = WeaponKind.Turret,
            Item = item,
            Turret = turret,
            Structure = item.Submarine is { } sub ? WorldFrame.KindOf(sub, operatorCharacter) : null,
            SubmergedFraction = 1f,
            Launcher = new Launcher(Sim(pivot), Sim(offset), new NumVector2(carrier.X, carrier.Y), arc),
            LauncherSpread = MathHelper.ToRadians(turret.Spread),
            Dynamics = new TurretDynamics(
                MathHelper.Lerp(turret.SpringStiffnessLowSkill, turret.SpringStiffnessHighSkill, skill),
                MathHelper.Lerp(turret.SpringDampingLowSkill, turret.SpringDampingHighSkill, skill),
                maxSpeed, min, max),
            Barrel = new BarrelState(turret.BarrelRotation, WeaponBindings.AngularVelocity(turret)),
            PivotDisplay = pivot,
            ReloadSeconds = MathF.Max(reload, 0f),
        };

        // The game's own scratch list, rebuilt on each call (the game calls it every frame too); read as a list, unboxed.
        Projectile? round = turret.GetLoadedProjectiles() is List<Projectile> { Count: > 0 } loaded ? loaded[0] : null;
        // No round yet: an ammunition box makes it when the trigger is pulled; read it from its definition.
        RoundTemplate? template = round is not null ? RoundTemplate.Of(round, rounds.Fuse(round.Item.Prefab)) : rounds.Pending(turret, Timing.TotalTime);
        if (template is null && item.GetComponent<RepairTool>() is { } beam)
        {
            // A beam turret (Home & Harbor's cutting laser): no round, an instant ray as long as the tool reaches.
            var ray = new ShotModel(0f, Hitscan: true, HitscanRange: beam.Range / GamePhysics.DisplayPerSim);
            return state with
            {
                Readiness = !turret.HasPowerToShoot() ? WeaponReadiness.NoPower : reload > 0f ? WeaponReadiness.Reloading : WeaponReadiness.Ready,
                Shot = ray,
                ShotKnown = ray.IsValid,
                ReachSeconds = HorizonSeconds,
                Round = item.Prefab.Identifier,
            };
        }
        // A projectile subclass (Home & Harbor's propelled, guided torpedoes; modded rounds) flies by its own rules: no
        // prediction, and so no lock.
        bool unmodelled = round is not null && round.GetType() != typeof(Projectile);
        ShotModel shot = default;
        bool known = !unmodelled && template is { } t && TryModel(t, turret.LaunchImpulse, inheritsCarrier: true, out shot);
        return state with
        {
            Readiness = template is null ? WeaponReadiness.NoAmmo
                : !turret.HasPowerToShoot() ? WeaponReadiness.NoPower
                : reload > 0f ? WeaponReadiness.Reloading
                : WeaponReadiness.Ready,
            RoundSpread = MathHelper.ToRadians(template?.SpreadDegrees ?? 0f),
            Shot = shot,
            ShotKnown = known,
            ReachSeconds = Lifetime(template),
            Attack = template?.Attack,
            Round = template?.Prefab ?? Identifier.Empty,
            BurstReach = template is { DeactivationTime: > 0f } fused ? rounds.BurstReach(fused.Prefab) : 0f,
        };
    }

    /// <summary>The barrel's pivot, world display units: where the periscope measures the cursor's direction from (Controller.SecondaryUse).</summary>
    public static Vector2 PivotOf(Turret turret) =>
        new(turret.Item.WorldRect.X + turret.TransformedBarrelPos.X, turret.Item.WorldRect.Y - turret.TransformedBarrelPos.Y);

    /// <summary>The longest flight worth solving: a round with a deactivation timer stops colliding when it runs out.</summary>
    internal static float Lifetime(RoundTemplate? round) =>
        round is { DeactivationTime: > 0f } known ? MathF.Min(known.DeactivationTime, HorizonSeconds) : HorizonSeconds;

    /// <summary>The flight model of <paramref name="round"/> fired from a launcher adding its own impulse.</summary>
    internal static bool TryModel(in RoundTemplate round, float launcherImpulse, bool inheritsCarrier, out ShotModel model)
    {
        if (round.Hitscan)
        {
            model = new ShotModel(0f, Hitscan: true, HitscanRange: round.HitscanRangeDisplay / GamePhysics.DisplayPerSim);
            return model.IsValid;
        }
        // Harpoons: the rope pulls the round back with a constant force until it runs out (docs/03-aim-model.md §3).
        bool roped = round.RopePullForce > 0.001f && round.Mass > 0f;
        model = new ShotModel(
            round.LaunchImpulse + launcherImpulse,
            Density: round.Density,
            GravityScale: round.GravityScale,
            InheritsCarrierVelocity: inheritsCarrier,
            RopePull: roped ? round.RopePullForce / round.Mass : 0f,
            RopeLength: roped ? round.RopeLengthDisplay / GamePhysics.DisplayPerSim : 0f,
            LinearDamping: round.LinearDamping);
        return model.IsValid && round.Dynamic;
    }

    internal static NumVector2 Sim(Vector2 display) => new(display.X / GamePhysics.DisplayPerSim, display.Y / GamePhysics.DisplayPerSim);
}
