using System.Reflection;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;

namespace Barohaka.Platform.Bindings;

/// <summary>
/// The game's private members the weapon reader needs, bound once: a turret's barrel speed, charge, firing side and
/// reload left; a held weapon's wobble and the turn it eases out of when equipped (optional: without them the aim angle
/// alone counts). A game test checks every target; a missing required one throws on first use, which disables the aim
/// with the reason.
/// </summary>
internal static class WeaponBindings
{
    public static readonly AccessTools.FieldRef<Turret, float> AngularVelocity = AccessTools.FieldRefAccess<Turret, float>("angularVelocity");
    public static readonly AccessTools.FieldRef<Turret, float> ChargeTime = AccessTools.FieldRefAccess<Turret, float>("currentChargeTime");
    public static readonly AccessTools.FieldRef<Turret, bool> FlipFiringOffset = AccessTools.FieldRefAccess<Turret, bool>("flipFiringOffset");

    /// <summary>Seconds until the turret may fire again (its reload left), which the server sends every client with each launch.</summary>
    public static readonly AccessTools.FieldRef<Turret, float> ReloadLeft = AccessTools.FieldRefAccess<Turret, float>("reload");

    /// <summary>Whether the trigger was held on a turret this tick, so its next update builds the charge (else winds it down).</summary>
    public static readonly AccessTools.FieldRef<Turret, bool> TryingToCharge = AccessTools.FieldRefAccess<Turret, bool>("tryingToCharge");

    /// <summary>The target a turret's AI has chosen (a character or a target item), which a bot operating it aims at.</summary>
    public static readonly AccessTools.FieldRef<Turret, ISpatialEntity> CurrentTarget = AccessTools.FieldRefAccess<Turret, ISpatialEntity>("currentTarget");

    public static readonly Func<AnimController, Limb, Limb, Item, float>? AimWobble = Bind<Func<AnimController, Limb, Limb, Item, float>>(typeof(AnimController), "GetAimWobble");
    public static readonly Func<object, float>? EquipTimer = AccessTools.Field(typeof(Holdable), "equipRotationTimer") is { } field ? Accessors.Field<float>(field) : null;

    /// <summary>The members bound, for the game tests.</summary>
    internal static IEnumerable<(string Name, MemberInfo? Target)> Targets()
    {
        yield return ("Turret.angularVelocity", AccessTools.Field(typeof(Turret), "angularVelocity"));
        yield return ("Turret.currentChargeTime", AccessTools.Field(typeof(Turret), "currentChargeTime"));
        yield return ("Turret.flipFiringOffset", AccessTools.Field(typeof(Turret), "flipFiringOffset"));
        yield return ("Turret.reload", AccessTools.Field(typeof(Turret), "reload"));
        yield return ("Turret.currentTarget", AccessTools.Field(typeof(Turret), "currentTarget"));
        yield return ("Turret.tryingToCharge", AccessTools.Field(typeof(Turret), "tryingToCharge"));
        yield return ("AnimController.GetAimWobble", AccessTools.Method(typeof(AnimController), "GetAimWobble"));
        yield return ("Holdable.equipRotationTimer", AccessTools.Field(typeof(Holdable), "equipRotationTimer"));
    }

    /// <summary>Touches the required members, so a game that changed fails here, when the aim starts.</summary>
    public static void Verify()
    {
        _ = AngularVelocity;
        _ = ReloadLeft;
    }

    private static T? Bind<T>(Type type, string name) where T : Delegate
    {
        try
        {
            return AccessTools.Method(type, name) is { } method ? method.CreateDelegate<T>() : null;
        }
        catch (ArgumentException)
        {
            return null; // the signature changed
        }
    }
}
