using Barohaka.Core.Combat;
using Barotrauma;
using Barotrauma.Items.Components;

namespace Barohaka.Client.World.Intel;

/// <summary>An armed detonator: the time left (null: armed, no timer), how far what it holds reaches (display units), what it holds.</summary>
internal readonly record struct Bomb(Item Item, float? Seconds, float Reach, string Contents);

/// <summary>
/// Armed detonators: a lit light (the game's sign it is armed and counting), their battery the time left
/// (<see cref="IntelRules"/>). A detonator is told by its tag or name with the parts a timer needs (something to hold, a
/// light, a battery), once per item kind; detonators are taken from the level once a second, only those walked
/// meanwhile. What a detonator holds is written again only when it changes.
/// </summary>
internal sealed class Detonators
{
    private static readonly Identifier Tag = "detonator".ToIdentifier();

    private readonly Dictionary<ItemPrefab, bool> kinds = [];
    private readonly Dictionary<ItemPrefab, float> blasts = [];
    private readonly Dictionary<Item, (int Signature, string Text)> contents = [];
    private readonly Dictionary<string, int> names = new(StringComparer.Ordinal);
    private readonly List<Item> items = [];
    private readonly List<Bomb> bombs = [];
    private double foundAt = double.NegativeInfinity;

    public List<Bomb> Bombs => bombs;

    public void Clear()
    {
        kinds.Clear();
        blasts.Clear();
        contents.Clear();
        items.Clear();
        bombs.Clear();
        foundAt = double.NegativeInfinity;
    }

    /// <summary>The words of what they hold go (the language changed).</summary>
    public void ForgetWords() => contents.Clear();

    /// <summary>The armed ones now; <paramref name="empty"/> is the word for a detonator holding nothing that explodes.</summary>
    public void Scan(double now, string empty)
    {
        bombs.Clear();
        if (now - foundAt >= 1.0)
        {
            foundAt = now;
            items.Clear();
            foreach (Item item in Item.ItemList)
            {
                if (!item.Removed && IsDetonator(item.Prefab))
                {
                    items.Add(item);
                }
            }
        }
        foreach (Item item in items)
        {
            if (item.Removed || item.GetComponent<LightComponent>() is not { IsOn: true })
            {
                continue;
            }
            float? left = item.GetComponent<PowerContainer>() is { } battery ? IntelRules.TimerSeconds(battery.Charge) : null;
            float reach = 0f;
            int signature = 17;
            foreach (Item inside in item.ContainedItems)
            {
                float blast = Blast(inside.Prefab);
                if (blast > 0f)
                {
                    reach = MathF.Max(reach, blast * (1f + inside.GetQualityModifier(Quality.StatType.ExplosionRadius)));
                    signature = HashCode.Combine(signature, inside.ID);
                }
            }
            bombs.Add(new Bomb(item, left, reach, Contents(item, signature, empty)));
        }
    }

    /// <summary>What it holds, as "Name ×2, Other", written when what it holds changed.</summary>
    private string Contents(Item detonator, int signature, string empty)
    {
        if (contents.TryGetValue(detonator, out var known) && known.Signature == signature)
        {
            return known.Text;
        }
        names.Clear();
        foreach (Item inside in detonator.ContainedItems)
        {
            if (Blast(inside.Prefab) > 0f)
            {
                names[inside.Name] = names.GetValueOrDefault(inside.Name) + 1;
            }
        }
        string text = names.Count == 0 ? empty : string.Join(", ", names.Select(n => n.Value > 1 ? $"{n.Key} ×{n.Value}" : n.Key));
        contents[detonator] = (signature, text);
        return text;
    }

    private bool IsDetonator(ItemPrefab prefab)
    {
        if (!kinds.TryGetValue(prefab, out bool yes))
        {
            yes = (prefab.Tags.Contains(Tag) || prefab.Identifier.Value.Contains("detonator", StringComparison.OrdinalIgnoreCase))
                && prefab.ConfigElement is { } config && Has(config, "ItemContainer") && Has(config, "LightComponent") && Has(config, "PowerContainer");
            kinds[prefab] = yes;
        }
        return yes;

        static bool Has(ContentXElement config, string component) =>
            config.Elements().Any(e => e.Name.LocalName.Equals(component, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The farthest explosion anywhere in the item's definition, display units (0: it does not explode).</summary>
    private float Blast(ItemPrefab prefab)
    {
        if (!blasts.TryGetValue(prefab, out float reach))
        {
            reach = 0f;
            foreach (ContentXElement element in prefab.ConfigElement?.Descendants() ?? [])
            {
                if (element.Name.LocalName.Equals("Explosion", StringComparison.OrdinalIgnoreCase))
                {
                    reach = MathF.Max(reach, element.GetAttributeFloat("range", 0f));
                }
            }
            blasts[prefab] = reach;
        }
        return reach;
    }
}
