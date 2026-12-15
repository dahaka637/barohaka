using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;

namespace Barohaka.Aim;

/// <summary>
/// What a round is, for the flight model and the weak-point probe: read from a projectile that exists, or from the item
/// definition when it does not exist yet (<see cref="RoundDefinitions"/>). Ammunition boxes (coilgun, pulse laser) create
/// their round only when the trigger is pulled, so before a fresh box's first shot — and between every pulse laser shot —
/// there is no projectile to read; the definition gives the same numbers, read with the same attribute names and defaults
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

/// <summary>
/// Round definitions read once each, and the round an empty-handed turret will make next. Owned by the aim module and
/// cleared every round (content packages can change between rounds).
/// </summary>
internal sealed class RoundDefinitions
{
    private readonly Dictionary<Identifier, RoundTemplate?> rounds = new();
    private readonly Dictionary<Identifier, Identifier> madeByBox = new();
    private readonly Dictionary<Identifier, float> fuses = new();
    private readonly Dictionary<Identifier, float> burstReach = new();
    private readonly Dictionary<Identifier, (float Blast, float Danger)> blasts = new();

    /// <summary>The round's <see cref="RoundTemplate.BlastOf"/>, sim units, read once.</summary>
    public (float Blast, float Danger) Blast(Identifier round)
    {
        if (!blasts.TryGetValue(round, out var blast))
        {
            blast = ItemPrefab.Prefabs.TryGet(round, out ItemPrefab? prefab) && prefab is not null ? RoundTemplate.BlastOf(prefab) : (0f, 0f);
            blast = (blast.Blast / 100f, blast.Danger / 100f);
            blasts[round] = blast;
        }
        return blast;
    }
    private Turret? pendingTurret;
    private double pendingAt = double.NegativeInfinity;
    private RoundTemplate? pending;

    /// <summary>The round <paramref name="prefab"/> describes, read once.</summary>
    public RoundTemplate? Of(ItemPrefab prefab)
    {
        if (!rounds.TryGetValue(prefab.Identifier, out RoundTemplate? template))
        {
            template = RoundTemplate.Read(prefab);
            rounds[prefab.Identifier] = template;
        }
        return template;
    }

    /// <summary>The definition's <see cref="RoundTemplate.FuseOf"/>, read once.</summary>
    public float Fuse(ItemPrefab prefab)
    {
        if (!fuses.TryGetValue(prefab.Identifier, out float fuse))
        {
            fuse = RoundTemplate.FuseOf(prefab);
            fuses[prefab.Identifier] = fuse;
        }
        return fuse;
    }

    /// <summary>
    /// How far a fused round's fragments fly past its burst point, sim units, read once; 0 for a round without a fuse or
    /// fragments. Their reach in a straight line over their own life (docs/03 §2).
    /// </summary>
    public float BurstReach(Identifier round)
    {
        if (burstReach.TryGetValue(round, out float reach))
        {
            return reach;
        }
        reach = 0f;
        if (ItemPrefab.Prefabs.TryGet(round, out ItemPrefab? prefab) && prefab is not null && Fuse(prefab) > 0f
            && RoundTemplate.FragmentOf(prefab) is { IsEmpty: false } fragmentId
            && ItemPrefab.Prefabs.TryGet(fragmentId, out ItemPrefab? fragmentPrefab) && fragmentPrefab is not null
            && Of(fragmentPrefab) is { Hitscan: false } fragment)
        {
            var model = new Barohaka.Core.Ballistics.ShotModel(fragment.LaunchImpulse, Density: fragment.Density, GravityScale: fragment.GravityScale,
                InheritsCarrierVelocity: false, LinearDamping: fragment.LinearDamping);
            float life = fragment.DeactivationTime > 0f ? fragment.DeactivationTime : WeaponProbe.HorizonSeconds;
            if (model.IsValid)
            {
                reach = Barohaka.Core.Ballistics.StraightFlight.Reach(model.EffectiveLaunchSpeed, model, life);
            }
        }
        burstReach[round] = reach;
        return reach;
    }

    public void Clear()
    {
        rounds.Clear();
        fuses.Clear();
        burstReach.Clear();
        blasts.Clear();
        madeByBox.Clear();
        pendingTurret = null;
        pending = null;
    }

    /// <summary>The next round of a turret with none loaded, looked up four times a second (it changes only on reload).</summary>
    public RoundTemplate? Pending(Turret turret, double now)
    {
        if (turret != pendingTurret || now - pendingAt > 0.25)
        {
            pendingTurret = turret;
            pendingAt = now;
            pending = FindPending(turret);
        }
        return pending;
    }

    /// <summary>
    /// Where the turret takes its rounds from, in its order (its own container, then the linked loaders, as
    /// <c>Turret.GetLoadedProjectiles</c> searches): the first ammunition box with charge left in a working container.
    /// </summary>
    private RoundTemplate? FindPending(Turret turret)
    {
        if (FromContainer(turret.Item) is { } own)
        {
            return own;
        }
        foreach (Item loader in turret.GetLinkedLoaders())
        {
            if (FromContainer(loader) is { } loaded)
            {
                return loaded;
            }
        }
        return null;
    }

    private RoundTemplate? FromContainer(Item container)
    {
        // TryLaunch skips a broken loader; so does the lead.
        if (container.Condition <= 0f || container.GetComponent<ItemContainer>() is not { } holder)
        {
            return null;
        }
        foreach (Item box in holder.Inventory.AllItems)
        {
            if (box.Condition > 0f && MadeBy(box) is { IsEmpty: false } identifier
                && ItemPrefab.Prefabs.TryGet(identifier, out ItemPrefab? prefab) && prefab is not null && Of(prefab) is { } template)
            {
                return template;
            }
        }
        return null;
    }

    /// <summary>
    /// The round a box makes when used: the first <c>SpawnItem</c> of its container's on-use effects; boxes without one
    /// fall back to the first item they may contain, in a fixed order.
    /// </summary>
    private Identifier MadeBy(Item box)
    {
        if (madeByBox.TryGetValue(box.Prefab.Identifier, out Identifier made))
        {
            return made;
        }
        made = Identifier.Empty;
        ContentXElement? container = box.Prefab.ConfigElement?.GetChildElement("ItemContainer");
        if (container is not null)
        {
            foreach (ContentXElement effect in container.Elements())
            {
                if (!effect.Name.ToString().Equals("StatusEffect", StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(effect.GetAttributeString("type", ""), "OnUse", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                foreach (ContentXElement spawn in effect.Elements())
                {
                    if (spawn.Name.ToString().Equals("SpawnItem", StringComparison.OrdinalIgnoreCase)
                        && (spawn.GetAttributeString("identifiers", null) ?? spawn.GetAttributeString("identifier", null)) is { Length: > 0 } names)
                    {
                        made = names.Split(',')[0].Trim().ToIdentifier();
                        break;
                    }
                }
                if (!made.IsEmpty)
                {
                    break;
                }
            }
        }
        if (made.IsEmpty && box.GetComponent<ItemContainer>() is { } boxContainer)
        {
            made = boxContainer.ContainableItemIdentifiers.OrderBy(id => id.Value, StringComparer.Ordinal).FirstOrDefault();
        }
        madeByBox[box.Prefab.Identifier] = made;
        return made;
    }
}
