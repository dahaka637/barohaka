using Barohaka.Platform.Bindings;
using System.Collections;
using System.Reflection;
using Barotrauma;
using HarmonyLib;

namespace Barohaka.Client.Platform.Bindings;

/// <summary>
/// A level trigger's attacks, private in the game: what tells a harmful zone from a current. Optional: without it zones
/// are told by their status effects alone.
/// </summary>
internal static class LevelBindings
{
    public static readonly Func<object, ICollection>? TriggerAttacks = Bind(AccessTools.Field(typeof(LevelTrigger), "attacks"));

    /// <summary>The members bound, for the game tests.</summary>
    internal static IEnumerable<(string Name, MemberInfo? Target)> Targets()
    {
        yield return ("LevelTrigger.attacks", AccessTools.Field(typeof(LevelTrigger), "attacks"));
    }

    private static Func<object, ICollection>? Bind(FieldInfo? field)
    {
        try
        {
            return field is null ? null : Accessors.Field<ICollection>(field);
        }
        catch (MissingFieldException)
        {
            return null;
        }
    }
}
