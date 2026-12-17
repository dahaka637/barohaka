using Barohaka.Client.Platform;
using Barohaka.Client.World.Contacts;
using Barohaka.World.Contacts;
using Barohaka.World.Weapon;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.Features.Aim;

/// <summary>The aim's output: its state copied into the <see cref="AimFrame"/> the HUD and the map draw from.</summary>
internal static class AimPublishing
{
    /// <summary>What the HUD and the map show, at the end of the tick: they never read the aim's working state.</summary>
    public static void Publish(AimState aim, AimFrame frame, bool smartVision)
    {
        WeaponState weapon = aim.Weapon;
        frame.HasWeapon = aim.HasWeapon;
        frame.Guided = aim.Guided;
        frame.HasPicture = aim.HasWeapon && AimPaths.HasPath(weapon);
        frame.OwnSubmarine = weapon.Item?.Submarine;
        frame.OwnVelocity = new Vector2(weapon.Launcher.CarrierVelocity.X, weapon.Launcher.CarrierVelocity.Y) * 100f;
        frame.Kind = weapon.Kind;
        frame.HeldBody = weapon.Kind == Core.Aim.WeaponKind.Handheld ? weapon.Item?.body : null;
        if (frame.HeldBody is { } held)
        {
            frame.HeldAt = held.Position + (held.Submarine?.Position ?? Vector2.Zero);
            frame.HeldAngle = held.Rotation;
        }
        frame.ShotKnown = weapon.ShotKnown;
        frame.Pivot = weapon.PivotDisplay;
        frame.BarrelAngle = weapon.BarrelAngle;
        System.Numerics.Vector2 muzzle = weapon.Launcher.MuzzleAt(weapon.BarrelAngle);
        frame.Muzzle = new Vector2(muzzle.X, muzzle.Y) * 100f;
        frame.Readiness = weapon.Readiness;
        frame.ReloadSeconds = weapon.ReloadSeconds;
        frame.SmartVision = smartVision;
        frame.LockOn = aim.Assist.Active;
        frame.Phase = aim.Assist.Phase;
        frame.CaptureRadius = aim.Assist.CaptureRadius;
        frame.LockedId = aim.Assist.TargetId;
        frame.GuideId = aim.Guide?.Id ?? -1;
        frame.HasArea = aim.HasArea;
        frame.AreaImpact = aim.AreaImpact;
        frame.AreaRadius = aim.AreaRadius;
        frame.AreaDanger = aim.AreaDanger;
        frame.AreaCount = aim.Contacts.TryGet(aim.FocusId, out Contact focus) ? focus.AreaCount : 0;
        frame.ClearMarks();
        foreach (Contact contact in aim.Contacts.Contacts)
        {
            var point = new Vector2(contact.Position.X, contact.Position.Y) * 100f;
            frame.Add(new ContactMark(contact.Id, contact.BoundsMin, contact.BoundsMax, point, contact.AimMarkDisplay,
                contact.CursorOrigin ?? weapon.PivotDisplay, contact.Solution, contact.Distance, contact.HitRadius, contact.Blocked,
                contact.BlockedBy, contact.InArea, contact.AreaCount, contact.WeakLimb >= 0, contact.WeakIsHead, contact.HitChance,
                contact.HitAt, contact.Submarine, new Vector2(contact.Velocity.X, contact.Velocity.Y) * 100f, contact.Hostile,
                contact.Character is { } being && !being.Params.HideInThermalGoggles));
        }
    }

    /// <summary>Nothing to show: no weapon this tick.</summary>
    public static void Unpublish(AimFrame frame)
    {
        frame.HasWeapon = frame.Guided = frame.HasPicture = frame.LockOn = frame.HasArea = false;
        frame.OwnSubmarine = null;
        frame.HeldBody = null;
        frame.LockedId = frame.GuideId = -1;
        frame.ClearMarks();
        frame.Path.Count = frame.Hand.Count = 0;
        frame.Path.GhostSub = null;
    }
}
