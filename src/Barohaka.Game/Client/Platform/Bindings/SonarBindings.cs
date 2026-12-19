using Barohaka.Platform.Bindings;
using System.Reflection;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.Platform.Bindings;

/// <summary>
/// The game's sonar component, internal: found by its type, its display read through compiled accessors (where its
/// picture is centred and how it scales, as Sonar.DrawBlip has it: screen = centre + (world − (transducer +
/// DisplayOffset))·DisplayScale, Y flipped), and its zoom written for one display pass (<see cref="Hooks.SonarHooks"/>).
/// Required for the sonar overlay: a member gone leaves it off, the rest of the mod unaffected.
/// </summary>
internal static class SonarBindings
{
    public static readonly Type? Sonar = AccessTools.TypeByName("Barotrauma.Items.Components.Sonar");

    private static readonly MethodInfo? TransducerMethod = Sonar is null ? null : AccessTools.Method(Sonar, "GetTransducerPos");
    private static readonly MethodInfo? OffsetGetter = Sonar is null ? null : AccessTools.PropertyGetter(Sonar, "DisplayOffset");
    private static readonly MethodInfo? ScaleGetter = Sonar is null ? null : AccessTools.PropertyGetter(Sonar, "DisplayScale");
    private static readonly MethodInfo? RadiusGetter = Sonar is null ? null : AccessTools.PropertyGetter(Sonar, "DisplayRadius");
    private static readonly FieldInfo? ZoomField = Sonar is null ? null : AccessTools.Field(Sonar, "zoom");
    private static readonly FieldInfo? RangeField = Sonar is null ? null : AccessTools.Field(Sonar, "range");
    private static readonly FieldInfo? ScaleField = Sonar is null ? null : AccessTools.Field(Sonar, "<DisplayScale>k__BackingField");
    private static readonly FieldInfo? SliderField = Sonar is null ? null : AccessTools.Field(Sonar, "zoomSlider");
    private static readonly MethodInfo? DirectionalGetter = Sonar is null ? null : AccessTools.PropertyGetter(Sonar, "UseDirectionalPing");
    private static readonly FieldInfo? DirectionField = Sonar is null ? null : AccessTools.Field(Sonar, "pingDirection");

    /// <summary>The display pass and the navigation terminal's reads of the sonar: what the hooks patch.</summary>
    public static readonly MethodInfo? DrawSonar = Sonar is null ? null : AccessTools.Method(Sonar, "DrawSonar", [typeof(Microsoft.Xna.Framework.Graphics.SpriteBatch), typeof(Rectangle)]);

    private static readonly Func<object, Vector2>? Transducer = Try(() => Accessors.Call<Vector2>(TransducerMethod!));
    private static readonly Func<object, Vector2>? Offset = Try(() => Accessors.Call<Vector2>(OffsetGetter!));
    private static readonly Func<object, float>? Scale = Try(() => Accessors.Call<float>(ScaleGetter!));
    private static readonly Func<object, float>? Radius = Try(() => Accessors.Call<float>(RadiusGetter!));
    private static readonly Func<object, float>? GetZoom = Try(() => Accessors.Field<float>(ZoomField!));
    private static readonly Action<object, float>? SetZoom = Try(() => Accessors.SetField<float>(ZoomField!));
    private static readonly Func<object, float>? GetRange = Try(() => Accessors.Field<float>(RangeField!));
    private static readonly Action<object, float>? SetScale = Try(() => Accessors.SetField<float>(ScaleField!));
    private static readonly Func<object, GUIScrollBar>? Slider = Try(() => Accessors.Field<GUIScrollBar>(SliderField!));
    private static readonly Func<object, bool>? Directional = Try(() => Accessors.Call<bool>(DirectionalGetter!));
    private static readonly Func<object, Vector2>? Direction = Try(() => Accessors.Field<Vector2>(DirectionField!));

    /// <summary>The members bound, for the game tests.</summary>
    internal static IEnumerable<(string Name, MemberInfo? Target)> Targets()
    {
        yield return ("Sonar", Sonar);
        yield return ("Sonar.DrawSonar", DrawSonar);
        yield return ("Sonar.GetTransducerPos", TransducerMethod);
        yield return ("Sonar.DisplayOffset", OffsetGetter);
        yield return ("Sonar.DisplayScale", ScaleGetter);
        yield return ("Sonar.DisplayRadius", RadiusGetter);
        yield return ("Sonar.zoom", ZoomField);
        yield return ("Sonar.range", RangeField);
        yield return ("Sonar.DisplayScale backing field", ScaleField);
        yield return ("Sonar.zoomSlider", SliderField);
        yield return ("Sonar.UseDirectionalPing", DirectionalGetter);
        yield return ("Sonar.pingDirection", DirectionField);
    }

    /// <summary>True when every member the overlay needs is bound.</summary>
    public static bool Complete => Transducer is not null && Offset is not null && Scale is not null && Radius is not null && GetZoom is not null
        && SetZoom is not null && GetRange is not null && SetScale is not null && Slider is not null && DrawSonar is not null;

    /// <summary>The item's sonar component, or null.</summary>
    public static ItemComponent? SonarOf(Item item)
    {
        if (Sonar is null)
        {
            return null;
        }
        foreach (ItemComponent component in item.Components)
        {
            if (Sonar.IsInstanceOfType(component))
            {
                return component;
            }
        }
        return null;
    }

    /// <summary>A directional ping's direction in the world (unit, Y up), or null when it pings all around or it cannot be read.</summary>
    public static Vector2? PingDirection(object sonar)
    {
        if (Directional is null || Direction is null || !Directional(sonar))
        {
            return null;
        }
        Vector2 shown = Direction(sonar); // the display's: Y down
        return shown.LengthSquared() > 1e-6f ? Vector2.Normalize(new Vector2(shown.X, -shown.Y)) : null;
    }

    /// <summary>The sonar's zoom (1 to 4: the display shows 1/zoom of its range).</summary>
    public static float Zoom(object sonar) => GetZoom!(sonar);

    /// <summary>The sonar's range, world display units.</summary>
    public static float Range(object sonar) => GetRange!(sonar);

    /// <summary>The sonar's range, or null when it cannot be read.</summary>
    public static float? RangeOf(object sonar) => GetRange?.Invoke(sonar);

    /// <summary>Sets the zoom field without the game's 1-4 clamp, for one display pass (DrawSonar derives its scale from it).</summary>
    public static void SetDrawZoom(object sonar, float value) => SetZoom!(sonar, value);

    /// <summary>Sets only the display scale the game derives from <paramref name="mappedZoom"/>; the zoom itself stays.</summary>
    public static void SetScaleOnly(object sonar, float mappedZoom) => SetScale!(sonar, Radius!(sonar) / MathF.Max(GetRange!(sonar), 1f) * mappedZoom);

    /// <summary>Puts back <paramref name="realZoom"/> and the display scale the game derives from it.</summary>
    public static void Restore(object sonar, float realZoom)
    {
        SetZoom!(sonar, realZoom);
        SetScaleOnly(sonar, realZoom);
    }

    /// <summary>Moves the zoom slider to its widest end (zoom 1).</summary>
    public static void ResetZoom(object sonar)
    {
        SetZoom!(sonar, 1f);
        if (Slider!(sonar) is { } slider)
        {
            slider.BarScroll = 0f;
        }
    }

    /// <summary>Where the display is centred (world display units), its scale (pixels a unit) and radius (pixels).</summary>
    public static (Vector2 Center, float Scale, float Radius) View(object sonar) => (Transducer!(sonar) + Offset!(sonar), Scale!(sonar), Radius!(sonar));

    private static T? Try<T>(Func<T> make) where T : class
    {
        try
        {
            return make();
        }
        catch (Exception)
        {
            return null; // the member gone or retyped: the overlay stays off
        }
    }
}
