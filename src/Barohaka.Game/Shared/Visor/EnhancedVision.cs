using Barohaka.Core.Runtime;
using Barotrauma;

namespace Barohaka.Visor;

/// <summary>
/// The visor in the game (docs/adr/0014, 0016): its frozen identifiers, whether a character wears it, and enhanced vision,
/// the affliction its wearer has while smart vision is on. Its stat (RangedSpreadReduction) divides every hand weapon's
/// spread, summed with whatever else steadies the aim. It is given and taken only where the game decides a character's
/// health: the server in multiplayer, the game itself alone.
/// </summary>
internal static class EnhancedVision
{
    /// <summary>The visor's item identifier (content/visor/barohaka.xml), frozen: saves keep it.</summary>
    public static readonly Identifier VisorItem = "barohaka".ToIdentifier();

    /// <summary>The buff's affliction identifier (content/visor/afflictions.xml), frozen.</summary>
    public static readonly Identifier Affliction = "barohaka_enhancedvision".ToIdentifier();

    /// <summary>True when the game's content has the visor.</summary>
    public static bool InGame => ItemPrefab.Prefabs.ContainsKey(VisorItem);

    /// <summary>True when <paramref name="character"/> wears an unbroken visor in an equipped slot (not just carried).</summary>
    public static bool Worn(Character? character) => character?.HasEquippedItem(VisorItem, allowBroken: false) == true;

    /// <summary>Whether <paramref name="character"/> has enhanced vision with its smart vision <paramref name="sightOn"/> (a bot: the visor worn).</summary>
    public static bool Holds(Character character, bool sightOn) =>
        !character.Removed && VisorRules.EnhancedVision(sightOn, Worn(character), alive: !character.IsDead, bot: character.IsBot);

    /// <summary>
    /// Gives <paramref name="character"/> the buff or takes it away to match <paramref name="on"/>, touching its health only
    /// on a change. Any strength gives the whole stat, so the buff is only ever there or not. True when it changed; false
    /// when nothing did, when the game refused it (god mode), or when the content has no such buff.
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
        if (on && character.GodMode)
        {
            return false; // the game refuses every affliction in god mode: no new one each tick for nothing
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
