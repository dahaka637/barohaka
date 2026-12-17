using Barohaka.Platform.Bindings;
using Barohaka.Core.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.World;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.World.Weapon;

/// <summary>Reads a held, aimed ranged weapon (docs/03-aim-model.md §8).</summary>
internal static class HeldWeaponReading
{
    /// <summary>
    /// The round leaves from the barrel along the item's body, as RangedWeapon.Use fires; the medium at the muzzle is where
    /// it starts its flight; the round is the loaded one, or the one its magazine makes.
    /// </summary>
    public static WeaponState Read(Character holder, RangedWeapon weapon, RoundDefinitions rounds, RoundMedium medium, HoldOffset hold)
    {
        Item item = weapon.Item;
        PhysicsBody body = item.body;
        Vector2 frameVelocity = holder.Submarine?.PhysicsBody?.LinearVelocity ?? Vector2.Zero;
        // Sim position of the barrel in world space: body (frame-local inside a submarine) + transformed barrel + frame origin.
        Vector2 muzzleSim = body.SimPosition + weapon.TransformedBarrelPos + (holder.Submarine?.SimPosition ?? Vector2.Zero);
        Vector2 aimSource = holder.AnimController.AimSourceWorldPos;
        float angle = body.Dir == 1f ? body.Rotation : body.Rotation - MathF.PI;
        // The solution turns the muzzle about the aim source (where the game measures the aim from) along the barrel, at
        // the length the settled arm holds it (HoldOffset), and not across it: the game places a held weapon at the hand, a
        // physics body that trails and swings while the weapon turns, and solved from the muzzle as it was each tick the
        // aim chased that swing up close; the few centimetres the barrel sits off the line (3 to 6 measured in play) are
        // within the hand's tremor, and compensating them gave two solutions either side of point blank, between which
        // the aim jumped. So the line of fire runs from the aim source through the point, as a player's own aim does.
        NumVector2 source = WeaponReader.Sim(aimSource);
        NumVector2 measured = Core.Mathematics.Angle.Rotate(new NumVector2(muzzleSim.X, muzzleSim.Y) - source, -angle);
        hold.Update(item, body.Dir < 0f ? -1 : 1, angle, measured);

        Projectile? round = weapon.FindProjectile();
        // A magazine that makes its round as the weapon fires (an assault rifle's, an SMG's) holds none between the shots
        // of a burst in a multiplayer client: only the server makes the next round, which arrives ticks later. The
        // magazine's round is read from its definition meanwhile, so the weapon never reads as empty there.
        RoundTemplate? template = round is not null ? RoundTemplate.Of(round, rounds.Fuse(round.Item.Prefab)) : rounds.FromMagazine(item);
        ShotModel shot = default;
        bool known = template is { } t && WeaponReader.TryModel(t, weapon.LaunchImpulse, inheritsCarrier: false, out shot);
        return new WeaponState
        {
            Kind = WeaponKind.Handheld,
            Item = item,
            Structure = holder.Submarine is { } sub ? WorldFrame.KindOf(sub, holder) : null,
            Frame = holder.Submarine,
            FrameVelocity = new NumVector2(frameVelocity.X, frameVelocity.Y),
            SubmergedFraction = medium.At(new NumVector2(muzzleSim.X, muzzleSim.Y)),
            AimSourceDisplay = aimSource,
            AimTurn = AimTurnOf(holder, item),
            PivotDisplay = muzzleSim * GamePhysics.DisplayPerSim,
            Launcher = new Launcher(source, new NumVector2(hold.Length, 0f), NumVector2.Zero, AngleArc.Full, StrikesWithinReach: true),
            Barrel = new BarrelState(-angle, 0f),
            Readiness = template is null ? WeaponReadiness.NoAmmo : weapon.ReloadTimer > 0f ? WeaponReadiness.Reloading : WeaponReadiness.Ready,
            ReloadSeconds = template is null ? 0f : MathF.Max(weapon.ReloadTimer, 0f),
            LauncherSpread = MathHelper.ToRadians(SpreadFor(weapon, holder)),
            RoundSpread = MathHelper.ToRadians(template?.SpreadDegrees ?? 0f),
            Shot = shot,
            ShotKnown = known,
            ReachSeconds = WeaponReader.Lifetime(template),
            Attack = template?.Attack,
            Round = template?.Prefab ?? Identifier.Empty,
        };
    }

    /// <summary>
    /// How far a held weapon turns past the direction from its user's aim source to the cursor, radians, as
    /// AnimController.DoHoldItem sets it: the weapon's aim angle, the turn it eases out of when equipped, and the wobble of
    /// injured or encumbered hands (GetAimWobble, a noise of the time the server shares); times the facing.
    /// </summary>
    public static float AimTurnOf(Character holder, Item item)
    {
        float turn = 0f;
        if (item.GetComponent<Holdable>() is { } holdable)
        {
            turn += MathHelper.ToRadians(holdable.AimAngle) + EquipTurnOf(holdable);
        }
        AnimController anim = holder.AnimController;
        if (WeaponBindings.AimWobble is { } wobble)
        {
            turn += wobble(anim, anim.GetLimb(LimbType.RightHand), anim.GetLimb(LimbType.LeftHand), item);
        }
        return float.IsFinite(turn) ? anim.Dir * turn : 0f;
    }

    /// <summary>
    /// The turn a held item eases out of after being equipped, radians, as Holdable.GetEquipRotationOffset will work it out
    /// when the game next turns it: Holdable.Update adds the tick to the timer first.
    /// </summary>
    private static float EquipTurnOf(Holdable holdable)
    {
        float full = MathHelper.ToRadians(holdable.EquipRotationDegrees);
        if (WeaponBindings.EquipTimer is not { } timer || MathF.Abs(full) < 1e-4f)
        {
            return 0f;
        }
        float turn = MathHelper.Lerp(full, 0f, Math.Clamp((timer(holdable) + (float)Timing.Step) / holdable.EquipRotationDuration, 0f, 1f));
        return float.IsFinite(turn) ? turn : 0f;
    }

    /// <summary>
    /// The weapon's spread for <paramref name="user"/>, degrees, as RangedWeapon.GetSpread works it out: from Spread toward
    /// UnskilledSpread by the square of the skill shortfall, less the user's spread reduction (enhanced vision's among
    /// them), plus the dual-wielding penalty less its reduction.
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
}
