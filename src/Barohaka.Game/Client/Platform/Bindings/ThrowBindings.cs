using Barohaka.Platform.Bindings;
using System.Reflection;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;

namespace Barohaka.Client.Platform.Bindings;

/// <summary>
/// The game's throwing, internal or private: the Throwable component (found by its type, read through its members) and
/// the arms' shoulder joints. Optional: without them armed grenades are still marked, their thrower's talents not
/// counted, and no throw is predicted.
/// </summary>
internal static class ThrowBindings
{
    public static readonly Type? Throwable = AccessTools.TypeByName("Barotrauma.Items.Components.Throwable");
    public static readonly PropertyInfo? ThrowForce = Throwable is null ? null : AccessTools.Property(Throwable, "ThrowForce");
    public static readonly PropertyInfo? CurrentThrower = Throwable is null ? null : AccessTools.Property(Throwable, "CurrentThrower");
    public static readonly FieldInfo? SwingAngle = Throwable is null ? null : AccessTools.Field(Throwable, "throwAngle");
    public static readonly FieldInfo? SwingState = Throwable is null ? null : AccessTools.Field(Throwable, "throwState");
    private static readonly Func<object, float>? Force = Try(() => ThrowForce?.GetMethod is { } getter ? Accessors.Call<float>(getter) : null);
    private static readonly Func<object, float>? Angle = Try(() => SwingAngle is null ? null : Accessors.Field<float>(SwingAngle));
    private static readonly Func<object, int>? State = Try(() => SwingState is null ? null : Accessors.EnumField(SwingState));
    private static readonly Func<object, Character>? Thrower = Try(() => CurrentThrower?.GetMethod is { } getter ? Accessors.Call<Character>(getter) : null);
    public static readonly FieldInfo? RightShoulder = AccessTools.Field(typeof(AnimController), "rightShoulder");
    public static readonly FieldInfo? LeftShoulder = AccessTools.Field(typeof(AnimController), "leftShoulder");
    private static readonly Func<object, LimbJoint>? RightJoint = Try(() => RightShoulder is null ? null : Accessors.Field<LimbJoint>(RightShoulder));
    private static readonly Func<object, LimbJoint>? LeftJoint = Try(() => LeftShoulder is null ? null : Accessors.Field<LimbJoint>(LeftShoulder));

    /// <summary>The members bound, for the game tests.</summary>
    internal static IEnumerable<(string Name, MemberInfo? Target)> Targets()
    {
        yield return ("Throwable", Throwable);
        yield return ("Throwable.ThrowForce", ThrowForce);
        yield return ("Throwable.CurrentThrower", CurrentThrower);
        yield return ("Throwable.throwAngle", SwingAngle);
        yield return ("Throwable.throwState", SwingState);
        yield return ("AnimController.rightShoulder", RightShoulder);
        yield return ("AnimController.leftShoulder", LeftShoulder);
    }

    /// <summary>The item's throwable component (the game's internal Throwable), as the <see cref="Holdable"/> it is.</summary>
    public static Holdable? ThrowableOf(Item item)
    {
        if (Throwable is null)
        {
            return null;
        }
        foreach (ItemComponent component in item.Components)
        {
            if (Throwable.IsInstanceOfType(component))
            {
                return component as Holdable;
            }
        }
        return null;
    }

    /// <summary>The throwable's ThrowForce (1 if unknown).</summary>
    public static float ForceOf(Holdable throwable) => Force?.Invoke(throwable) ?? 1f;

    /// <summary>The swing's angle, or null when unknown.</summary>
    public static float? SwingOf(Holdable throwable) => Angle?.Invoke(throwable);

    /// <summary>The swing's state (Throwable.ThrowState), or null when unknown.</summary>
    public static int? SwingStateOf(Holdable throwable) => State?.Invoke(throwable);

    /// <summary>The arm's shoulder joint, or null when unknown.</summary>
    public static LimbJoint? ShoulderOf(AnimController body, bool left) => (left ? LeftJoint : RightJoint)?.Invoke(body);

    /// <summary>Who is throwing the item, if it is a throwable being thrown.</summary>
    public static Character? ThrowerOf(Item item) => ThrowableOf(item) is { } throwable ? Thrower?.Invoke(throwable) : null;

    /// <summary>A compiled accessor, or null when the member is not what it was (a renamed or retyped member must not take the feature down).</summary>
    private static T? Try<T>(Func<T?> make) where T : class
    {
        try
        {
            return make();
        }
        catch (Exception)
        {
            return null; // any failure to make it: the member read as missing
        }
    }
}
