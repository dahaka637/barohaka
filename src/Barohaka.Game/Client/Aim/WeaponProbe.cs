using Barohaka.Core.Aim;
using Barohaka.Core.Ballistics;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Aim;

/// <summary>Why a weapon cannot fire right now (shown next to the lead mark).</summary>
internal enum WeaponReadiness : byte { Ready, Reloading, NoAmmo, NoPower }

/// <summary>What fires: a submarine turret or a weapon held by the character; both are predicted and lockable.</summary>
internal enum WeaponKind : byte { Turret, Handheld }

/// <summary>
/// The operated turret or the aimed hand weapon, read once per tick: geometry in world sim units (Y up), the round it will fire, its spring and its
/// readiness. Angles exist in two conventions: world φ (Y up, counter-clockwise) for ballistics and the turret's native
/// <c>BarrelRotation</c> (= −φ) for the spring (docs/03-aim-model.md §2).
/// </summary>
internal sealed class WeaponSnapshot
{
    public WeaponKind Kind;
    public Turret Turret = null!;
    public Item Item = null!;

    /// <summary>1 underwater, 0 in a dry room: decides whether rounds fly straight or fall.</summary>
    public float SubmergedFraction = 1f;

    /// <summary>
    /// Velocity of the frame the round flies in, sim/s: a handheld weapon inside a submarine fires in the submarine's
    /// physics space, so targets are solved with velocities relative to it. Zero for turrets and open water.
    /// </summary>
    public NumVector2 FrameVelocity;

    /// <summary>The submarine whose physics space the round flies in, or null (world space).</summary>
    public Submarine? Frame;
    public Launcher Launcher;
    public ShotModel Shot;
    public bool ShotKnown;

    /// <summary>What the loaded round does on impact, or null without a round.</summary>
    public Attack? Attack;

    /// <summary>The loaded (or next) round's item, for the aim log; empty without one.</summary>
    public Identifier Round;

    /// <summary>A fused round's fragment reach past its burst point, sim units (<see cref="RoundDefinitions.BurstReach"/>).</summary>
    public float BurstReach;

    /// <summary>The round's explosion where it strikes: its harmful reach and its whole reach (EMP too), sim units; 0 without one.</summary>
    public float BlastRadius, DangerRadius;

    /// <summary>
    /// The weapon's spread for its user and the round's own, full angles, radians: two independent uniform draws per round
    /// (<c>RangedWeapon.GetSpread</c> times the spread pool, then <c>Projectile.Spread</c> times it again).
    /// </summary>
    public float LauncherSpread, RoundSpread;
    public TurretDynamics Dynamics;
    public BarrelState Barrel;
    public WeaponReadiness Readiness;
    public float ReachSeconds;

    /// <summary>Barrel pivot in world display units (where the game measures the cursor angle from).</summary>
    public Vector2 PivotDisplay;

    /// <summary>
    /// A held weapon: where the game measures the aim's direction from (the character's aim source, not the muzzle),
    /// world display units, and how far the weapon turns past that direction (<see cref="WeaponProbe.AimTurnOf"/>), radians.
    /// </summary>
    public Vector2 AimSourceDisplay;
    public float AimTurn;

    /// <summary>Current world launch angle φ of the barrel.</summary>
    public float BarrelAngle => -Barrel.Rotation;
}

/// <summary>Reads the turret the local character operates into a <see cref="WeaponSnapshot"/>.</summary>
internal static class WeaponProbe
{
    /// <summary>Prediction horizon, seconds: rounds still flying after this are treated as out of range.</summary>
    public const float HorizonSeconds = 12f;

    private static readonly AccessTools.FieldRef<Turret, float> AngularVelocity = AccessTools.FieldRefAccess<Turret, float>("angularVelocity");
    private static readonly AccessTools.FieldRef<Turret, float> ChargeTime = AccessTools.FieldRefAccess<Turret, float>("currentChargeTime");
    private static readonly AccessTools.FieldRef<Turret, bool> FlipFiringOffset = AccessTools.FieldRefAccess<Turret, bool>("flipFiringOffset");

    // Optional: without them a held weapon's own turn counts as its aim angle alone (a renamed member must not stop the aim).
    private static readonly Func<AnimController, Limb, Limb, Item, float>? AimWobble =
        Bind<Func<AnimController, Limb, Limb, Item, float>>(typeof(AnimController), "GetAimWobble");
    private static readonly Func<object, float>? EquipTimer = BindEquipTimer();

    /// <summary>Verifies the private members this probe binds; called at load so a game change disables the module cleanly.</summary>
    public static void Verify()
    {
        _ = AngularVelocity;
        _ = FlipFiringOffset;
        _ = ChargeTime;
    }

    /// <summary>Whether the held weapon's turn bound (the game tests require it).</summary>
    public static bool VerifyHeldTurn() => AimWobble is not null && EquipTimer is not null;

    /// <summary>
    /// How far a held weapon turns past the direction from its user's aim source to the cursor, radians, as
    /// <c>AnimController.DoHoldItem</c> sets it: the weapon's aim angle and the turn it eases out of when equipped
    /// (<see cref="EquipTurnOf"/>), and the wobble of injured or encumbered hands (<c>GetAimWobble</c>, a
    /// Perlin noise of the time the server shares); times the facing.
    /// </summary>
    public static float AimTurnOf(Character holder, Item item)
    {
        float turn = 0f;
        if (item.GetComponent<Holdable>() is { } holdable)
        {
            turn += MathHelper.ToRadians(holdable.AimAngle) + EquipTurnOf(holdable);
        }
        AnimController anim = holder.AnimController;
        if (AimWobble is not null)
        {
            turn += AimWobble(anim, anim.GetLimb(LimbType.RightHand), anim.GetLimb(LimbType.LeftHand), item);
        }
        return float.IsFinite(turn) ? anim.Dir * turn : 0f;
    }

    /// <summary>
    /// The turn a held item eases out of after being equipped, radians, as <c>Holdable.GetEquipRotationOffset</c> will
    /// work it out when the game next turns it: <c>Holdable.Update</c> adds the tick to the timer first, and runs after
    /// the cursor hook and before the next one alike.
    /// </summary>
    private static float EquipTurnOf(Holdable holdable)
    {
        float full = MathHelper.ToRadians(holdable.EquipRotationDegrees);
        if (EquipTimer is null || MathF.Abs(full) < 1e-4f)
        {
            return 0f;
        }
        float turn = MathHelper.Lerp(full, 0f, Math.Clamp((EquipTimer(holdable) + (float)Timing.Step) / holdable.EquipRotationDuration, 0f, 1f));
        return float.IsFinite(turn) ? turn : 0f;
    }

    private static Func<object, float>? BindEquipTimer()
    {
        try
        {
            return AccessTools.Field(typeof(Holdable), "equipRotationTimer") is { } field ? Compatibility.Accessors.Field<float>(field) : null;
        }
        catch (MissingFieldException)
        {
            return null;
        }
    }

    private static T? Bind<T>(Type type, string name) where T : Delegate
    {
        try
        {
            return AccessTools.Method(type, name) is { } method ? method.CreateDelegate<T>() : null;
        }
        catch (ArgumentException)
        {
            return null; // the signature changed
        }
    }

    /// <summary>The barrel's current angular velocity, rad/s (a private field of the turret).</summary>
    public static float AngularVelocityOf(Turret turret) => AngularVelocity(turret);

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

    /// <summary>
    /// Reads a handheld weapon. The round leaves from the barrel along the item's body, as RangedWeapon.Use fires; the
    /// medium at the muzzle is where it starts its flight (<paramref name="medium"/>).
    /// </summary>
    public static bool TryReadHandheld(Character holder, RangedWeapon weapon, WeaponSnapshot snapshot, RoundMedium medium)
    {
        Item item = weapon.Item;
        PhysicsBody body = item.body;
        snapshot.Kind = WeaponKind.Handheld;
        snapshot.Item = item;
        snapshot.Frame = holder.Submarine;
        Vector2 frameVelocity = holder.Submarine?.PhysicsBody?.LinearVelocity ?? Vector2.Zero;
        snapshot.FrameVelocity = new NumVector2(frameVelocity.X, frameVelocity.Y);

        // Sim position of the barrel in world space: body (frame-local inside a submarine) + transformed barrel + frame origin.
        Vector2 muzzleSim = body.SimPosition + weapon.TransformedBarrelPos + (holder.Submarine?.SimPosition ?? Vector2.Zero);
        snapshot.SubmergedFraction = medium.At(new NumVector2(muzzleSim.X, muzzleSim.Y));
        snapshot.AimSourceDisplay = holder.AnimController.AimSourceWorldPos;
        snapshot.AimTurn = AimTurnOf(holder, item);
        float angle = body.Dir == 1f ? body.Rotation : body.Rotation - MathF.PI;
        snapshot.PivotDisplay = muzzleSim * GamePhysics.DisplayPerSim;
        // The weapon turns with the arm, about the shoulder, its muzzle with it: the solution turns the muzzle about the
        // aim source (where the game measures the aim from, beside the shoulder), from where it is now. Solved from the
        // muzzle as a fixed point, every new angle would move it and so the next solution, and close up the corrections
        // overshoot (docs/03-aim-model.md §8). Its round meets whatever lies between the aim source and the muzzle.
        Vector2 sourceSim = snapshot.AimSourceDisplay / GamePhysics.DisplayPerSim;
        var source = new NumVector2(sourceSim.X, sourceSim.Y);
        NumVector2 offset = Barohaka.Core.Mathematics.Angle.Rotate(new NumVector2(muzzleSim.X, muzzleSim.Y) - source, -angle);
        snapshot.Launcher = new Launcher(source, offset, NumVector2.Zero, AngleArc.Full, StrikesWithinReach: true);
        snapshot.Barrel = new BarrelState(-angle, 0f);
        snapshot.Dynamics = default;

        Projectile? round = weapon.FindProjectile();
        RoundTemplate? template = round is null ? null : RoundTemplate.Of(round);
        snapshot.Readiness = round is null ? WeaponReadiness.NoAmmo : weapon.ReloadTimer > 0f ? WeaponReadiness.Reloading : WeaponReadiness.Ready;
        float spread = SpreadFor(weapon, holder);
        snapshot.LauncherSpread = MathHelper.ToRadians(spread);
        snapshot.RoundSpread = MathHelper.ToRadians(template?.SpreadDegrees ?? 0f);
        snapshot.ShotKnown = template is { } known && TryModel(known, weapon.LaunchImpulse, spread, inheritsCarrier: false, out snapshot.Shot);
        snapshot.ReachSeconds = Lifetime(template);
        snapshot.Attack = template?.Attack;
        snapshot.Round = template?.Prefab ?? Identifier.Empty;
        snapshot.BurstReach = 0f;
        return true;
    }

    /// <summary>
    /// The weapon's spread for <paramref name="user"/>, degrees, as <c>RangedWeapon.GetSpread</c> works it out: from
    /// <c>Spread</c> toward <c>UnskilledSpread</c> by the square of the user's skill shortfall, less the user's spread
    /// reduction, plus the dual-wielding penalty (less its reduction).
    /// </summary>
    private static float SpreadFor(RangedWeapon weapon, Character user)
    {
        float shortfall = Math.Clamp(1f - weapon.DegreeOfSuccess(user), 0f, 1f);
        float spread = MathHelper.Lerp(weapon.Spread, weapon.UnskilledSpread, shortfall * shortfall) / (1f + user.GetStatValue(StatTypes.RangedSpreadReduction));
        if (user.IsDualWieldingRangedWeapons())
        {
            float reduction = Math.Clamp(user.GetStatValue(StatTypes.DualWieldingPenaltyReduction), 0f, 1f);
            spread += MathF.Max(0f, MathHelper.Lerp(weapon.DualWieldAccuracyPenalty, 0f, reduction));
        }
        return float.IsFinite(spread) ? MathF.Max(spread, 0f) : weapon.Spread;
    }

    /// <summary>The longest flight worth solving: a round with a deactivation timer stops colliding when it runs out.</summary>
    private static float Lifetime(RoundTemplate? round) =>
        round is { DeactivationTime: > 0f } known ? MathF.Min(known.DeactivationTime, HorizonSeconds) : HorizonSeconds;

    public static bool TryRead(Character operatorCharacter, Turret turret, WeaponSnapshot snapshot, RoundDefinitions rounds)
    {
        Item item = turret.Item;
        snapshot.Kind = WeaponKind.Turret;
        snapshot.Turret = turret;
        snapshot.Item = item;
        snapshot.Frame = null;
        snapshot.FrameVelocity = NumVector2.Zero;
        snapshot.SubmergedFraction = 1f;
        snapshot.LauncherSpread = MathHelper.ToRadians(turret.Spread);
        snapshot.RoundSpread = 0f;

        Vector2 pivot = new(item.WorldRect.X + turret.TransformedBarrelPos.X, item.WorldRect.Y - turret.TransformedBarrelPos.Y);
        snapshot.PivotDisplay = pivot;
        // Turret.Launch toggles the flip before computing the firing position, so the next shot uses the toggled side.
        Vector2 firingOffset = turret.FiringOffset;
        if (turret.AlternatingFiringOffset ? !FlipFiringOffset(turret) : FlipFiringOffset(turret))
        {
            firingOffset.X = -firingOffset.X;
        }
        Vector2 offset = new Vector2(-firingOffset.Y, -firingOffset.X) * item.Scale;
        Vector2 carrier = item.Submarine?.PhysicsBody?.LinearVelocity ?? Vector2.Zero;

        Vector2 limits = turret.RotationLimits;
        float min = MathHelper.ToRadians(limits.X), max = MathHelper.ToRadians(limits.Y);
        var arc = max - min >= MathHelper.TwoPi - 1e-4f ? AngleArc.Full : new AngleArc(-(min + max) / 2f, (max - min) / 2f);
        snapshot.Launcher = new Launcher(Sim(pivot), Sim(offset), new NumVector2(carrier.X, carrier.Y), arc);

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
            float charge = Math.Clamp(ChargeTime(turret) / maxCharge, 0f, 1f);
            maxSpeed *= MathHelper.Lerp(1f, turret.FiringRotationSpeedModifier, 1f - MathF.Cos(charge * MathF.PI / 2f));
        }
        snapshot.Dynamics = new TurretDynamics(
            MathHelper.Lerp(turret.SpringStiffnessLowSkill, turret.SpringStiffnessHighSkill, skill),
            MathHelper.Lerp(turret.SpringDampingLowSkill, turret.SpringDampingHighSkill, skill),
            maxSpeed,
            min, max);
        snapshot.Barrel = new BarrelState(turret.BarrelRotation, AngularVelocity(turret));

        Projectile? round = null;
        foreach (Projectile loaded in turret.GetLoadedProjectiles())
        {
            round = loaded;
            break;
        }
        // No round yet: an ammunition box makes it when the trigger is pulled; read it from its definition.
        RoundTemplate? template = round is not null ? RoundTemplate.Of(round, rounds.Fuse(round.Item.Prefab)) : rounds.Pending(turret, Timing.TotalTime);
        if (template is null && item.GetComponent<RepairTool>() is { } beam)
        {
            // A beam turret (Home & Harbor's cutting laser): no round, an instant ray as long as the tool reaches.
            snapshot.Readiness = !turret.HasPowerToShoot() ? WeaponReadiness.NoPower : turret.IsReloading ? WeaponReadiness.Reloading : WeaponReadiness.Ready;
            snapshot.Shot = new ShotModel(0f, Hitscan: true, HitscanRange: beam.Range / GamePhysics.DisplayPerSim);
            snapshot.ShotKnown = snapshot.Shot.IsValid;
            snapshot.ReachSeconds = HorizonSeconds;
            snapshot.Attack = null;
            snapshot.Round = item.Prefab.Identifier;
            snapshot.BurstReach = 0f;
            return true;
        }
        snapshot.Readiness = template is null ? WeaponReadiness.NoAmmo
            : !turret.HasPowerToShoot() ? WeaponReadiness.NoPower
            : turret.IsReloading ? WeaponReadiness.Reloading
            : WeaponReadiness.Ready;
        // A projectile subclass (Home & Harbor's propelled, guided torpedoes; modded rounds) flies by its own rules, not
        // ballistics: no prediction, and so no lock (SolveTargets leaves every target without a solution).
        bool unmodelled = round is not null && round.GetType() != typeof(Projectile);
        snapshot.RoundSpread = MathHelper.ToRadians(template?.SpreadDegrees ?? 0f);
        snapshot.ShotKnown = !unmodelled && template is { } known && TryModel(known, turret.LaunchImpulse, turret.Spread, inheritsCarrier: true, out snapshot.Shot);
        snapshot.ReachSeconds = Lifetime(template);
        snapshot.Attack = template?.Attack;
        snapshot.Round = template?.Prefab ?? Identifier.Empty;
        snapshot.BurstReach = template is { DeactivationTime: > 0f } fused ? rounds.BurstReach(fused.Prefab) : 0f;
        return true;
    }

    /// <summary>The flight model of <paramref name="round"/> fired from a launcher adding its own impulse and spread.</summary>
    private static bool TryModel(in RoundTemplate round, float launcherImpulse, float launcherSpread, bool inheritsCarrier, out ShotModel model)
    {
        float spread = MathHelper.ToRadians(launcherSpread + round.SpreadDegrees);
        if (round.Hitscan)
        {
            model = new ShotModel(0f, Hitscan: true, HitscanRange: round.HitscanRangeDisplay / GamePhysics.DisplayPerSim, SpreadRadians: spread);
            return model.IsValid;
        }
        // Harpoons: the rope pulls the round back with a constant force until it runs out (docs/03-aim-model.md §3).
        bool roped = round.RopePullForce > 0.001f && round.Mass > 0f;
        model = new ShotModel(
            round.LaunchImpulse + launcherImpulse,
            Density: round.Density,
            GravityScale: round.GravityScale,
            InheritsCarrierVelocity: inheritsCarrier,
            SpreadRadians: spread,
            RopePull: roped ? round.RopePullForce / round.Mass : 0f,
            RopeLength: roped ? round.RopeLengthDisplay / GamePhysics.DisplayPerSim : 0f,
            LinearDamping: round.LinearDamping);
        return model.IsValid && round.Dynamic;
    }

    private static NumVector2 Sim(Vector2 display) => new(display.X / GamePhysics.DisplayPerSim, display.Y / GamePhysics.DisplayPerSim);
}
