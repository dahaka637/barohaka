using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;

namespace Barohaka.World.Weapon;

/// <summary>
/// What a round is, for the flight model and the weak-point probe: read from a projectile that exists, or from the item
/// definition when it does not exist yet (<see cref="RoundDefinitions"/>). Ammunition boxes (coilgun, pulse laser) create
/// their round only when the trigger is pulled, so before a fresh box's first shot — and between every pulse laser shot —
/// there is no projectile to read; nor in a held weapon's magazine between the shots of a burst in a multiplayer client
/// (<see cref="RoundDefinitions.FromMagazine"/>). The definition gives the same numbers, read with the same attribute names and defaults
/// the game uses (<c>Projectile</c>'s serialized properties, <c>Item</c>'s and <c>PhysicsBody</c>'s body reading,
/// <c>Rope</c>, and the game's own <c>Attack</c> constructor). The scenario compares both sources.
/// </summary>
internal readonly record struct RoundTemplate(
    Identifier Prefab,
    float LaunchImpulse,
    float Density,
    float GravityScale,
    float LinearDamping,
    bool Hitscan,
    float HitscanRangeDisplay,
    float SpreadDegrees,
    float DeactivationTime,
    float RopePullForce,
    float RopeLengthDisplay,
    float Mass,
    bool Dynamic,
    Attack? Attack)
{
    /// <summary>The round as it exists; null without a physics body.</summary>
    /// <param name="round">The loaded projectile.</param>
    /// <param name="fuse">Its definition's <see cref="FuseOf"/>, folded into the deactivation time.</param>
    public static RoundTemplate? Of(Projectile round, float fuse = 0f)
    {
        if (round.Item.body is not { } body)
        {
            return null;
        }
        Rope? rope = round.Item.GetComponent<Rope>();
        return new RoundTemplate(round.Item.Prefab.Identifier, round.LaunchImpulse, body.Density, body.FarseerBody.GravityScale,
            body.FarseerBody.LinearDamping, round.Hitscan, round.HitScanMaxRange, round.Spread, Sooner(round.DeactivationTime, fuse),
            rope?.ProjectilePullForce ?? 0f, rope?.MaxLength ?? 0f, body.Mass, body.BodyType == BodyType.Dynamic, round.Attack);
    }

    /// <summary>The round an item definition describes; null when it is no projectile. Not cached: see <see cref="RoundDefinitions"/>.</summary>
    public static RoundTemplate? Read(ItemPrefab prefab)
    {
        ContentXElement config = prefab.ConfigElement;
        if (config?.GetChildElement("Projectile") is not { } projectile || config.GetChildElement("Body") is not { } body)
        {
            return null;
        }
        float scale = prefab.Scale;
        float radius = ConvertUnits.ToSimUnits(body.GetAttributeFloat("radius", 0f)) * scale;
        float width = ConvertUnits.ToSimUnits(body.GetAttributeFloat("width", 0f)) * scale;
        float height = ConvertUnits.ToSimUnits(body.GetAttributeFloat("height", 0f)) * scale;
        // Item: a density range is drawn per item; its middle stands for every item of the definition.
        float density = body.GetAttributeFloat("density", 10f);
        float minDensity = body.GetAttributeFloat("mindensity", density), maxDensity = body.GetAttributeFloat("maxdensity", density);
        density = MathF.Max(minDensity < maxDensity ? (minDensity + maxDensity) / 2f : density, 0.01f);
        // Area of the fixtures Farseer builds (PhysicsBody.DefineBodyShape): a circle; a capsule as a 2r-wide rectangle along
        // its length plus two whole end circles; or a rectangle.
        float area = width <= 0f && height <= 0f && radius > 0f ? MathF.PI * radius * radius
            : radius > 0f ? (width > height ? width : height) * 2f * radius + 2f * MathF.PI * radius * radius
            : width * height;
        // PhysicsBody parses the body type case-sensitively; an unknown name falls back to Static.
        bool dynamic = Enum.TryParse(body.GetAttributeString("bodytype", "Dynamic"), out BodyType bodyType) && bodyType == BodyType.Dynamic;
        ContentXElement? rope = config.GetChildElement("Rope");
        ContentXElement? attack = projectile.GetChildElement("Attack");
        return new RoundTemplate(
            prefab.Identifier,
            projectile.GetAttributeFloat("launchimpulse", 10f),
            density,
            body.GetAttributeFloat("gravityscale", 1f),
            body.GetAttributeFloat("lineardamping", 0.1f),
            projectile.GetAttributeBool("hitscan", false),
            projectile.GetAttributeFloat("hitscanmaxrange", 50000f),
            projectile.GetAttributeFloat("spread", 0f),
            Sooner(projectile.GetAttributeFloat("deactivationtime", 0f), FuseOf(prefab)),
            rope?.GetAttributeFloat("projectilepullforce", 0f) ?? 0f,
            rope?.GetAttributeFloat("maxlength", 1000f) ?? 0f,
            density * area,
            dynamic,
            attack is null ? null : new Attack(attack, prefab.Identifier.Value));
    }

    /// <summary>
    /// When a status effect of the round breaks or removes it after launch, seconds; 0 without one. The flak bolt: OnActive,
    /// Condition −100 after 0.25 s — it bursts into shrapnel there whatever it meets, so it reaches no farther. Its
    /// shrapnel: OnNotContained, Remove after 1.8 s.
    /// </summary>
    public static float FuseOf(ItemPrefab prefab)
    {
        if (prefab.ConfigElement?.GetChildElement("Projectile") is not { } projectile)
        {
            return 0f;
        }
        float fuse = 0f;
        foreach (ContentXElement effect in projectile.Elements())
        {
            string type = effect.GetAttributeString("type", "");
            if (!effect.Name.LocalName.Equals("StatusEffect", StringComparison.OrdinalIgnoreCase)
                || !type.Equals("OnActive", StringComparison.OrdinalIgnoreCase) && !type.Equals("OnNotContained", StringComparison.OrdinalIgnoreCase)
                || !effect.GetAttributeString("target", "").Contains("This", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            float delay = effect.GetAttributeFloat("delay", 0f);
            bool removes = false;
            foreach (ContentXElement child in effect.Elements())
            {
                removes |= child.Name.LocalName.Equals("Remove", StringComparison.OrdinalIgnoreCase)
                    || child.Name.LocalName.Equals("RemoveItem", StringComparison.OrdinalIgnoreCase);
            }
            if (delay > 0f && (removes || effect.GetAttributeFloat("condition", 0f) <= -prefab.Health))
            {
                fuse = Sooner(fuse, delay);
            }
        }
        return fuse;
    }

    /// <summary>
    /// The reach of the explosions a round sets off where it strikes (<c>OnImpact</c> effects), display units: the largest
    /// one that does harm (damage, afflictions), and the largest of all (an EMP too) for the own submarine's safety.
    /// (0, 0) for a round that does not explode.
    /// </summary>
    public static (float Blast, float Danger) BlastOf(ItemPrefab prefab)
    {
        float blast = 0f, danger = 0f;
        if (prefab.ConfigElement is not { } config)
        {
            return (0f, 0f);
        }
        foreach (ContentXElement effect in config.Descendants())
        {
            if (!effect.Name.LocalName.Equals("StatusEffect", StringComparison.OrdinalIgnoreCase)
                || !effect.GetAttributeString("type", "").Equals("OnImpact", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            foreach (ContentXElement explosion in effect.Elements())
            {
                if (!explosion.Name.LocalName.Equals("Explosion", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                float range = explosion.GetAttributeFloat("range", 0f);
                danger = MathF.Max(danger, range);
                bool harms = explosion.GetAttributeFloat("structuredamage", 0f) > 0f || explosion.GetAttributeFloat("damage", 0f) > 0f;
                foreach (ContentXElement child in explosion.Elements())
                {
                    harms |= child.Name.LocalName.Equals("Affliction", StringComparison.OrdinalIgnoreCase);
                }
                if (harms)
                {
                    blast = MathF.Max(blast, range);
                }
            }
        }
        return (blast, danger);
    }

    /// <summary>The item a round throws when it breaks (the flak bolt's shrapnel), or empty.</summary>
    public static Identifier FragmentOf(ItemPrefab prefab)
    {
        if (prefab.ConfigElement?.GetChildElement("Projectile") is not { } projectile)
        {
            return Identifier.Empty;
        }
        foreach (ContentXElement effect in projectile.Elements())
        {
            if (!effect.Name.LocalName.Equals("StatusEffect", StringComparison.OrdinalIgnoreCase)
                || !effect.GetAttributeString("type", "").Equals("OnBroken", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            foreach (ContentXElement child in effect.Elements())
            {
                if (child.Name.LocalName.Equals("SpawnItem", StringComparison.OrdinalIgnoreCase)
                    && child.GetAttributeIdentifier("identifier", Identifier.Empty) is { IsEmpty: false } fragment)
                {
                    return fragment;
                }
            }
        }
        return Identifier.Empty;
    }

    /// <summary>The sooner of two times where 0 means "none".</summary>
    private static float Sooner(float a, float b) => a <= 0f ? b : b <= 0f ? a : MathF.Min(a, b);
}
