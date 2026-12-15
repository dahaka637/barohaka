using Barotrauma;
using Barotrauma.Items.Components;

namespace Barohaka.Combat;

/// <summary>
/// A fused explosive, a hand grenade: once <see cref="Component"/> (the name of one of its components) is active, an
/// <c>OnActive</c> effect on the item itself burns its condition at <see cref="Rate"/> a second until it breaks, and
/// breaking sets off its explosions (<c>OnBroken</c>), the farthest reaching <see cref="Reach"/> display units (stun, EMP
/// and fire count: all are worth staying out of). A frag grenade burns 24 a second from 99: about four seconds.
/// </summary>
internal sealed record Fuse(float Rate, string Component, float Reach);

/// <summary>Fuses, read once per item kind from its XML; cleared every round (content can change).</summary>
internal sealed class Explosives
{
    private readonly Dictionary<ItemPrefab, Fuse?> fuses = new();

    public void Clear()
    {
        fuses.Clear();
    }

    /// <summary>The item kind's fuse, or null when it has none (not a fused explosive).</summary>
    public Fuse? FuseOf(ItemPrefab prefab)
    {
        if (!fuses.TryGetValue(prefab, out Fuse? fuse))
        {
            fuse = Read(prefab);
            fuses[prefab] = fuse;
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
                return MathF.Max(item.Condition, 0f) / fuse.Rate;
            }
        }
        return null;
    }

    /// <summary>How far the burst reaches, display units: its quality and the thrower's talents widen it (<c>Explosion.Explode</c>).</summary>
    public static float Reach(Item item, Fuse fuse, Character? thrower) =>
        fuse.Reach * (1f + item.GetQualityModifier(Quality.StatType.ExplosionRadius))
        * (1f + (thrower?.GetStatValue(StatTypes.ExplosionRadiusMultiplier) ?? 0f));

    /// <summary>
    /// The component whose <c>OnActive</c> effects burn the item's own condition fastest (per second: neither set nor
    /// per frame), and the farthest <c>OnBroken</c> explosion; a fuse only with both.
    /// </summary>
    private static Fuse? Read(ItemPrefab prefab)
    {
        if (prefab.ConfigElement is not { } config)
        {
            return null;
        }
        float rate = 0f;
        string component = "";
        foreach (ContentXElement element in config.Elements())
        {
            float burn = 0f;
            foreach (ContentXElement effect in element.Elements())
            {
                if (IsEffect(effect, "OnActive") && TargetsItself(effect) && !effect.GetAttributeBool("setvalue", false)
                    && !effect.GetAttributeBool("disabledeltatime", false) && effect.GetAttributeFloat("condition", 0f) < 0f)
                {
                    burn -= effect.GetAttributeFloat("condition", 0f);
                }
            }
            if (burn > rate)
            {
                rate = burn;
                component = element.Name.LocalName;
            }
        }
        if (rate <= 0f)
        {
            return null; // most items: no fuse, and no need to search the whole definition for explosions
        }
        float reach = 0f;
        foreach (ContentXElement effect in config.Descendants())
        {
            if (!IsEffect(effect, "OnBroken"))
            {
                continue;
            }
            foreach (ContentXElement explosion in effect.Elements())
            {
                if (explosion.Name.LocalName.Equals("Explosion", StringComparison.OrdinalIgnoreCase))
                {
                    reach = MathF.Max(reach, explosion.GetAttributeFloat("range", 0f));
                }
            }
        }
        return reach > 0f ? new Fuse(rate, component, reach) : null;
    }

    private static bool IsEffect(ContentXElement element, string type) =>
        element.Name.LocalName.Equals("StatusEffect", StringComparison.OrdinalIgnoreCase)
        && element.GetAttributeString("type", "").Equals(type, StringComparison.OrdinalIgnoreCase);

    private static bool TargetsItself(ContentXElement effect) =>
        (effect.GetAttributeString("target", "") + "," + effect.GetAttributeString("targettype", "")).Contains("This", StringComparison.OrdinalIgnoreCase);
}
