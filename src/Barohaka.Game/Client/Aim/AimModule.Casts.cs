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
    /// Casts the straight path from the muzzle to the meeting point as a round flies it (<see cref="PathBlocked"/>), after
    /// the held weapon's own launch (a barrel poking through a door shoots into it). <see cref="Target.OwnHull"/> tells when
    /// what blocks is the firing submarine's own hull.
    /// </summary>
    private bool IsBlocked(Target target, in AimSolution solution)
    {
        Vector2 start = new(solution.Muzzle.X, solution.Muzzle.Y);
        if (MuzzleBlocked(start))
        {
            target.OwnHull = false;
            return true; // the barrel pokes through a door or wall: the round leaves from behind the shoulder into it
        }
        bool blocked = PathBlocked(target, start, new Vector2(solution.Impact.X, solution.Impact.Y), out bool ownHull);
        target.OwnHull = ownHull;
        return blocked;
    }

    /// <summary>True when a held weapon's round leaves from behind a wall or door its barrel pokes through (<see cref="LaunchBehindWall"/>).</summary>
    private bool MuzzleBlocked(Vector2 muzzle) => weapon.Kind == WeaponKind.Handheld && Character.Controlled is { } shooter
        && LaunchBehindWall(shooter, muzzle - (weapon.Frame?.SimPosition ?? Vector2.Zero)) is not null;

    /// <summary>
    /// Whether a round flying straight from <paramref name="start"/> to <paramref name="end"/> (world sim units) is stopped
    /// before reaching <paramref name="target"/> (<see cref="RoundCast"/>): walls, doors, terrain and bodies block; a
    /// submarine stops it only where a wall of it stands, so through a breach it reaches whoever is inside or beyond. A
    /// submarine aimed at is hit by its walls, not blocked, and the target's own body is reached. A turret sits outside its
    /// own submarine's outer hull: its walls are looked for apart (<see cref="OwnHullHit"/>), told by <paramref name="ownHull"/>.
    /// </summary>
    private bool PathBlocked(Target target, Vector2 start, Vector2 end, out bool ownHull)
    {
        ownHull = false;
        bool handheld = weapon.Kind == WeaponKind.Handheld;
        Submarine? own = handheld ? weapon.Frame : weapon.Item.Submarine;
        Submarine? targetSub = target.Submarine;
        if (!handheld && own != targetSub && OwnHullHit(own, start, end) is not null)
        {
            ownHull = true;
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

    /// <summary>Points of a body whose line of fire is tested when its aim point is hidden, and when its centre is past a hull (every contact there, each scan).</summary>
    private const int SurfacePoints = 8, BreachPoints = 4;

    private readonly NumVector2[] surface = new NumVector2[SurfacePoints];

    // The line of fire the weak-point choice tests (set by ChooseWeakPoint for its call): from the muzzle to a point of the
    // body carried to where it will be when the round arrives. The delegate is made once.
    private Target? sightTarget;
    private Vector2 sightStart;
    private NumVector2 sightLead;
    private Func<NumVector2, bool>? inSight;

    /// <summary>Whether a round reaches <paramref name="point"/> of the body being chosen on (its position now, sim units).</summary>
    private bool InSight(NumVector2 point) =>
        sightTarget is not null && !PathBlocked(sightTarget, sightStart, new Vector2(point.X + sightLead.X, point.Y + sightLead.Y), out _);

    /// <summary>
    /// With the aim point hidden, whether a round still reaches another part of the body (docs/03-aim-model.md §10): the
    /// focus chooses its weak point again among the parts in sight, unless it chose a moment ago, and the aim takes that
    /// point from the next tick; any other target counts while some part of it shows, an edge past a wall included, so a
    /// body half behind cover can be taken. A barrel poking through a wall reaches nothing.
    /// </summary>
    private bool InSightElsewhere(Target target, in AimSolution solution, bool focused, double now)
    {
        Vector2 start = new(solution.Muzzle.X, solution.Muzzle.Y);
        if (target.Character is not { } character || MuzzleBlocked(start))
        {
            return false;
        }
        if (focused)
        {
            if (now - target.WeakPointAt >= LockedBlockInterval)
            {
                target.WeakPointAt = double.NegativeInfinity;
                ChooseWeakPoint(target, solution, now);
            }
            if (target.WeakPoint.Current.Part < 0)
            {
                return false;
            }
            // The aim takes the chosen point at once, where its part is now (not eased toward it from behind the wall):
            // the very point the choice tested. The step is not motion.
            Step(target);
            return true;
        }
        NumVector2 path = solution.Impact - solution.Muzzle;
        int count = WeakPointSelector.Surface(weakPoints.Shapes(character), path, surface);
        NumVector2 lead = solution.Impact - target.Position;
        for (int i = 0; i < count; i++)
        {
            NumVector2 at = surface[i] + lead;
            if (!PathBlocked(target, start, new Vector2(at.X, at.Y), out _))
            {
                return true;
            }
        }
        return false;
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

    // The same for the casts made every tick (OwnHullHit, LaunchBehindWall, the paths drawn): each filter reads what its
    // cast leaves out from a field, so it is made once.
    private Submarine? hullOf, pathOwn, pathMoving;
    private Character? launchShooter, pathShooter, handShooter;
    private Predicate<Fixture>? ownHullWalls, launchMeets, pathMeets, handMeets;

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
    /// body, as through a breach or an open hatch: its centre, or else one of four points spread over it where rounds would
    /// strike (<see cref="WeakPointSelector.Surface"/>), so a large creature showing its flank through the breach is taken. Others' bodies come and go, they are the aim's own
    /// check. Asked by the target scanner for each such contact in range, a few times a second.
    /// </summary>
    private bool ThroughBreach(Character character)
    {
        if (character.AnimController.MainLimb is not { Removed: false } main)
        {
            return false;
        }
        Vector2 from = weapon.PivotDisplay / 100f, centre = main.WorldPosition / 100f;
        if (WallFree(from, centre))
        {
            return true;
        }
        int count = WeakPointSelector.Surface(weakPoints.Shapes(character), new NumVector2(centre.X - from.X, centre.Y - from.Y), surface.AsSpan(0, BreachPoints));
        for (int i = 0; i < count; i++)
        {
            if (WallFree(from, new Vector2(surface[i].X, surface[i].Y)))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>True when no wall, door or terrain stands between two points (world sim units) for a round from the handheld weapon.</summary>
    private bool WallFree(Vector2 from, Vector2 to) =>
        RoundCast(from, to, static fixture => OwnerOf(fixture.Body.UserData) is null, weapon.Frame, null, null, allowInside: false, out _, out _) is null;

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
    private float? OwnHullHit(Submarine? own, Vector2 a, Vector2 b)
    {
        if (own is null || Vector2.DistanceSquared(a, b) < 1e-8f)
        {
            return null;
        }
        Vector2 offset = own.SimPosition;
        hullOf = own;
        ownHullWalls ??= fixture => fixture.Body.UserData is Structure { Submarine: var wallOf } && wallOf == hullOf
            || fixture.Body.UserData is Item { Submarine: var itemOf } && itemOf == hullOf;
        Body? wall = Submarine.PickBody(a - offset, b - offset, null, Physics.CollisionWall, customPredicate: ownHullWalls);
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
    private Vector2? LaunchBehindWall(Character me, Vector2 muzzle)
    {
        Vector2 source = me.AnimController.AimSourceSimPos;
        if (Vector2.DistanceSquared(source, muzzle) < 1e-4f)
        {
            return null;
        }
        // The shooter's own bodies and the pushers of what it holds are the round's ignored bodies.
        launchShooter = me;
        launchMeets ??= fixture => !IsCharacter(fixture.Body.UserData, launchShooter!)
            && !(fixture.Body.UserData is Holdable held && launchShooter!.HeldItems.Contains(held.Item));
        Body? wall = Submarine.PickBody(source, muzzle, null, Physics.CollisionWall | Physics.CollisionItemBlocking | Physics.CollisionLevel,
            customPredicate: launchMeets);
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
