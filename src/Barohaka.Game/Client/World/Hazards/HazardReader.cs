using Barohaka.Client.Platform.Bindings;
using Barohaka.Core.World;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.World.Hazards;

/// <summary>An environmental zone: its kind, reach, push (currents, vents, webs) and whether it acts now. World display units.</summary>
internal readonly record struct HazardZone(Vector2 Position, float Radius, bool Damaging, Vector2 Force, bool Active, HazardKind Kind);

/// <summary>
/// A web as the game draws it: hanging from <see cref="Top"/> down to <see cref="Bottom"/> (world display units), its
/// strands spread <see cref="HalfWidth"/> to each side; <see cref="Active"/> while it holds something.
/// </summary>
internal readonly record struct WebMark(Vector2 Top, Vector2 Bottom, float HalfWidth, bool Active);

/// <summary>
/// The level's zones (currents, webs, vents, spores, gas), shared by the vision and the map: the relevant triggers are
/// found once per level (walking every level object takes a few milliseconds), and their state is listed ten times a
/// second at most, all of them (a level has a few hundred at most; each reader keeps to its own view). A current has one
/// trigger for submarines and one for characters at the same place: one zone.
/// </summary>
internal sealed class HazardReader
{
    private const double Interval = 0.1;

    private readonly List<HazardZone> zones = [];
    private readonly List<WebMark> webs = [];
    private readonly List<(LevelTrigger Trigger, bool Damaging, HazardKind Kind, LevelObject Owner)> triggers = [];
    private Level? triggersFor;
    private double readAt = double.NegativeInfinity;

    public IReadOnlyList<HazardZone> Zones => zones;

    public IReadOnlyList<WebMark> Webs => webs;

    /// <summary>The zones as they act now.</summary>
    public void Refresh(double now)
    {
        if (now - readAt < Interval && triggersFor == Level.Loaded)
        {
            return;
        }
        readAt = now;
        zones.Clear();
        webs.Clear();
        if (Level.Loaded is not { LevelObjectManager: { } objects } level)
        {
            triggers.Clear();
            triggersFor = null;
            return;
        }
        if (triggersFor != level)
        {
            triggersFor = level;
            Find(objects);
        }
        foreach (var (trigger, damaging, kind, owner) in triggers)
        {
            zones.Add(new HazardZone(trigger.WorldPosition, trigger.ColliderRadius, damaging, trigger.Force, trigger.IsTriggered, kind));
            if (kind == HazardKind.Web)
            {
                webs.Add(WebOf(owner, trigger));
            }
        }
    }

    /// <summary>The harmful zone (not a current) <paramref name="at"/> stands in, if any.</summary>
    public HazardKind? Inside(Vector2 at)
    {
        foreach (HazardZone zone in zones)
        {
            if (zone.Damaging && zone.Kind != HazardKind.Current && Vector2.DistanceSquared(zone.Position, at) <= zone.Radius * zone.Radius)
            {
                return zone.Kind;
            }
        }
        return null;
    }

    public void Clear()
    {
        zones.Clear();
        webs.Clear();
        triggers.Clear();
        triggersFor = null;
    }

    /// <summary>
    /// Where a web hangs, from its sprite as the game draws it (LevelObjectManager: the sprite's origin at the object's
    /// position, its scale and rotation); a web without a sprite hangs from its trigger's top down through it.
    /// </summary>
    private static WebMark WebOf(LevelObject owner, LevelTrigger trigger)
    {
        Sprite? sprite = owner.Prefab.DeformableSprite?.Sprite ?? (owner.Prefab.Sprites.Count > 0 ? owner.Prefab.Sprites[0] : null);
        float scale = owner.Scale;
        if (sprite is null || scale <= 0f)
        {
            float r = trigger.ColliderRadius;
            return new WebMark(trigger.WorldPosition + new Vector2(0f, r), trigger.WorldPosition - new Vector2(0f, r), r * 0.6f, trigger.IsTriggered);
        }
        // Sprite space: x right, y down from the origin; world: y up. The rotation turns the picture clockwise.
        Vector2 origin = sprite.Origin, size = sprite.size;
        float sin = MathF.Sin(owner.Rotation), cos = MathF.Cos(owner.Rotation);
        var position = new Vector2(owner.Position.X, owner.Position.Y);
        float middle = (size.X / 2f - origin.X) * scale;
        Vector2 top = position + Turn(new Vector2(middle, origin.Y * scale), sin, cos);
        Vector2 bottom = position + Turn(new Vector2(middle, -(size.Y - origin.Y) * scale), sin, cos);
        return new WebMark(top, bottom, size.X / 2f * scale, trigger.IsTriggered);
    }

    private static Vector2 Turn(Vector2 v, float sin, float cos) => new(v.X * cos + v.Y * sin, -v.X * sin + v.Y * cos);

    private void Find(LevelObjectManager objects)
    {
        triggers.Clear();
        foreach (LevelObject levelObject in objects.GetAllObjects())
        {
            if (levelObject.Triggers is null)
            {
                continue;
            }
            foreach (LevelTrigger trigger in levelObject.Triggers)
            {
                bool damaging = (LevelBindings.TriggerAttacks?.Invoke(trigger).Count ?? 0) > 0 || trigger.StatusEffects.Any();
                bool infects = !trigger.InfectIdentifier.IsEmpty;
                HazardKind kind = HazardRules.KindOf(levelObject.Prefab.Identifier.Value, damaging, infects);
                if ((damaging || infects || trigger.Force.LengthSquared() > 1e-4f) && !Repeats(levelObject, trigger, kind))
                {
                    triggers.Add((trigger, damaging || infects, kind, levelObject));
                }
            }
        }
    }

    private bool Repeats(LevelObject owner, LevelTrigger trigger, HazardKind kind)
    {
        foreach (var (other, _, otherKind, otherOwner) in triggers)
        {
            if (otherOwner == owner && otherKind == kind && Vector2.DistanceSquared(other.WorldPosition, trigger.WorldPosition) < 1f)
            {
                return true;
            }
        }
        return false;
    }
}
