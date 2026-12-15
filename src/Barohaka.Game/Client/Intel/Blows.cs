using System.Reflection;
using Barohaka.Diagnostics;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;

namespace Barohaka.Intel;

/// <summary>What a blow seen by this client says about whoever dealt it.</summary>
internal enum Blow : byte
{
    /// <summary>No act of theirs against the victim: care, a work tool, an affliction burning on, a fire, a machine, or nothing known.</summary>
    None,

    /// <summary>Dealt with what they hold, in their own hands: a gun's round, a blade, a flamer's stream.</summary>
    Certain,

    /// <summary>
    /// Maybe theirs: a turret's round, a blast, or another player's melee in multiplayer (this client predicts it from
    /// their keys; the server, which decides, may spare a friend). Never enough alone (<see cref="Core.Targeting.GrudgeBook{TKey}"/>).
    /// </summary>
    Presumed,
}

/// <summary>
/// Tells what a blow was, for the hostility between allies. The game names an "attacker" for every damage it deals:
/// the medic who injects, the welder whose flame touches someone, the one who lit a fire burning on, the operator of a
/// discharge coil, the thrower of a grenade, and every tick of an affliction they started. So the blow is judged by what
/// the game was doing when it was dealt, kept here as it runs (a stack per thread: they nest): an item's status effect
/// (<c>StatusEffect.Apply</c>, with the entity it comes from), an attack (<c>Character.ApplyAttack</c>, with its source
/// item) or a blast (<c>Explosion.DamageCharacters</c>). Only an act with what the attacker holds is certain; a turret's
/// round, a blast and another player's predicted melee are presumed; everything else is no blow.
/// </summary>
internal static class Blows
{
    private enum Kind : byte { Effect, Attack, Blast }

    private readonly record struct Frame(Kind Kind, object? What);

    [ThreadStatic]
    private static List<Frame>? frames;

    private static readonly MethodInfo? EffectApply = AccessTools.Method(typeof(StatusEffect), "Apply",
        [typeof(float), typeof(Entity), typeof(IReadOnlyList<ISerializableEntity>), typeof(Microsoft.Xna.Framework.Vector2?)]);

    private static readonly MethodInfo? ApplyAttack = AccessTools.Method(typeof(Character), nameof(Character.ApplyAttack));

    private static readonly MethodInfo? DamageCharacters = AccessTools.Method(typeof(Explosion), "DamageCharacters");

    // The game keeps its melee weapon component internal: found by name, once.
    private static readonly Type? MeleeWeaponType = AccessTools.TypeByName("Barotrauma.Items.Components.MeleeWeapon");

    /// <summary>The game members this binds; the game tests check them.</summary>
    internal static IEnumerable<(string Name, MemberInfo? Member)> Targets()
    {
        yield return ("StatusEffect.Apply(float, Entity, IReadOnlyList<ISerializableEntity>, Vector2?)", EffectApply);
        yield return ("Character.ApplyAttack", ApplyAttack);
        yield return ("Explosion.DamageCharacters", DamageCharacters);
        yield return ("Barotrauma.Items.Components.MeleeWeapon", MeleeWeaponType);
    }

    public static void Install(Harmony harmony)
    {
        var leave = new HarmonyMethod(typeof(Blows), nameof(Leave));
        harmony.Patch(EffectApply ?? throw new MissingMethodException("StatusEffect.Apply"), prefix: new HarmonyMethod(typeof(Blows), nameof(EnterEffect)), finalizer: leave);
        harmony.Patch(ApplyAttack ?? throw new MissingMethodException("Character.ApplyAttack"), prefix: new HarmonyMethod(typeof(Blows), nameof(EnterAttack)), finalizer: leave);
        harmony.Patch(DamageCharacters ?? throw new MissingMethodException("Explosion.DamageCharacters"), prefix: new HarmonyMethod(typeof(Blows), nameof(EnterBlast)), finalizer: leave);
    }

    private static void Push(Kind kind, object? what) => (frames ??= []).Add(new Frame(kind, what));

    private static void EnterEffect(Entity entity) => Push(Kind.Effect, entity);

    private static void EnterAttack(Attack attack) => Push(Kind.Attack, attack);

    private static void EnterBlast() => Push(Kind.Blast, null);

    private static Exception? Leave(Exception? __exception)
    {
        if (frames is { Count: > 0 })
        {
            frames.RemoveAt(frames.Count - 1);
        }
        return __exception;
    }

    /// <summary>What the damage just dealt by <paramref name="attacker"/> (inside Character.AddAttacker) says about them.</summary>
    public static Blow Judge(Character attacker)
    {
        try
        {
            if (frames is not { Count: > 0 })
            {
                return Blow.None; // dealt outside anything known: a fire burning on, a door, the level
            }
            Frame frame = frames[^1];
            switch (frame.Kind)
            {
                case Kind.Blast:
                    return Blow.Presumed;
                case Kind.Effect:
                    // An item's effect in the attacker's hands (a flamer's stream, a blade's sting); an affliction's own
                    // tick (its entity is the afflicted character), an item lying about, care or a work tool are not.
                    return frame.What is Item effectOf && !Medical(effectOf) && !WorkTool(effectOf) && Holds(attacker, effectOf) ? ByHand(attacker, effectOf) : Blow.None;
                case Kind.Attack:
                    Item? source = (frame.What as Attack)?.SourceItem;
                    if (source is null || Medical(source) || WorkTool(source))
                    {
                        return Blow.None; // a creature's own limbs (people have none), a syringe gun's dart, a tool
                    }
                    if (source.GetComponent<Projectile>() is { } round)
                    {
                        // A round from a gun in their hands is theirs; from a turret, or thrown, maybe.
                        return round.Launcher is { } launcher && Holds(attacker, launcher) ? Blow.Certain : Blow.Presumed;
                    }
                    return Holds(attacker, source) ? ByHand(attacker, source) : Blow.None; // a discharge coil, a machine
                default:
                    return Blow.None;
            }
        }
        catch (Exception e)
        {
            Log.Error("hostility", e);
            return Blow.None;
        }
    }

    /// <summary>Struck with <paramref name="item"/> in hand: certain, but another player's melee is only this client's prediction in multiplayer.</summary>
    private static Blow ByHand(Character attacker, Item item) =>
        GameMain.Client is not null && attacker != Character.Controlled && item.Components.Any(c => MeleeWeaponType?.IsInstanceOfType(c) == true)
            ? Blow.Presumed : Blow.Certain;

    private static bool Holds(Character character, Item item) => character.HeldItems.Contains(item);

    private static readonly Identifier Poison = "poison".ToIdentifier(), Weapon = "weapon".ToIdentifier();

    /// <summary>A medical item (used from the health interface, or of the medical category) that is not a poison.</summary>
    public static bool Medical(Item item) =>
        (item.UseInHealthInterface || (item.Prefab.Category & MapEntityCategory.Medical) != 0) && !item.HasTag(Poison);

    /// <summary>A work tool: a repair tool not tagged as a weapon (a welder, a plasma cutter; the flamer is a weapon).</summary>
    private static bool WorkTool(Item item) => item.GetComponent<RepairTool>() is not null && !item.HasTag(Weapon);

    /// <summary>A melee weapon (or, with <paramref name="restraints"/>, handcuffs): what is raised at someone up close.</summary>
    public static bool MeleeOrRestraints(Item item, bool restraints) =>
        !Medical(item) && !item.HasTag(Poison) && (restraints && item.HasTag(Tags.HandLockerItem) || item.Components.Any(c => MeleeWeaponType?.IsInstanceOfType(c) == true));
}
