using Barotrauma;

namespace Barohaka.Visor;

/// <summary>
/// Enhanced vision, the visor's buff (docs/adr/0016): the affliction <see cref="Affliction"/> (content/visor/afflictions.xml)
/// its wearer has while the special vision is on. Among what the vision gives, it adds to the game's own spread stat,
/// <c>RangedSpreadReduction</c>: every hand weapon's spread is divided by one plus that stat (<c>RangedWeapon.GetSpread</c>,
/// after the user's skill), summed with whatever else steadies the aim (talents, other afflictions, worn and held items).
/// It is given and taken only where the game decides a character's health: the server in multiplayer, the game itself
/// alone. The rule is read again every tick, so whatever ends it (the vision off, the visor taken off or broken, death, a
/// player leaving) takes the buff away at once.
/// </summary>
internal static class EnhancedVision
{
    /// <summary>The visor's item identifier (content/visor/barohaka.xml).</summary>
    public static readonly Identifier VisorItem = "barohaka".ToIdentifier();

    /// <summary>The buff's affliction identifier (content/visor/afflictions.xml).</summary>
    public static readonly Identifier Affliction = "barohaka_enhancedvision".ToIdentifier();

    /// <summary>Whether <paramref name="character"/> has enhanced vision: its special vision on, the visor worn unbroken, alive.</summary>
    public static bool Holds(Character character, bool sightOn) =>
        sightOn && !character.IsDead && !character.Removed && character.HasEquippedItem(VisorItem, allowBroken: false);

    /// <summary>
    /// Gives <paramref name="character"/> the buff, or takes it away, so it matches <paramref name="on"/>; its health is
    /// touched only on a change. Any strength gives the whole stat (a flat value over the effect's whole range), so the
    /// buff is only ever there or not: the game scales what it adds by the character's vitality, which changes nothing
    /// here. True when it changed; false when nothing did, when the game refused it (god mode), or when the content has no
    /// such buff (a game without the mod's content).
    /// </summary>
    public static bool Reconcile(Character character, bool on)
    {
        if (!AfflictionPrefab.Prefabs.TryGet(Affliction, out AfflictionPrefab? prefab) || character.CharacterHealth is not { } health)
        {
            return false;
        }
        bool present = health.GetAfflictionStrengthByIdentifier(Affliction) > 0f;
        if (on == present)
        {
            return false;
        }
        if (on)
        {
            health.ApplyAffliction(null, prefab.Instantiate(prefab.MaxStrength));
            return health.GetAfflictionStrengthByIdentifier(Affliction) > 0f;
        }
        health.RemoveAfflictions(affliction => affliction.Prefab == prefab);
        return true;
    }
}
