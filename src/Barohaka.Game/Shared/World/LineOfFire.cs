using Barohaka.World.Contacts;
using Barohaka.World.Weapon;
using Barohaka.Core.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.Core.World;
using Barohaka.World;
using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.World;

/// <summary>
/// What blocks a shot, read as rounds fly (<see cref="RoundCast"/>): walls, doors, terrain and bodies; the turret's own
/// submarine's walls apart; a held weapon's barrel poking through a wall. What blocks is named by the structure it belongs
/// to, by the one definition (the own submarine, an outpost, a wreck…), so an outpost's wall is never the own hull.
/// </summary>
internal sealed class LineOfFire(WorldFrame frame)
{
    private readonly RoundCast rounds = new(frame);
    private Character? shooter;
    private Submarine? hullOf;
    private Predicate<Fixture>? pathMeets, ownHullWalls, launchMeets;
    private static readonly Predicate<Fixture> WallsOnly = static fixture => RoundCast.OwnerOf(fixture.Body.UserData) is null;

    /// <summary>The casts every feature shares.</summary>
    public RoundCast Rounds => rounds;

    /// <summary>
    /// Whether the straight path from the muzzle to the meeting point is blocked for <paramref name="target"/>, and by what
    /// structure (null: terrain, a body, or nothing). A held weapon's target nearer than its muzzle is tested from the aim
    /// source: the barrel reaches past the body, often into the wall behind it.
    /// </summary>
    public bool IsBlocked(Character me, in WeaponState weapon, Contact target, in AimSolution solution, out StructureKind? blockedBy)
    {
        var impact = new Vector2(solution.Impact.X, solution.Impact.Y);
        if (weapon.Kind == WeaponKind.Handheld && NumVector2.Distance(weapon.Launcher.Pivot, solution.Impact) <= weapon.Launcher.MuzzleOffset.Length())
        {
            return PathBlocked(me, weapon, target, new Vector2(weapon.Launcher.Pivot.X, weapon.Launcher.Pivot.Y), impact, out blockedBy);
        }
        var start = new Vector2(solution.Muzzle.X, solution.Muzzle.Y);
        if (MuzzleBlocked(me, weapon, start))
        {
            blockedBy = null;
            return true; // the barrel pokes through a door or wall: the round leaves from behind the shoulder into it
        }
        return PathBlocked(me, weapon, target, start, impact, out blockedBy);
    }

    /// <summary>True when a held weapon's round leaves from behind a wall or door its barrel pokes through.</summary>
    public bool MuzzleBlocked(Character me, in WeaponState weapon, Vector2 muzzle) =>
        weapon.Kind == WeaponKind.Handheld && LaunchBehindWall(me, muzzle - (weapon.Frame?.SimPosition ?? Vector2.Zero)) is not null;

    /// <summary>
    /// Whether a round flying straight from <paramref name="start"/> to <paramref name="end"/> (world sim units) is stopped
    /// before reaching <paramref name="target"/>: a submarine stops it only where a wall of it stands, so through a breach
    /// it reaches whoever is inside; a submarine aimed at is hit by its walls, not blocked; a body within the round's blast
    /// of the aim point does not save the target. A turret sits outside its own submarine's outer hull: its walls are
    /// looked for apart.
    /// </summary>
    public bool PathBlocked(Character me, in WeaponState weapon, Contact target, Vector2 start, Vector2 end, out StructureKind? blockedBy)
    {
        blockedBy = null;
        bool handheld = weapon.Kind == WeaponKind.Handheld;
        Submarine? own = handheld ? weapon.Frame : weapon.Item.Submarine;
        Submarine? targetSub = target.Submarine;
        if (!handheld && own is not null && own != targetSub && OwnHullHit(own, start, end) is not null)
        {
            blockedBy = WorldFrame.KindOf(own, me);
            return true; // the firing structure's own wall is in the way: the round would strike it
        }
        shooter = me;
        pathMeets ??= fixture => !(RoundCast.OwnerOf(fixture.Body.UserData) is { } owner && owner == shooter) && !RoundCast.IgnoredByRounds(fixture.Body.UserData);
        Body? hit = rounds.Cast(start, end, pathMeets, own, handheld ? null : own, null, allowInside: false, out Vector2 at, out _);
        if (hit is null)
        {
            return false;
        }
        if (RoundCast.OwnerOf(hit.UserData) is { } body)
        {
            // Someone aboard a submarine aimed at, met through its breach, is inside the target: not in its way.
            return body != target.Character && (targetSub is null || body.Submarine != targetSub) && !WithinBlast(weapon, end, at);
        }
        Submarine? struck = RoundCast.SubmarineOf(hit.UserData);
        if (struck is not null && struck == targetSub)
        {
            return false;
        }
        blockedBy = struck is null ? null : WorldFrame.KindOf(struck, me);
        return true;
    }

    /// <summary>True when no wall, door or terrain stands between two points (world sim units) for a held weapon's round.</summary>
    public bool WallFree(in WeaponState weapon, Vector2 from, Vector2 to) =>
        rounds.Cast(from, to, WallsOnly, weapon.Frame, null, null, allowInside: false, out _, out _) is null;

    /// <summary>
    /// Where the game launches a held weapon's round when something solid lies between the shooter's aim source and the
    /// muzzle (Projectile.Shoot): just behind the aim source, so the round meets that obstacle. Null when the muzzle is
    /// clear. The shooter's physics space, as the muzzle given.
    /// </summary>
    public Vector2? LaunchBehindWall(Character me, Vector2 muzzle)
    {
        Vector2 source = me.AnimController.AimSourceSimPos;
        if (Vector2.DistanceSquared(source, muzzle) < 1e-4f)
        {
            return null;
        }
        // The shooter's own bodies and the pushers of what it holds are the round's ignored bodies.
        shooter = me;
        launchMeets ??= fixture => !(RoundCast.OwnerOf(fixture.Body.UserData) is { } owner && owner == shooter)
            && !(fixture.Body.UserData is Holdable held && shooter!.HeldItems.Contains(held.Item));
        Body? wall = rounds.Pick(source, muzzle, Physics.CollisionWall | Physics.CollisionItemBlocking | Physics.CollisionLevel, launchMeets);
        // shortcut: the game backs off by the round's own size when it is over 0.1 m; the round still meets the same wall.
        return wall is null ? null : source - Vector2.Normalize(muzzle - source) * 0.1f;
    }

    /// <summary>
    /// Where a straight stretch of a turret's shot (world physics space) meets a wall or door of the firing submarine, as a
    /// fraction of it, or null: a round touching its own hull strikes the wall standing there
    /// (Projectile.ShouldIgnoreSubmarineCollision). Searched in that submarine's own space.
    /// </summary>
    public float? OwnHullHit(Submarine own, Vector2 a, Vector2 b)
    {
        if (Vector2.DistanceSquared(a, b) < 1e-8f)
        {
            return null;
        }
        Vector2 offset = own.SimPosition;
        hullOf = own;
        ownHullWalls ??= fixture => fixture.Body.UserData is Structure { Submarine: var wallOf } && wallOf == hullOf
            || fixture.Body.UserData is Item { Submarine: var itemOf } && itemOf == hullOf;
        Body? wall = rounds.Pick(a - offset, b - offset, Physics.CollisionWall, ownHullWalls);
        return wall is null ? null : Math.Clamp(rounds.LastFraction, 0f, 1f);
    }

    /// <summary>A body struck within the round's blast of where it was aimed does not save the target: the explosion takes both.</summary>
    private static bool WithinBlast(in WeaponState weapon, Vector2 aimed, Vector2 met)
    {
        float reach = MathF.Max(weapon.BlastRadius, weapon.BurstReach);
        return reach > 0f && Vector2.Distance(met, aimed) <= reach;
    }
}
