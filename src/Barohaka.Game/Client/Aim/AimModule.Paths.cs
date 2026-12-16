using Barohaka.Core.Ballistics;
using Barohaka.Core.Settings;
using Barohaka.Core.Targeting;
using Barohaka.Runtime;
using Barotrauma;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Aim;

/// <summary>The predicted flights the aim draws: the fire-control picture (the barrel's path, the target hull's ghost) and a handheld weapon's line of fire.</summary>
internal sealed partial class AimModule
{
    /// <summary>The fire-control picture (<see cref="FireControlPicture"/>): focus every tick, the barrel's flight 20×/s.</summary>
    private void PublishFireControl(Character me, double now)
    {
        FireControlPicture picture = context.FireControl;
        // At a turret, or aiming a special handheld weapon (an RPG, a rifle) in open water: its flight is predicted the same way.
        picture.Active = hasWeapon && (weapon.Kind == WeaponKind.Turret || weapon.Frame is null && weapon.ShotKnown && !weapon.Shot.Hitscan);
        picture.Handheld = weapon.Kind == WeaponKind.Handheld;
        if (!picture.Active)
        {
            picture.PathCount = 0;
            picture.HasFocus = false;
            picture.GhostSub = null;
            // The guide belongs to the picture: kept, a turret's target would hold the focus of the weapon taken next.
            GuideTarget = null;
            return;
        }
        picture.OwnSubmarine = weapon.Item.Submarine;
        picture.Pivot = weapon.PivotDisplay;
        picture.OwnVelocity = new Vector2(weapon.Launcher.CarrierVelocity.X, weapon.Launcher.CarrierVelocity.Y) * 100f;

        Target? focus = null;
        bool locked = assist.TargetId >= 0 && scanner.TryGet(assist.TargetId, out focus);
        // A handheld weapon guides onto what the cursor is near (a creature, a sub), else onto the hostile submarine in
        // its direction wherever it is, as a turret does.
        GuideTarget = locked ? focus
            : weapon.Kind == WeaponKind.Handheld && NearCursor(handheldFocus) && scanner.TryGet(handheldFocus, out Target aimed) ? aimed
            : BarrelTarget();
        if (!locked && GuideTarget is not null)
        {
            focus = GuideTarget;
        }
        else if (!locked)
        {
            // Not locked: the target the lock would take (nearest the cursor), else the nearest one.
            float best = float.PositiveInfinity, nearest = float.PositiveInfinity;
            Target? byDistance = null;
            for (int i = 0; i < candidateCount; i++)
            {
                if (!scanner.TryGet(candidates[i].Id, out Target candidate))
                {
                    continue;
                }
                float score = AimAssist.Score(candidates[i]);
                if (score < best)
                {
                    best = score;
                    focus = candidate;
                }
                if (candidate.Distance < nearest)
                {
                    nearest = candidate.Distance;
                    byDistance = candidate;
                }
            }
            focus ??= byDistance;
            GuideTarget = focus;
        }
        picture.HasFocus = focus is not null;
        picture.FocusLocked = locked;
        if (focus is not null)
        {
            picture.FocusPosition = new Vector2(focus.Position.X * 100f, focus.Position.Y * 100f);
            picture.FocusMin = focus.BoundsMin;
            picture.FocusMax = focus.BoundsMax;
            picture.FocusVelocity = new Vector2(focus.Velocity.X, focus.Velocity.Y) * 100f;
            picture.HasMeeting = focus.Solution.IsHit;
            picture.AreaRadius = HasArea ? AreaRadius : 0f;
            picture.AreaCount = HasArea ? focus.AreaCount : 0;
            picture.AreaDanger = HasArea && AreaDanger;
            picture.Meeting = new Vector2(focus.Solution.Impact.X * 100f, focus.Solution.Impact.Y * 100f);
        }

        if (!weapon.ShotKnown)
        {
            picture.PathCount = 0;
            picture.GhostSub = null;
            return;
        }
        if (now < nextPathAt)
        {
            return;
        }
        nextPathAt = now + PathInterval;
        BuildPath(me, picture, now);
    }

    /// <summary>The barrel's flight if fired now, cut at the first thing it meets: terrain, a body, a wall (of the firing submarine too; another submarine by the walls standing in it).</summary>
    private void BuildPath(Character me, FireControlPicture picture, double now)
    {
        picture.PathAngle = weapon.BarrelAngle;
        picture.PathPivot = weapon.PivotDisplay;
        // The whole flight up to the horizon: past its deactivation a round keeps flying, harmless (drawn fainter from
        // ReachIndex on). A fused round (flak) bursts at its fuse, so its path ends there.
        bool fused = weapon.BurstReach > 0f;
        int count = FlightPath.Sample(weapon.Shot, weapon.Launcher, weapon.BarrelAngle, weapon.SubmergedFraction,
            fused ? MathF.Min(weapon.ReachSeconds, WeaponProbe.HorizonSeconds) : WeaponProbe.HorizonSeconds, PathTicksPerPoint, pathBuffer, pathTimes);
        int reachIndex = int.MaxValue;
        if (!fused && weapon.ReachSeconds < WeaponProbe.HorizonSeconds)
        {
            for (int i = 1; i < count; i++)
            {
                if (pathTimes[i] > weapon.ReachSeconds)
                {
                    reachIndex = i - 1;
                    break;
                }
            }
        }
        Submarine? own = weapon.Item.Submarine;
        // The guide's submarine moves while the round flies: the static cast ignores it, it is met below where it will be.
        Submarine? moving = GuideTarget?.Submarine;
        PathEnd end = PathEnd.Horizon;
        // Bodies too, living or dead: a round stops on the first one it meets. One filter for the whole path.
        (pathOwn, pathMoving, pathShooter) = (own, moving, me);
        Predicate<Fixture> meets = pathMeets ??= fixture => !BelongsTo(fixture.Body.UserData, pathOwn) && !BelongsTo(fixture.Body.UserData, pathMoving)
            && !IsCharacter(fixture.Body.UserData, pathShooter!) && !IgnoredByRounds(fixture.Body.UserData);
        // The own walls are only looked for where the path runs near the own submarine (sim units, with a margin).
        Vector2 ownCenter = own is null ? Vector2.Zero : own.WorldPosition / 100f;
        float ownReach = own is null ? 0f : MathF.Max(own.Borders.Width, own.Borders.Height) / 100f;
        for (int i = 1; i < count; i++)
        {
            Vector2 a = new(pathBuffer[i - 1].X, pathBuffer[i - 1].Y), b = new(pathBuffer[i].X, pathBuffer[i].Y);
            if (Vector2.DistanceSquared(a, b) < 1e-8f)
            {
                continue;
            }
            // The firing submarine's own walls first (its own physics space): a round strikes them too.
            float? ownWall = own is not null && Core.Mathematics.Vectors.DistanceToSegment(new NumVector2(ownCenter.X, ownCenter.Y), new NumVector2(a.X, a.Y), new NumVector2(b.X, b.Y)) <= ownReach ? OwnHullHit(own, a, b) : null;
            // Other submarines by the walls standing in them: through a breach the round flies on inside.
            Body? hit = RoundCast(a, b, meets, own, own, moving, allowInside: false, out Vector2 at, out float fraction);
            if (ownWall is { } wallFraction && wallFraction <= fraction)
            {
                fraction = wallFraction;
                at = a + (b - a) * wallFraction;
                end = PathEnd.OwnSubmarine;
            }
            else if (hit is not null)
            {
                end = Classify(me, hit, now);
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
        count = Ghost(me, picture, moving, count, reachIndex, ref end, now);
        for (int i = 0; i < count; i++)
        {
            picture.Path[i] = new Vector2(pathBuffer[i].X * 100f, pathBuffer[i].Y * 100f);
        }
        // Meeting something after deactivation deals no damage: not a hit, whatever it is.
        if (count - 1 > reachIndex && end != PathEnd.Horizon)
        {
            end = PathEnd.Terrain;
        }
        picture.ReachIndex = Math.Min(reachIndex, count - 1);
        picture.PathCount = count;
        picture.End = end;
        picture.BurstReach = end == PathEnd.Horizon ? weapon.BurstReach * 100f : 0f;
        // The round's own blast where the barrel's shot ends, and whether it would reach the own submarine or crew.
        picture.BlastRadius = weapon.BlastRadius * 100f;
        bool bursts = end != PathEnd.Horizon && weapon.BlastRadius > 0f || end == PathEnd.Horizon && weapon.BurstReach > 0f;
        picture.PathDanger = bursts && BlastReachesOwn(pathBuffer[count - 1]);
    }

    /// <summary>
    /// The ghost of the guide's submarine: where it will be when this shot, fired now, gets to it. The path is tested
    /// against the hull moving at its velocity (each segment taken into the hull's frame at its own time), so a crossing
    /// hull is met where it will be. A hit cuts the path there (centre band or hull). Without a hit, the ghost sits at the
    /// moment the round passes nearest to it, if that is close (a near miss to correct); otherwise none (the HUD then shows
    /// where it will be for a shot along the guide). Returns the path's point count.
    /// </summary>
    private int Ghost(Character me, FireControlPicture picture, Submarine? sub, int count, int reachIndex, ref PathEnd end, double now)
    {
        picture.GhostSub = null;
        picture.GhostHit = GhostState.None;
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
        var position = new NumVector2(sub.WorldPosition.X / 100f, sub.WorldPosition.Y / 100f);
        var velocity = new NumVector2(body.LinearVelocity.X, body.LinearVelocity.Y);
        HullHit meet = HullHitTest.Find(pathBuffer.AsSpan(0, count), pathTimes.AsSpan(0, count), polygon, position, velocity);
        float time;
        if (meet.Hit && meet.Segment <= reachIndex + 1)
        {
            pathBuffer[meet.Segment] = meet.Point;
            pathTimes[meet.Segment] = meet.Time;
            count = meet.Segment + 1;
            end = context.Hostility.Of(me, sub, now) == Relation.Hostile ? PathEnd.HostileSubmarine : PathEnd.Submarine;
            picture.GhostHit = meet.Central ? GhostState.Central : GhostState.Hull;
            time = meet.Time;
        }
        else
        {
            // The round's nearest pass by the hull's centre as it moves.
            float extent = MathF.Max(sub.Borders.Width, sub.Borders.Height) / 200f;
            float best = float.MaxValue;
            time = 0f;
            for (int i = 1; i < count; i++)
            {
                float distance = NumVector2.Distance(pathBuffer[i], position + velocity * pathTimes[i]);
                if (distance < best)
                {
                    best = distance;
                    time = pathTimes[i];
                }
            }
            if (best > MathF.Max(extent * 2f, 10f))
            {
                return count;
            }
            picture.GhostHit = GhostState.Near;
        }
        picture.GhostSub = sub;
        picture.GhostShift = new Vector2(velocity.X, velocity.Y) * (time * 100f);
        picture.GhostTime = time;
        return count;
    }

    /// <summary>
    /// The handheld line of fire (<see cref="HandShot"/>) where the fire-control path does not cover it: inside a
    /// submarine or with an instant-ray weapon. Cast as the game's rounds fly (<see cref="RoundCast"/>), every tick: the
    /// walls standing in the submarine, out through a breach to what is beyond, terrain and limbs; it ends on the first
    /// thing met. Part of the smart vision's visor: without it the HUD keeps the plain faint line along the barrel.
    /// </summary>
    private void BuildHandShot(Character me, double now)
    {
        hand.Count = 0;
        if (!hasWeapon || weapon.Kind != WeaponKind.Handheld || !weapon.ShotKnown || context.FireControl.Active
            || context.Settings.Current.Camera.Sight != SightMode.NightVision)
        {
            return;
        }
        ShotModel model = weapon.Shot.Hitscan ? weapon.Shot with { HitscanRange = MathF.Min(weapon.Shot.HitscanRange, HandRayMetres) } : weapon.Shot;
        float horizon = weapon.ReachSeconds > 0f ? MathF.Min(weapon.ReachSeconds, HandHorizonSeconds) : HandHorizonSeconds;
        int count = FlightPath.Sample(model, weapon.Launcher, weapon.BarrelAngle, weapon.SubmergedFraction, horizon, HandTicksPerPoint, handBuffer,
            medium: medium.At);
        if (count < 2)
        {
            return;
        }
        Vector2 offset = weapon.Frame?.SimPosition ?? Vector2.Zero;
        // A barrel pushed through a door or wall fires from behind the shoulder into it (LaunchBehindWall): no laser then.
        if (LaunchBehindWall(me, new Vector2(handBuffer[0].X, handBuffer[0].Y) - offset) is not null)
        {
            return;
        }
        PathEnd end = PathEnd.Horizon;
        handShooter = me;
        Predicate<Fixture> meets = handMeets ??= fixture => !IsCharacter(fixture.Body.UserData, handShooter!) && !IgnoredByRounds(fixture.Body.UserData);
        for (int i = 1; i < count; i++)
        {
            Vector2 a = new(handBuffer[i - 1].X, handBuffer[i - 1].Y), b = new(handBuffer[i].X, handBuffer[i].Y);
            // A muzzle pressed into a wall is blocked by it, as the game's ray tests its start point too (Projectile.DoRayCast).
            Body? hit = RoundCast(a, b, meets, weapon.Frame, null, null, allowInside: i == 1, out Vector2 at, out _);
            if (hit is null)
            {
                continue;
            }
            handBuffer[i] = new NumVector2(at.X, at.Y);
            count = i + 1;
            // A hand-held round does not breach a hull: the own submarine's walls are walls here, not the turrets' warning.
            PathEnd met = Classify(me, hit, now);
            end = met == PathEnd.OwnSubmarine ? PathEnd.Submarine : met;
            break;
        }
        for (int i = 0; i < count; i++)
        {
            hand.Points[i] = new Vector2(handBuffer[i].X * 100f, handBuffer[i].Y * 100f);
        }
        hand.Count = count;
        hand.End = end;
        hand.Curved = !weapon.Shot.Hitscan;
        hand.BlastRadius = end != PathEnd.Horizon ? weapon.BlastRadius * 100f : 0f;
        hand.Danger = hand.BlastRadius > 0f && Vector2.Distance(me.WorldPosition, hand.Points[count - 1]) <= hand.BlastRadius;
    }
}
