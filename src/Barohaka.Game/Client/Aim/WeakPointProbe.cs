using System.Collections;
using Barohaka.Core.Targeting;
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Aim;

/// <summary>
/// Reads a character's limbs as <see cref="BodyPart"/>s for the weak-point choice (docs/03-aim-model.md §10): shapes from the
/// physics bodies, and for each limb the damage the loaded round would do there, computed the way <c>Limb.AddDamage</c>
/// does it: the limb's and its worn items' damage modifiers whose armor sector faces the shot (the game's own
/// <c>SectorHit</c>), penetration through deflecting armor, and the health config's per-limb vitality multipliers.
/// </summary>
internal sealed class WeakPointProbe
{
    /// <summary>Parts considered at most (long-bodied creatures have dozens of fins and segments).</summary>
    public const int MaxParts = 48;

    // Optional: without them every limb counts as vitality x1; armor still decides (a renamed field must not stop the aim).
    private static readonly Func<object, IList>? LimbHealths = BindLimbHealths();
    private static readonly Func<object, Dictionary<Identifier, float>>? VitalityById = BindVitality("VitalityMultipliers");
    private static readonly Func<object, Dictionary<Identifier, float>>? VitalityByType = BindVitality("VitalityTypeMultipliers");

    private readonly BodyPart[] parts = new BodyPart[MaxParts];
    private readonly List<(Affliction Affliction, float Weight)> afflictions = [];

    /// <summary>Whether the private health members bound (the game tests require it).</summary>
    public static bool Verify() => LimbHealths is not null && VitalityById is not null && VitalityByType is not null;

    /// <summary>
    /// The parts of <paramref name="character"/> a round of <paramref name="attack"/> travelling along
    /// <paramref name="direction"/> (world, unit) could strike, world sim units. Empty when nothing can be scored.
    /// </summary>
    public ReadOnlySpan<BodyPart> Read(Character character, Attack attack, NumVector2 direction) =>
        Weigh(character, attack) ? Collect(character, new Vector2(direction.X, direction.Y), attack.Penetration, LimbHealths?.Invoke(character.CharacterHealth), scored: true) : [];

    /// <summary>
    /// The parts' shapes alone, every one x1: where a round can strike the body, for a line of fire to any part of it and
    /// for rounds that hurt by their blast. Valid until the next read.
    /// </summary>
    public ReadOnlySpan<BodyPart> Shapes(Character character) => Collect(character, Vector2.Zero, 0f, null, scored: false);

    private ReadOnlySpan<BodyPart> Collect(Character character, Vector2 shot, float penetration, IList? healths, bool scored)
    {
        Limb[] limbs = character.AnimController.Limbs;
        int count = 0;
        for (int i = 0; i < limbs.Length && count < MaxParts; i++)
        {
            Limb limb = limbs[i];
            if (limb is null || limb.Removed || limb.IsSevered || limb.IgnoreCollisions || limb.body is not { Enabled: true } body)
            {
                continue;
            }
            if (!Shape(body, out NumVector2 axis, out float halfLength, out float radius))
            {
                continue;
            }
            Vector2 center = limb.WorldPosition / 100f;
            float multiplier = scored ? Multiplier(limb, shot, radius, penetration, healths) : 1f;
            parts[count++] = new BodyPart(i, new NumVector2(center.X, center.Y), axis, halfLength, radius, multiplier);
        }
        return parts.AsSpan(0, count);
    }

    /// <summary>
    /// Weighs the round's afflictions by the vitality they take, so a stun or a cosmetic effect does not steer the aim.
    /// False when the round does no direct damage (explosive shells hurt through their blast, not their afflictions).
    /// </summary>
    private bool Weigh(Character character, Attack attack)
    {
        afflictions.Clear();
        float total = 0f;
        foreach (Affliction affliction in attack.Afflictions.Keys)
        {
            float weight = affliction.GetVitalityDecrease(character.CharacterHealth, affliction.Strength);
            if (weight > 0f && float.IsFinite(weight))
            {
                afflictions.Add((affliction, weight));
                total += weight;
            }
        }
        return total > 0f;
    }

    private float Multiplier(Limb limb, Vector2 shot, float radius, float penetration, IList? healths)
    {
        object? health = healths is not null && limb.HealthIndex >= 0 && limb.HealthIndex < healths.Count ? healths[limb.HealthIndex] : null;
        float sum = 0f, total = 0f;
        foreach (var (affliction, weight) in afflictions)
        {
            float multiplier = Armor(limb, affliction, shot, radius, penetration, out float probability) * probability;
            if (health is not null && affliction.Prefab.LimbSpecific)
            {
                multiplier *= Vitality(health, affliction);
            }
            sum += weight * multiplier;
            total += weight;
        }
        return total > 0f ? sum / total : 1f;
    }

    /// <summary>
    /// What <c>Limb.AddDamage</c> does to <paramref name="affliction"/> on <paramref name="limb"/> for a round arriving along
    /// <paramref name="shot"/> (world, unit): the product of the limb's and its worn items' matching modifiers whose armor
    /// sector faces the round, deflecting armor softened by <paramref name="penetration"/>; and the chance the affliction
    /// lands at all (the attack's probability, cut by every matching modifier's probability multiplier).
    /// </summary>
    internal static float Armor(Limb limb, Affliction affliction, Vector2 shot, float radius, float penetration, out float probability)
    {
        // Character.DamageLimb hands AddDamage the impact reflected through the limb's centre (SimPosition plus centre minus
        // impact), so SectorHit compares the armor's facing with the direction from the limb back toward the shooter.
        Vector2 reflected = limb.SimPosition + shot * radius;
        float multiplier = 1f;
        probability = affliction.Probability;
        foreach (DamageModifier modifier in limb.DamageModifiers)
        {
            multiplier *= Modifier(limb, modifier, affliction, reflected, penetration, ref probability);
        }
        foreach (WearableSprite worn in limb.WearingItems)
        {
            if (worn.WearableComponent is { } wearable)
            {
                foreach (DamageModifier modifier in wearable.DamageModifiers)
                {
                    multiplier *= Modifier(limb, modifier, affliction, reflected, penetration, ref probability);
                }
            }
        }
        probability = Math.Clamp(probability, 0f, 1f);
        return multiplier;
    }

    private static float Modifier(Limb limb, DamageModifier modifier, Affliction affliction, Vector2 reflected, float penetration,
        ref float probability)
    {
        if (!modifier.MatchesAffliction(affliction))
        {
            return 1f;
        }
        // AddDamage drops the affliction when its roll exceeds probability × this modifier's multiplier, in any sector.
        probability = MathF.Min(probability, affliction.Probability * modifier.ProbabilityMultiplier);
        if (!limb.SectorHit(modifier.ArmorSectorInRadians, reflected))
        {
            return 1f;
        }
        float multiplier = modifier.DamageMultiplier;
        return modifier.DeflectProjectiles && multiplier < 1f ? MathHelper.Lerp(multiplier, 1f, penetration) : multiplier;
    }

    private static float Vitality(object health, Affliction affliction)
    {
        float multiplier = 1f;
        if (VitalityById?.Invoke(health) is { } byId && byId.TryGetValue(affliction.Prefab.Identifier, out float idValue))
        {
            multiplier *= idValue;
        }
        if (VitalityByType?.Invoke(health) is { } byType && byType.TryGetValue(affliction.Prefab.AfflictionType, out float typeValue))
        {
            multiplier *= typeValue;
        }
        return multiplier;
    }

    /// <summary>The body as a capsule in world orientation (Y up): segment axis, half its length and radius, sim units.</summary>
    private static bool Shape(PhysicsBody body, out NumVector2 axis, out float halfLength, out float radius)
    {
        float rotation = body.Rotation;
        var along = new NumVector2(MathF.Cos(rotation), MathF.Sin(rotation));
        var up = new NumVector2(-along.Y, along.X);
        switch (body.BodyShape)
        {
            case PhysicsBody.Shape.Circle:
                (axis, halfLength, radius) = (along, 0f, body.Radius);
                break;
            case PhysicsBody.Shape.Capsule:
                (axis, halfLength, radius) = (up, body.Height / 2f, body.Radius);
                break;
            case PhysicsBody.Shape.HorizontalCapsule:
                (axis, halfLength, radius) = (along, body.Width / 2f, body.Radius);
                break;
            case PhysicsBody.Shape.Rectangle when body.Width >= body.Height:
                (axis, halfLength, radius) = (along, (body.Width - body.Height) / 2f, body.Height / 2f);
                break;
            case PhysicsBody.Shape.Rectangle:
                (axis, halfLength, radius) = (up, (body.Height - body.Width) / 2f, body.Width / 2f);
                break;
            default:
                (axis, halfLength, radius) = (along, 0f, 0f);
                return false;
        }
        return radius > 0f && float.IsFinite(radius) && float.IsFinite(halfLength);
    }

    private static Func<object, IList>? BindLimbHealths()
    {
        try
        {
            return AccessTools.Field(typeof(CharacterHealth), "limbHealths") is { } field ? Compatibility.Accessors.Field<IList>(field) : null;
        }
        catch (MissingFieldException)
        {
            return null;
        }
    }

    private static Func<object, Dictionary<Identifier, float>>? BindVitality(string name)
    {
        try
        {
            return AccessTools.Inner(typeof(CharacterHealth), "LimbHealth") is { } type && AccessTools.Field(type, name) is { } field
                ? Compatibility.Accessors.Field<Dictionary<Identifier, float>>(field)
                : null;
        }
        catch (MissingFieldException)
        {
            return null;
        }
    }
}
