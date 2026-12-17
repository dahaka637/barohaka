using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;

namespace Barohaka.World.Weapon;

/// <summary>
/// Round definitions read once each, and the round an empty-handed turret or a held weapon's magazine will make next. Owned by the aim module and
/// cleared every round (content packages can change between rounds).
/// </summary>
internal sealed class RoundDefinitions
{
    private readonly Dictionary<Identifier, RoundTemplate?> rounds = new();
    private readonly Dictionary<Identifier, (Identifier OnUse, Identifier Made)> madeByBox = new();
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
            float life = fragment.DeactivationTime > 0f ? fragment.DeactivationTime : WeaponReader.HorizonSeconds;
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
            if (box.Condition > 0f && Template(Makes(box).Made) is { } template)
            {
                return template;
            }
        }
        return null;
    }

    /// <summary>
    /// The round a held weapon's magazine makes as the weapon fires (an assault rifle's, an SMG's: its on-use
    /// <c>SpawnItem</c>), for a weapon holding no round: the first magazine the game would still use (charge left, as
    /// <c>Item.Use</c> asks), in the order <c>RangedWeapon.FindProjectile</c> searches. A magazine that only holds
    /// rounds makes none: empty, the weapon is empty.
    /// </summary>
    public RoundTemplate? FromMagazine(Item weapon)
    {
        foreach (ItemContainer container in weapon.GetComponents<ItemContainer>())
        {
            foreach (Item magazine in container.Inventory.AllItems)
            {
                if ((magazine.Condition > 0f || magazine.AllowUseWhenBroken) && Template(Makes(magazine).OnUse) is { } template)
                {
                    return template;
                }
            }
        }
        return null;
    }

    private RoundTemplate? Template(Identifier round) =>
        !round.IsEmpty && ItemPrefab.Prefabs.TryGet(round, out ItemPrefab? prefab) && prefab is not null ? Of(prefab) : null;

    /// <summary>
    /// The round a box or magazine makes: <c>OnUse</c>, the first <c>SpawnItem</c> of its container's on-use effects (made
    /// each time it is used), or empty; <c>Made</c>, that round, or for a turret's box without one the first item it may
    /// contain, in a fixed order.
    /// </summary>
    private (Identifier OnUse, Identifier Made) Makes(Item box)
    {
        if (madeByBox.TryGetValue(box.Prefab.Identifier, out var made))
        {
            return made;
        }
        Identifier onUse = Identifier.Empty;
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
                        onUse = names.Split(',')[0].Trim().ToIdentifier();
                        break;
                    }
                }
                if (!onUse.IsEmpty)
                {
                    break;
                }
            }
        }
        Identifier fallback = onUse;
        if (onUse.IsEmpty && box.GetComponent<ItemContainer>() is { } boxContainer)
        {
            fallback = boxContainer.ContainableItemIdentifiers.OrderBy(id => id.Value, StringComparer.Ordinal).FirstOrDefault();
        }
        made = (onUse, fallback);
        madeByBox[box.Prefab.Identifier] = made;
        return made;
    }
}
