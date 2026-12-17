using System.Collections;
using System.Reflection;
using Barotrauma;
using HarmonyLib;

namespace Barohaka.Platform.Bindings;

/// <summary>
/// A character's health per limb, private in the game: the limbs' health records and their vitality multipliers by
/// affliction and by affliction type. Optional: without them every limb counts as vitality x1 and armor still decides.
/// </summary>
internal static class HealthBindings
{
    public static readonly Func<object, IList>? LimbHealths = Bind<IList>(AccessTools.Field(typeof(CharacterHealth), "limbHealths"));
    public static readonly Func<object, Dictionary<Identifier, float>>? VitalityById = Bind<Dictionary<Identifier, float>>(LimbHealthField("VitalityMultipliers"));
    public static readonly Func<object, Dictionary<Identifier, float>>? VitalityByType = Bind<Dictionary<Identifier, float>>(LimbHealthField("VitalityTypeMultipliers"));

    /// <summary>The members bound, for the game tests.</summary>
    internal static IEnumerable<(string Name, MemberInfo? Target)> Targets()
    {
        yield return ("CharacterHealth.limbHealths", AccessTools.Field(typeof(CharacterHealth), "limbHealths"));
        yield return ("CharacterHealth.LimbHealth.VitalityMultipliers", LimbHealthField("VitalityMultipliers"));
        yield return ("CharacterHealth.LimbHealth.VitalityTypeMultipliers", LimbHealthField("VitalityTypeMultipliers"));
    }

    private static FieldInfo? LimbHealthField(string name) => AccessTools.Inner(typeof(CharacterHealth), "LimbHealth") is { } type ? AccessTools.Field(type, name) : null;

    private static Func<object, T>? Bind<T>(FieldInfo? field)
    {
        try
        {
            return field is null ? null : Accessors.Field<T>(field);
        }
        catch (MissingFieldException)
        {
            return null;
        }
    }
}
