using Barohaka.Platform.Bindings;
using System.Reflection;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.Platform.Bindings;

/// <summary>A hand weapon's crosshair as the game draws it this frame (RangedWeapon.DrawHUD): its two sprites, where and how big.</summary>
internal readonly record struct Crosshair(Sprite? Sight, Vector2 SightAt, float SightScale, bool SightShown, Sprite? Pointer, Vector2 PointerAt, float PointerScale);

/// <summary>
/// The game's hand weapon crosshair, its fields protected: read through compiled accessors, set by RangedWeapon.UpdateHUD
/// before the HUD is drawn. A member gone leaves the crosshair's outline off, the rest of the mod unaffected.
/// </summary>
internal static class CrosshairBindings
{
    private static readonly FieldInfo? SightField = AccessTools.Field(typeof(RangedWeapon), "crosshairSprite");
    private static readonly FieldInfo? PointerField = AccessTools.Field(typeof(RangedWeapon), "crosshairPointerSprite");
    private static readonly FieldInfo? SightAtField = AccessTools.Field(typeof(RangedWeapon), "crosshairPos");
    private static readonly FieldInfo? PointerAtField = AccessTools.Field(typeof(RangedWeapon), "crosshairPointerPos");
    private static readonly FieldInfo? SightScaleField = AccessTools.Field(typeof(RangedWeapon), "currentCrossHairScale");
    private static readonly FieldInfo? PointerScaleField = AccessTools.Field(typeof(RangedWeapon), "currentCrossHairPointerScale");
    private static readonly FieldInfo? DirtyField = AccessTools.Field(typeof(RangedWeapon), "crossHairPosDirtyTimer");

    private static readonly Func<object, Sprite>? Sight = Try(() => Accessors.Field<Sprite>(SightField!));
    private static readonly Func<object, Sprite>? Pointer = Try(() => Accessors.Field<Sprite>(PointerField!));
    private static readonly Func<object, Vector2>? SightAt = Try(() => Accessors.Field<Vector2>(SightAtField!));
    private static readonly Func<object, Vector2>? PointerAt = Try(() => Accessors.Field<Vector2>(PointerAtField!));
    private static readonly Func<object, float>? SightScale = Try(() => Accessors.Field<float>(SightScaleField!));
    private static readonly Func<object, float>? PointerScale = Try(() => Accessors.Field<float>(PointerScaleField!));
    private static readonly Func<object, float>? Dirty = Try(() => Accessors.Field<float>(DirtyField!));

    /// <summary>The members bound, for the game tests.</summary>
    internal static IEnumerable<(string Name, MemberInfo? Target)> Targets()
    {
        yield return ("RangedWeapon.crosshairSprite", SightField);
        yield return ("RangedWeapon.crosshairPointerSprite", PointerField);
        yield return ("RangedWeapon.crosshairPos", SightAtField);
        yield return ("RangedWeapon.crosshairPointerPos", PointerAtField);
        yield return ("RangedWeapon.currentCrossHairScale", SightScaleField);
        yield return ("RangedWeapon.currentCrossHairPointerScale", PointerScaleField);
        yield return ("RangedWeapon.crossHairPosDirtyTimer", DirtyField);
    }

    /// <summary>The crosshair <paramref name="weapon"/> draws this frame, or null when it cannot be read.</summary>
    public static Crosshair? Of(RangedWeapon weapon) =>
        Sight is null || Pointer is null || SightAt is null || PointerAt is null || SightScale is null || PointerScale is null || Dirty is null
            ? null
            : new Crosshair(Sight(weapon), SightAt(weapon), SightScale(weapon), Dirty(weapon) <= 0f, Pointer(weapon), PointerAt(weapon), PointerScale(weapon));

    private static T? Try<T>(Func<T> make) where T : class
    {
        try
        {
            return make();
        }
        catch (Exception)
        {
            return null; // the member gone or retyped: no outline
        }
    }
}
