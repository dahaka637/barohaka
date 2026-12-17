using Barohaka.Client.Platform.Bindings;
using Barohaka.Core.Combat;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.World;

/// <summary>A fused explosive's fuse: the component whose activity burns the item, how fast, and how far its burst reaches (display units).</summary>
internal sealed record Fuse(float Rate, string Component, float Reach);

/// <summary>An armed explosive near the player: its fuse and its burst's reach (quality and thrower counted).</summary>
internal readonly record struct Armed(Item Item, Fuse Fuse, float Reach);

/// <summary>
/// Fused explosives (hand grenades): each item kind's fuse read once from its definition, and the armed ones near the
/// player (thrown, lying, rolling, or held with the pin pulled, by anyone), ten times a second; the items of a fused
/// kind are taken from the whole level once a second, and only those walked meanwhile. Cleared every round.
/// </summary>
internal sealed class Explosives
{
    /// <summary>Armed explosives farther than this are not watched, display units (60 m).</summary>
    private const float Range = 6000f;

    private readonly Dictionary<ItemPrefab, Fuse?> fuses = [];
    private readonly List<Item> fused = [];
    private readonly List<Armed> armed = [];
    private double fusedAt = double.NegativeInfinity, scannedAt = double.NegativeInfinity;

    public ReadOnlySpan<Armed> Armed => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(armed);

    public void Clear()
    {
        fuses.Clear();
        fused.Clear();
        armed.Clear();
        fusedAt = scannedAt = double.NegativeInfinity;
    }

    /// <summary>The item kind's fuse, or null when it has none.</summary>
    public Fuse? FuseOf(ItemPrefab prefab)
    {
        if (!fuses.TryGetValue(prefab, out Fuse? fuse))
        {
            fuses[prefab] = fuse = FuseReading.Read(prefab);
        }
        return fuse;
    }

    /// <summary>Seconds until an armed item bursts, or null while its fuse is not burning.</summary>
    public static float? Remaining(Item item, Fuse fuse)
    {
        foreach (ItemComponent component in item.Components)
        {
            if (component.IsActive && component.GetType().Name.Equals(fuse.Component, StringComparison.OrdinalIgnoreCase))
            {
                return FuseRules.Remaining(item.Condition, fuse.Rate);
            }
        }
        return null;
    }

    /// <summary>How far the burst reaches, display units (Explosion.Explode).</summary>
    public static float Reach(Item item, Fuse fuse, Character? thrower) =>
        FuseRules.Reach(fuse.Reach, item.GetQualityModifier(Quality.StatType.ExplosionRadius), thrower?.GetStatValue(StatTypes.ExplosionRadiusMultiplier) ?? 0f);

    /// <summary>The armed explosives within range of <paramref name="me"/>.</summary>
    public void Scan(Character? me, double now)
    {
        if (now - scannedAt < 0.1)
        {
            return;
        }
        scannedAt = now;
        armed.Clear();
        if (me is null)
        {
            return;
        }
        if (now - fusedAt >= 1.0)
        {
            fusedAt = now;
            fused.Clear();
            foreach (Item item in Item.ItemList)
            {
                if (!item.Removed && FuseOf(item.Prefab) is not null)
                {
                    fused.Add(item);
                }
            }
        }
        foreach (Item item in fused)
        {
            if (item.Removed || FuseOf(item.Prefab) is not { } fuse || Remaining(item, fuse) is null
                || Vector2.DistanceSquared(item.WorldPosition, me.WorldPosition) > Range * Range)
            {
                continue;
            }
            Character? thrower = ThrowBindings.ThrowerOf(item) ?? item.ParentInventory?.Owner as Character;
            armed.Add(new Armed(item, fuse, Reach(item, fuse, thrower)));
        }
    }
}
