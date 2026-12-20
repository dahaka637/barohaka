using Barohaka.World;
using Barohaka.Client.Platform;
using Barohaka.Client.World;
using Barohaka.World.Weapon;
using Barohaka.Core.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.Core.Mathematics;
using Barotrauma;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Client.Features.Aim;

/// <summary>
/// The predicted flights the aim shows: the barrel's path with the guide's hull's ghost (<see cref="FirePath"/>), and a
/// held weapon's line of fire (<see cref="HandLine"/>), cast as rounds fly (<see cref="RoundCast"/>), cut at the first
/// thing met and named by what it is (<see cref="PathRules"/>).
/// </summary>
internal sealed class AimPaths(AimState aim, AimSolving solving)
{
    private const double PathInterval = 0.05;
    private const int PathTicksPerPoint = 6, HandTicksPerPoint = 3;
    private const float HandRayMetres = 120f, HandHorizonSeconds = 3f;

    private readonly NumVector2[] pathBuffer = new NumVector2[FirePath.MaxPoints];
    private readonly float[] pathTimes = new float[FirePath.MaxPoints];
    private readonly NumVector2[] handBuffer = new NumVector2[HandLine.MaxPoints];
    private double nextPathAt;
    private Submarine? pathOwn, pathMoving;
    private Character? shooter;
    private Predicate<Fixture>? pathMeets, handMeets;

    /// <summary>True when the weapon has the fire path: a turret, or a flying round's weapon in open water.</summary>
    public static bool HasPath(in WeaponState weapon) =>
        weapon.Kind == WeaponKind.Turret || weapon.Frame is null && weapon.ShotKnown && !weapon.Shot.Hitscan;

    /// <summary>The barrel's flight, 20 times a second, into <paramref name="path"/>; emptied without a path.</summary>
    public void BuildPath(Character me, FirePath path, double now)
    {
        if (!aim.HasWeapon || !HasPath(aim.Weapon) || !aim.Weapon.ShotKnown)
        {
            path.Count = 0;
            path.GhostSub = null;
            return;
        }
        if (now < nextPathAt && path.Valid)
        {
            return;
        }
        nextPathAt = now + PathInterval;
        WeaponState weapon = aim.Weapon;
        path.Angle = weapon.BarrelAngle;
        path.Pivot = weapon.PivotDisplay;
        // A fused round (flak) bursts at its fuse, so its path ends there; others fly on harmless past deactivation.
        bool fused = weapon.BurstReach > 0f;
        float horizon = fused ? MathF.Min(weapon.ReachSeconds, WeaponReader.HorizonSeconds) : WeaponReader.HorizonSeconds;
        int count = FlightPath.Sample(weapon.Shot, weapon.Launcher, weapon.BarrelAngle, weapon.SubmergedFraction, horizon, PathTicksPerPoint,
            pathBuffer, pathTimes);
        int reachIndex = PathRules.ReachIndex(pathTimes.AsSpan(0, count), weapon.ReachSeconds, WeaponReader.HorizonSeconds, fused);
        Submarine? own = weapon.Item.Submarine;
        // The guide's submarine moves while the round flies: the static cast ignores it, it is met below where it will be.
        Submarine? moving = aim.Guide?.Submarine;
        (pathOwn, pathMoving, shooter) = (own, moving, me);
        pathMeets ??= fixture => !Belongs(fixture.Body.UserData, pathOwn) && !Belongs(fixture.Body.UserData, pathMoving)
            && RoundCast.OwnerOf(fixture.Body.UserData) != shooter && !RoundCast.IgnoredByRounds(fixture.Body.UserData);
        PathEnd end = PathEnd.Horizon;
        // The own walls are only looked for where the path runs near the own submarine (sim units, with a margin).
        NumVector2 ownCenter = own is null ? default : new NumVector2(own.WorldPosition.X, own.WorldPosition.Y) / 100f;
        float ownReach = own is null ? 0f : MathF.Max(own.Borders.Width, own.Borders.Height) / 100f;
        for (int i = 1; i < count; i++)
        {
            Vector2 a = new(pathBuffer[i - 1].X, pathBuffer[i - 1].Y), b = new(pathBuffer[i].X, pathBuffer[i].Y);
            if (Vector2.DistanceSquared(a, b) < 1e-8f)
            {
                continue;
            }
            float? ownWall = own is not null && Vectors.DistanceToSegment(ownCenter, pathBuffer[i - 1], pathBuffer[i]) <= ownReach
                ? aim.Fire.OwnHullHit(own, a, b) : null;
            Body? hit = aim.Fire.Rounds.Cast(a, b, pathMeets, own, own, moving, allowInside: false, out Vector2 at, out float fraction);
            if (ownWall is { } wallFraction && wallFraction <= fraction)
            {
                fraction = wallFraction;
                at = a + (b - a) * wallFraction;
                end = PathEnd.OwnSubmarine;
            }
            else if (hit is not null)
            {
                end = Classify(hit);
            }
            else
            {
                continue;
            }
            pathTimes[i] = pathTimes[i - 1] + (pathTimes[i] - pathTimes[i - 1]) * fraction;
            pathBuffer[i] = new NumVector2(at.X, at.Y);
            count = i + 1;
            break;
        }
        count = Ghost(path, moving, count, reachIndex, ref end);
        for (int i = 0; i < count; i++)
        {
            path.Points[i] = new Vector2(pathBuffer[i].X, pathBuffer[i].Y) * 100f;
        }
        end = PathRules.Settle(end, count - 1, reachIndex);
        path.ReachIndex = Math.Min(reachIndex, count - 1);
        path.Count = count;
        path.End = end;
        path.BlastRadius = weapon.BlastRadius * 100f;
        path.BurstReach = end == PathEnd.Horizon ? weapon.BurstReach * 100f : 0f;
        path.Danger = PathRules.Bursts(end, weapon.BlastRadius, weapon.BurstReach) && solving.BlastReachesOwn(pathBuffer[count - 1]);
    }

    /// <summary>
    /// The ghost of the guide's submarine: where it will be when this shot gets to it. The path is tested against the hull
    /// moving at its velocity, so a crossing hull is met where it will be; a hit cuts the path there. Without one, the
    /// ghost sits where the round passes nearest, if that is close (a near miss to correct). Returns the point count.
    /// </summary>
    private int Ghost(FirePath path, Submarine? sub, int count, int reachIndex, ref PathEnd end)
    {
        path.GhostSub = null;
        path.GhostHit = GhostState.None;
        if (sub is not { HullVertices: { Count: >= 3 } hull, PhysicsBody: { } body } || count < 2)
        {
            return count;
        }
        Span<NumVector2> polygon = stackalloc NumVector2[Math.Min(hull.Count, 64)];
        for (int i = 0; i < polygon.Length; i++)
        {
            polygon[i] = new NumVector2(hull[i].X, hull[i].Y);
        }
        // World position: Submarine.SimPosition is in the game's hidden sub space, not where the hull is.
        var position = new NumVector2(sub.WorldPosition.X, sub.WorldPosition.Y) / 100f;
        var velocity = new NumVector2(body.LinearVelocity.X, body.LinearVelocity.Y);
        HullHit meet = HullHitTest.Find(pathBuffer.AsSpan(0, count), pathTimes.AsSpan(0, count), polygon, position, velocity);
        float time;
        if (meet.Hit && meet.Segment <= reachIndex + 1)
        {
            pathBuffer[meet.Segment] = meet.Point;
            pathTimes[meet.Segment] = meet.Time;
            count = meet.Segment + 1;
            end = PathRules.OfGhost(aim.Context.Relations.Of(sub).Relation);
            path.GhostHit = meet.Central ? GhostState.Central : GhostState.Hull;
            time = meet.Time;
        }
        else
        {
            float extent = MathF.Max(sub.Borders.Width, sub.Borders.Height) / 200f;
            float best = float.MaxValue;
            time = 0f;
            for (int i = 1; i < count; i++)
            {
                float distance = NumVector2.Distance(pathBuffer[i], position + velocity * pathTimes[i]);
                if (distance < best)
                {
                    (best, time) = (distance, pathTimes[i]);
                }
            }
            if (best > MathF.Max(extent * 2f, 10f))
            {
                return count;
            }
            path.GhostHit = GhostState.Near;
        }
        path.GhostSub = sub;
        path.GhostShift = new Vector2(velocity.X, velocity.Y) * (time * 100f);
        path.GhostTime = time;
        return count;
    }

    /// <summary>
    /// A held weapon's line of fire where the fire path does not cover it (inside a submarine, an instant ray), every tick:
    /// the walls standing in the submarine, out through a breach, terrain and limbs; it ends on the first thing met. A
    /// barrel poking through a wall fires into it: no line then. None while the laser's setting hides it (<paramref name="shown"/>).
    /// </summary>
    public void BuildHand(Character me, HandLine line, bool shown)
    {
        line.Count = 0;
        WeaponState weapon = aim.Weapon;
        if (!aim.HasWeapon || weapon.Kind != WeaponKind.Handheld || !weapon.ShotKnown || HasPath(weapon) || !shown)
        {
            return;
        }
        ShotModel model = weapon.Shot.Hitscan ? weapon.Shot with { HitscanRange = MathF.Min(weapon.Shot.HitscanRange, HandRayMetres) } : weapon.Shot;
        float horizon = weapon.ReachSeconds > 0f ? MathF.Min(weapon.ReachSeconds, HandHorizonSeconds) : HandHorizonSeconds;
        int count = FlightPath.Sample(model, weapon.Launcher, weapon.BarrelAngle, weapon.SubmergedFraction, horizon, HandTicksPerPoint, handBuffer,
            medium: aim.Reader.Medium.At);
        if (count < 2 || aim.Fire.MuzzleBlocked(me, weapon, new Vector2(handBuffer[0].X, handBuffer[0].Y)))
        {
            return;
        }
        shooter = me;
        handMeets ??= fixture => RoundCast.OwnerOf(fixture.Body.UserData) != shooter && !RoundCast.IgnoredByRounds(fixture.Body.UserData);
        PathEnd end = PathEnd.Horizon;
        for (int i = 1; i < count; i++)
        {
            Vector2 a = new(handBuffer[i - 1].X, handBuffer[i - 1].Y), b = new(handBuffer[i].X, handBuffer[i].Y);
            // A muzzle pressed into a wall is blocked by it, as the game's ray tests its start point too (Projectile.DoRayCast).
            Body? hit = aim.Fire.Rounds.Cast(a, b, handMeets, weapon.Frame, null, null, allowInside: i == 1, out Vector2 at, out _);
            if (hit is null)
            {
                continue;
            }
            handBuffer[i] = new NumVector2(at.X, at.Y);
            count = i + 1;
            end = PathRules.ForHand(Classify(hit));
            break;
        }
        for (int i = 0; i < count; i++)
        {
            line.Points[i] = new Vector2(handBuffer[i].X, handBuffer[i].Y) * 100f;
        }
        line.Count = count;
        line.End = end;
        line.Curved = !weapon.Shot.Hitscan;
        line.BlastRadius = end != PathEnd.Horizon ? weapon.BlastRadius * 100f : 0f;
        line.Danger = line.BlastRadius > 0f && Vector2.Distance(me.WorldPosition, line.Points[count - 1]) <= line.BlastRadius;
    }

    /// <summary>What a struck body is, as a path's end.</summary>
    private PathEnd Classify(Body hit)
    {
        if (RoundCast.OwnerOf(hit.UserData) is { } body)
        {
            return PathRules.OfCharacter(body.IsDead || hit.UserData is Limb { IsSevered: true }, aim.Context.Relations.Of(body).Relation);
        }
        return RoundCast.SubmarineOf(hit.UserData) is { } sub ? PathRules.OfSubmarine(aim.Context.Relations.Of(sub).Relation) : PathEnd.Terrain;
    }

    /// <summary>True when a struck body belongs to <paramref name="sub"/> (its hull, a wall or an item of it).</summary>
    private static bool Belongs(object? userData, Submarine? sub) => sub is not null && RoundCast.SubmarineOf(userData) == sub;
}
