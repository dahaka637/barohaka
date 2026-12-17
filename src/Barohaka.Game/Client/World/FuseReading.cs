using Barotrauma;

namespace Barohaka.Client.World;

/// <summary>
/// A fuse from an item's definition: the component whose OnActive effects burn the item's own condition fastest (per
/// second: neither set nor per frame), and the farthest OnBroken explosion (stun, EMP and fire count: all are worth
/// staying out of); a fuse only with both.
/// </summary>
internal static class FuseReading
{
    public static Fuse? Read(ItemPrefab prefab)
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
                (rate, component) = (burn, element.Name.LocalName);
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
        effect.GetAttributeString("target", "").Contains("This", StringComparison.OrdinalIgnoreCase)
        || effect.GetAttributeString("targettype", "").Contains("This", StringComparison.OrdinalIgnoreCase);
}
