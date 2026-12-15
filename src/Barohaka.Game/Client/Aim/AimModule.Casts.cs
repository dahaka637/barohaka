using Barohaka.Core.Ballistics;
using Barohaka.Core.Settings;
using Barohaka.Core.Targeting;
using Barohaka.Input;
using Barohaka.Runtime;
using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Aim;

/// <summary>The aim's casts against the world: what blocks a shot (the own hull included), what a shot meets, and where a held weapon's round really leaves from.</summary>
internal sealed partial class AimModule
{
    /// <summary>
    /// Casts the straight path from the muzzle to the meeting point as a round flies it (<see cref="RoundCast"/>): walls,
    /// doors, terrain and bodies block; a submarine stops it only where a wall of it stands, so through a breach it reaches
    /// whoever is inside or beyond. A submarine aimed at is hit by its walls, not blocked. A turret sits outside its own
    /// submarine's outer hull: its walls are looked for apart (<see cref="OwnHullHit"/>), to be told as the own hull.
    /// </summary>
    private bool IsBlocked(Target target, in AimSolution solution)
    {
        target.OwnHull = false;
        Vector2 start = new(solution.Muzzle.X, solution.Muzzle.Y);
        Vector2 end = new(solution.Impact.X, solution.Impact.Y);
        bool handheld = weapon.Kind == WeaponKind.Handheld;
        if (handheld && Character.Controlled is { } shooter
            && LaunchBehindWall(shooter, start - (weapon.Frame?.SimPosition ?? Vector2.Zero)) is not null)
        {
            return true; // the barrel pokes through a door or wall: the round leaves from behind the shoulder into it
        }
        Submarine? own = handheld ? weapon.Frame : weapon.Item.Submarine;
        Submarine? targetSub = target.Submarine;
        if (!handheld && own != targetSub && OwnHullHit(own, start, end) is not null)
        {
            target.OwnHull = true;
            return true; // the firing submarine's own wall is in the way: the round would strike it
        }
        // Bodies block too (a corpse, a creature that is not the target, a severed limb): the round stops on them.
        Body? hit = RoundCast(start, end, fixture => !IsCharacter(fixture.Body.UserData, Character.Controlled) && !IgnoredByRounds(fixture.Body.UserData),
            own, handheld ? null : own, null, allowInside: false, out Vector2 at, out _);
        if (hit is null)
        {
            return false;
        }
        if (OwnerOf(hit.UserData) is { } owner)
        {
            // Someone aboard a submarine aimed at, met through its breach, is inside the target: not in its way.
            return owner != target.Character && (targetSub is null || owner.Submarine != targetSub) && !WithinBlast(end, at);
        }
        return hit.UserData switch
        {
            Submarine sub => sub != targetSub,
            Structure { Submarine: var wallOf } => wallOf is null || wallOf != targetSub,
            Item { Submarine: var itemOf } => itemOf is null || itemOf != targetSub,
            _ => true,
        };
    }

    /// <summary>What a round meets: walls and doors, the living and the dead, terrain.</summary>
    private const Category RoundMeets = Physics.CollisionLevel | Physics.CollisionWall | Physics.CollisionCharacter;

    /// <summary>A submarine is looked into when a stretch passes this near its borders, sim units.</summary>
    private const float NearSubmarine = 2f;

    // The cast under way in RoundCast (what the caller lets a round meet, the shooter's submarine, the one looked into),
    // read by two filters made once: a path's many stretches leave no garbage.
    private Predicate<Fixture> roundMeets = static _ => true;
    private Submarine? roundLauncher, roundInside;
    private Predicate<Fixture>? inWorld, inSubmarine;

    /// <summary>
    /// What a round flying straight from <paramref name="a"/> to <paramref name="b"/> (world physics space) meets first,
    /// where (<paramref name="at"/>, world space) and at what fraction of the stretch (<paramref name="fraction"/>; the
    /// largest float when nothing). The game keeps each submarine's inside in a physics space of its own, where its walls
    /// stand section by section (a destroyed section has no body; its whole-wall stand-in for repairs stops no round), and
    /// rounds meet them there. Its outer body in the world's space is no wall in itself: a round touching it strikes the
    /// wall standing there, or flies on through the breach (<c>Projectile.ShouldIgnoreSubmarineCollision</c>), except the
    /// fittings of another submarine's hull (an item's outer fixture), which stop it. So the world's space is cast for
    /// terrain, those in open water and such fittings, and every submarine the stretch passes is cast in its own space for
    /// its walls, doors and those aboard; the nearest of all is met.
    /// </summary>
    /// <param name="meets">What the caller lets a round meet, in any space.</param>
    /// <param name="launcher">The shooter's submarine: its outer body is not met from inside it.</param>
    /// <param name="skip">A submarine not looked into: the caller meets it its own way (a turret's own walls, a moving hull).</param>
    /// <param name="skipToo">Another such submarine.</param>
    /// <param name="allowInside">A start inside something meets it (a muzzle pressed into a wall).</param>
    private Body? RoundCast(Vector2 a, Vector2 b, Predicate<Fixture> meets, Submarine? launcher, Submarine? skip, Submarine? skipToo,
        bool allowInside, out Vector2 at, out float fraction)
    {
        roundMeets = meets;
        roundLauncher = launcher;
        inWorld ??= fixture => roundMeets(fixture) && fixture.Body.UserData is not Gap && (fixture.Body.UserData is not Submarine sub
            || sub != roundLauncher && fixture.UserData is Item && fixture.CollidesWith != Category.None);
        inSubmarine ??= fixture => roundMeets(fixture) && roundInside is { } inside && Inside(fixture.Body.UserData, inside);

        Body? met = Submarine.PickBody(a, b, null, RoundMeets, customPredicate: inWorld, allowInsideFixture: allowInside);
        fraction = met is null ? float.MaxValue : Math.Clamp(Submarine.LastPickedFraction, 0f, 1f);
        at = Submarine.LastPickedPosition;
        float left = MathF.Min(a.X, b.X) - NearSubmarine, right = MathF.Max(a.X, b.X) + NearSubmarine;
        float bottom = MathF.Min(a.Y, b.Y) - NearSubmarine, top = MathF.Max(a.Y, b.Y) + NearSubmarine;
        foreach (Submarine sub in Submarine.Loaded)
        {
            // Borders: around the submarine's centre, Y their top (up is +Y), display units.
            Rectangle borders = sub.Borders;
            if (sub == skip || sub == skipToo || sub.Removed || borders.Width <= 0)
            {
                continue;
            }
            float subLeft = (sub.WorldPosition.X + borders.X) / 100f, subTop = (sub.WorldPosition.Y + borders.Y) / 100f;
            if (right < subLeft || left > subLeft + borders.Width / 100f || bottom > subTop || top < subTop - borders.Height / 100f)
            {
                continue;
            }
            roundInside = sub;
            Vector2 offset = sub.SimPosition;
            Body? inside = Submarine.PickBody(a - offset, b - offset, null, RoundMeets, customPredicate: inSubmarine, allowInsideFixture: allowInside);
            if (inside is not null && Submarine.LastPickedFraction < fraction)
            {
                met = inside;
                fraction = Math.Clamp(Submarine.LastPickedFraction, 0f, 1f);
                at = Submarine.LastPickedPosition + offset;
            }
        }
        roundInside = null;
        return met;
    }

    /// <summary>
    /// Whether a round from the handheld weapon reaches <paramref name="character"/>, who is in another physics space
    /// (outside the shooter's submarine, or inside one from outside): no wall, door or terrain between the muzzle and its
    /// body's centre, as through a breach or an open hatch. Others' bodies come and go, they are the aim's own check. Asked
    /// by the target scanner for each such contact in range, a few times a second.
    /// </summary>
    private bool ThroughBreach(Character character)
    {
        // shortcut: one ray to the body's centre; a large creature showing only a limb through the breach is not taken.
        return character.AnimController.MainLimb is { Removed: false } main
            && RoundCast(weapon.PivotDisplay / 100f, main.WorldPosition / 100f, static fixture => OwnerOf(fixture.Body.UserData) is null,
                weapon.Frame, null, null, allowInside: false, out _, out _) is null;
    }

    /// <summary>
    /// True when a body met in <paramref name="sub"/>'s own physics space stops a round there, as the game's ray in a
    /// submarine's space has it (<c>Projectile.DoRayCast</c>): not what belongs to another submarine, nor a gap's or a
    /// room's; the rest is (its walls, doors, items and those aboard, a docking tube's walls, which have no owner, and a
    /// docking port's door, whose body names its door).
    /// </summary>
    private static bool Inside(object? userData, Submarine sub) => userData switch
    {
        Gap or Hull => false,
        Entity entity => entity.Submarine == sub,
        Limb limb => limb.character?.Submarine == sub,
        _ => true,
    };

    /// <summary>
    /// Where a straight stretch of a turret's shot (world physics space) meets a wall or door of the firing submarine, as a
    /// fraction of it, or null. The cast below leaves that submarine out (its outer hull surrounds the turret), but the game
    /// does not let a round through it: a round touching its own hull looks for a wall in the submarine's own physics space
    /// there and strikes it when one stands (<c>Projectile.ShouldIgnoreSubmarineCollision</c>). Searched in the same space.
    /// </summary>
    private static float? OwnHullHit(Submarine? own, Vector2 a, Vector2 b)
    {
        if (own is null || Vector2.DistanceSquared(a, b) < 1e-8f)
        {
            return null;
        }
        Vector2 offset = own.SimPosition;
        Body? wall = Submarine.PickBody(a - offset, b - offset, null, Physics.CollisionWall,
            customPredicate: fixture => fixture.Body.UserData is Structure { Submarine: var wallOf } && wallOf == own
                || fixture.Body.UserData is Item { Submarine: var itemOf } && itemOf == own);
        return wall is null ? null : Math.Clamp(Submarine.LastPickedFraction, 0f, 1f);
    }

    /// <summary>
    /// A body struck within the round's blast of where it was aimed does not save the target: the explosion takes both
    /// (a swarm's members in front of each other). <paramref name="aimed"/> and where the body was <paramref name="met"/>
    /// in the same space.
    /// </summary>
    private bool WithinBlast(Vector2 aimed, Vector2 met) =>
        MathF.Max(weapon.BlastRadius, weapon.BurstReach) > 0f
        && Vector2.Distance(met, aimed) <= MathF.Max(weapon.BlastRadius, weapon.BurstReach);

    /// <summary>The character a physics body belongs to (a limb or the collider), or null.</summary>
    private static Character? OwnerOf(object? userData) => userData switch
    {
        Limb limb => limb.character,
        Character character => character,
        _ => null,
    };

    /// <summary>True when a physics body belongs to <paramref name="character"/>.</summary>
    private static bool IsCharacter(object? userData, Character? character) => character is not null && OwnerOf(userData) == character;

    /// <summary>
    /// A character's collider, which rounds pass through: they strike its limbs, unless its ragdoll is simplified far from
    /// the camera (<c>Projectile.ShouldIgnoreCharacterFixture</c>). The collider is wider than the body: counting it would
    /// call a shot beside someone a hit.
    /// </summary>
    private static bool IgnoredByRounds(object? userData) => userData is Character { AnimController.SimplePhysicsEnabled: false };

    /// <summary>What a shot meets: a body (the dead, a severed limb), someone alive by relation, a submarine by relation (the own side's as the own hull), or terrain.</summary>
    private PathEnd Classify(Character me, Body hit, double now)
    {
        if (OwnerOf(hit.UserData) is { } body)
        {
            return body.IsDead || hit.UserData is Limb { IsSevered: true } ? PathEnd.Body
                : context.Hostility.Of(me, body) == Relation.Hostile ? PathEnd.HostileCharacter : PathEnd.Character;
        }
        Submarine? sub = hit.UserData switch
        {
            Submarine hull => hull,
            Structure { Submarine: { } wallOf } => wallOf,
            Item { Submarine: { } itemOf } => itemOf,
            _ => null,
        };
        if (sub is null)
        {
            return PathEnd.Terrain;
        }
        // The own side's submarine reads as the own hull: never a target, always a warning.
        return context.Hostility.Of(me, sub, now) switch
        {
            Relation.Hostile => PathEnd.HostileSubmarine,
            Relation.Friendly => PathEnd.OwnSubmarine,
            _ => PathEnd.Submarine,
        };
    }

    /// <summary>
    /// Where the game launches a held weapon's round when something solid (a wall, a closed door, terrain, an item that
    /// blocks) lies between the shooter's aim source and the muzzle (<c>Projectile.Shoot</c>): just behind the aim source,
    /// so the round meets that obstacle. The game lets a barrel poke through a door, its round does not. Null when the
    /// muzzle is clear. Physics space (the shooter's), as the muzzle given.
    /// </summary>
    private static Vector2? LaunchBehindWall(Character me, Vector2 muzzle)
    {
        Vector2 source = me.AnimController.AimSourceSimPos;
        if (Vector2.DistanceSquared(source, muzzle) < 1e-4f)
        {
            return null;
        }
        // The shooter's own bodies and the pushers of what it holds are the round's ignored bodies.
        Body? wall = Submarine.PickBody(source, muzzle, null, Physics.CollisionWall | Physics.CollisionItemBlocking | Physics.CollisionLevel,
            customPredicate: fixture => !IsCharacter(fixture.Body.UserData, me) && !(fixture.Body.UserData is Holdable held && me.HeldItems.Contains(held.Item)));
        // shortcut: the game backs off by the round's own size when it is over 0.1 m; the round still meets the same wall.
        return wall is null ? null : source - Vector2.Normalize(muzzle - source) * 0.1f;
    }

    /// <summary>True when a physics body belongs to <paramref name="sub"/>: its hull body or one of its walls.</summary>
    private static bool BelongsTo(object? userData, Submarine? sub) => sub is not null && userData switch
    {
        Submarine hull => hull == sub,
        Structure wall => wall.Submarine == sub,
        Item item => item.Submarine == sub,
        _ => false,
    };
}
