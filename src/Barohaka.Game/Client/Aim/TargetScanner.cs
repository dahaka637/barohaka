using Barotrauma;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Aim;

/// <summary>
/// Discovers hostile contacts a few times per second and refreshes their kinematics every tick on demand. Discovery walks
/// the game's lists; refreshing reads a handful of properties, so per-tick work stays proportional to the targets in use.
/// </summary>
internal sealed class TargetScanner
{
    /// <summary>Discovery interval, seconds.</summary>
    public const double ScanInterval = 0.25;

    /// <summary>Targets unseen for this long are forgotten, seconds.</summary>
    public const double ForgetAfter = 0.75;

    /// <summary>Contacts farther than this are ignored, sim units (metres).</summary>
    public const float MaxRange = 600f;

    /// <summary>Range considered for handheld weapons, sim units (metres).</summary>
    public const float HandheldRange = 80f;

    /// <summary>Who counts as a target (the settings' choice), set by the aim every tick.</summary>
    public Barohaka.Core.Settings.TargetFilter Filter { get; set; }

    private bool Accepts(Relation relation) => relation == Relation.Hostile
        || relation == Relation.Neutral && Filter != Barohaka.Core.Settings.TargetFilter.Hostile
        || relation == Relation.Friendly && Filter == Barohaka.Core.Settings.TargetFilter.All;

    /// <summary>Smallest hit radius for a creature, sim units (keeps tiny fish shootable on paper).</summary>
    public const float MinHitRadius = 0.25f;

    /// <summary>Time constant of the weak part's offset smoothing, seconds (a swim stroke lasts about half a second).</summary>
    public const float WeakOffsetSmoothing = 0.15f;

    private readonly Dictionary<int, Target> targets = new();
    private readonly List<Target> list = [];
    private readonly List<int> forget = [];
    private readonly Hostility hostility;
    private readonly Predicate<Character> throughBreach;
    private double nextScan;

    /// <param name="hostility">Who is hostile.</param>
    /// <param name="throughBreach">Whether a round from the handheld weapon reaches someone in another physics space (see <see cref="DiscoverForHandheld"/>).</param>
    public TargetScanner(Hostility hostility, Predicate<Character> throughBreach)
    {
        this.hostility = hostility;
        this.throughBreach = throughBreach;
    }

    public IReadOnlyList<Target> Targets => list;

    public bool TryGet(int id, out Target target) => targets.TryGetValue(id, out target!);

    public void Clear()
    {
        targets.Clear();
        list.Clear();
        nextScan = 0;
    }

    /// <summary>Discovers contacts when due; always forgets stale ones.</summary>
    public void Update(Character me, WeaponSnapshot weapon, double now)
    {
        if (now >= nextScan)
        {
            nextScan = now + ScanInterval;
            Discover(me, weapon, now);
        }
        forget.Clear();
        foreach (Target target in list)
        {
            // Dead, or down in the critical stage (vitality at or below zero): no longer a target, dropped at once (the
            // aimlock lets it go). Someone knocked out by anything else (a concussion, a shock, a drug) stays a target.
            if (now - target.LastSeen > ForgetAfter || target.Entity.Removed || target.Entity is Character { IsDead: true } or Character { Vitality: <= 0f })
            {
                forget.Add(target.Id);
            }
        }
        foreach (int id in forget)
        {
            list.Remove(targets[id]);
            targets.Remove(id);
        }
    }

    private void Discover(Character me, WeaponSnapshot weapon, double now)
    {
        if (weapon.Kind == WeaponKind.Handheld)
        {
            DiscoverForHandheld(me, weapon, now);
            return;
        }
        Submarine? own = weapon.Item.Submarine;
        Vector2 origin = weapon.PivotDisplay;
        float maxRangeDisplay = MaxRange * 100f;

        foreach (Submarine sub in Submarine.Loaded)
        {
            if (sub == own || own is not null && own.DockedTo.Contains(sub) || sub.PhysicsBody is null
                || Vector2.DistanceSquared(sub.WorldPosition, origin) > maxRangeDisplay * maxRangeDisplay
                || !Accepts(hostility.Of(me, sub, now)))
            {
                continue;
            }
            Touch(sub.ID, TargetKind.Submarine, sub, now);
        }

        foreach (Character character in Character.CharacterList)
        {
            // Only free-swimming characters: anyone inside a hull is behind that hull (its submarine is the target).
            if (character.IsDead || character.Vitality <= 0f || !character.Enabled || character == me || character.Removed || character.Submarine is not null
                || Vector2.DistanceSquared(character.WorldPosition, origin) > maxRangeDisplay * maxRangeDisplay
                || !Accepts(hostility.Of(me, character)))
            {
                continue;
            }
            Touch(character.ID, character.IsHuman ? TargetKind.Human : TargetKind.Creature, character, now);
        }
    }

    /// <summary>
    /// A handheld weapon shoots characters in its own physics space (the same submarine, or open water), and those in
    /// another (outside the submarine, or inside one from outside) while a round reaches them through a breach or an open
    /// hatch: behind a whole hull they are no target.
    /// </summary>
    private void DiscoverForHandheld(Character me, WeaponSnapshot weapon, double now)
    {
        float range = HandheldRange * 100f;
        foreach (Character character in Character.CharacterList)
        {
            if (character.IsDead || character.Vitality <= 0f || !character.Enabled || character == me || character.Removed
                || Vector2.DistanceSquared(character.WorldPosition, weapon.PivotDisplay) > range * range
                || !Accepts(hostility.Of(me, character))
                || character.Submarine != weapon.Frame && !throughBreach(character))
            {
                continue;
            }
            Touch(character.ID, character.IsHuman ? TargetKind.Human : TargetKind.Creature, character, now);
        }
        if (weapon.Frame is not null)
        {
            return;
        }
        // In open water a handheld launcher (RPG, anti-materiel rifle) is aimed at submarines too, as the predecessor's optics.
        float subRange = MaxRange * 100f;
        foreach (Submarine sub in Submarine.Loaded)
        {
            if (sub.PhysicsBody is null || Vector2.DistanceSquared(sub.WorldPosition, weapon.PivotDisplay) > subRange * subRange
                || !Accepts(hostility.Of(me, sub, now)))
            {
                continue;
            }
            Touch(sub.ID, TargetKind.Submarine, sub, now);
        }
    }

    private void Touch(int id, TargetKind kind, Entity entity, double now)
    {
        if (!targets.TryGetValue(id, out Target? target) || target.Entity != entity)
        {
            if (target is not null)
            {
                list.Remove(target);
            }
            target = new Target(id, kind, entity);
            targets[id] = target;
            list.Add(target);
        }
        target.LastSeen = now;
    }

    /// <summary>
    /// Reads the target's current aim point, velocity and bounds. Velocity (and so the estimated acceleration) is taken
    /// relative to <paramref name="frameVelocity"/>, the physics space the round flies in (zero for turrets).
    /// Returns false when the target is gone or dead.
    /// </summary>
    public static bool Refresh(Target target, Vector2 origin, double now, Vector2 frameVelocity)
    {
        switch (target.Entity)
        {
            case Submarine sub when !sub.Removed && sub.PhysicsBody is not null:
            {
                Rectangle borders = sub.Borders;
                Vector2 min = sub.WorldPosition + new Vector2(borders.X, borders.Y - borders.Height);
                Vector2 max = min + new Vector2(borders.Width, borders.Height);
                Vector2 center = (min + max) / 2f;
                Vector2 velocity = sub.PhysicsBody.LinearVelocity;
                Set(target, center, velocity - frameVelocity, min, max, MathF.Min(borders.Width, borders.Height) / 200f, origin, now);
                return true;
            }
            case Character character when !character.Removed && !character.IsDead && character.Vitality > 0f && character.Enabled:
            {
                Limb? main = character.AnimController.MainLimb;
                if (main is null || main.Removed)
                {
                    return false;
                }
                Vector2 min = new(float.MaxValue), max = new(float.MinValue);
                foreach (Limb limb in character.AnimController.Limbs)
                {
                    if (limb.IsSevered || limb.Removed)
                    {
                        continue;
                    }
                    Vector2 position = limb.WorldPosition;
                    float extent = limb.body?.GetMaxExtent() * 100f ?? 20f;
                    min = Vector2.Min(min, position - new Vector2(extent));
                    max = Vector2.Max(max, position + new Vector2(extent));
                }
                Vector2 velocity = main.LinearVelocity + (character.Submarine?.PhysicsBody?.LinearVelocity ?? Vector2.Zero);
                float radius = MathF.Max((max - min).Length() / 400f, MinHitRadius);
                // The weak part moves with the body: the body's position and velocity plus the part's offset, smoothed so the
                // swimming animation's wiggle does not shake the lead (the body's own motion is not delayed).
                Limb[] limbs = character.AnimController.Limbs;
                Vector2 aimPoint = main.WorldPosition;
                if (target.WeakLimb >= 0 && target.WeakLimb < limbs.Length && limbs[target.WeakLimb] is { Removed: false, IsSevered: false } weak)
                {
                    Vector2 offset = weak.WorldPosition + target.WeakShift - main.WorldPosition;
                    Vector2 was = target.WeakOffset;
                    float blend = target.WeakOffsetLimb == target.WeakLimb ? 1f - MathF.Exp(-(float)(now - target.WeakOffsetAt) / WeakOffsetSmoothing) : 1f;
                    target.WeakOffset += (offset - target.WeakOffset) * Math.Clamp(blend, 0f, 1f);
                    if (target.GlideNext)
                    {
                        // A hand weapon's move to a better point, the way there in sight: the point steps at once, the aim
                        // covers the step from where it was, riding with the body.
                        target.GlideNext = false;
                        Vector2 step = target.WeakOffset - was;
                        target.Glide.Begin(new NumVector2(step.X, step.Y), now);
                    }
                    target.WeakOffsetLimb = target.WeakLimb;
                    target.WeakOffsetAt = now;
                    NumVector2 left = target.Glide.Remaining(now);
                    aimPoint += target.WeakOffset - new Vector2(left.X, left.Y);
                }
                else
                {
                    target.WeakOffsetLimb = -1;
                    target.Glide.Stop();
                    target.GlideNext = false;
                }
                Set(target, aimPoint, velocity - frameVelocity, min, max, radius, origin, now);
                return true;
            }
            default:
                return false;
        }
    }

    private static void Set(Target target, Vector2 positionDisplay, Vector2 velocitySim, Vector2 min, Vector2 max, float radius, Vector2 origin, double now)
    {
        target.Position = new NumVector2(positionDisplay.X / 100f, positionDisplay.Y / 100f);
        target.Velocity = new NumVector2(velocitySim.X, velocitySim.Y);
        target.Motion.Observe(target.Velocity, now);
        target.BoundsMin = min;
        target.BoundsMax = max;
        target.HitRadius = radius;
        target.Distance = Vector2.Distance(positionDisplay, origin) / 100f;
    }
}
