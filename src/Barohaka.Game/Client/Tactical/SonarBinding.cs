using System.Collections;
using System.Reflection;
using Barohaka.Compatibility;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace Barohaka.Tactical;

/// <summary>
/// The sonar display's internals (the component is internal to the game): where its picture is centred and how it scales,
/// mirroring <c>Sonar.DrawBlip</c>: screen = centre + (world − (transducer + DisplayOffset))·DisplayScale, Y flipped.
/// </summary>
internal sealed class SonarBinding
{
    private readonly Func<object, Vector2> transducer;
    private readonly Func<object, Vector2> displayOffset;
    private readonly Func<object, float> displayScale;
    private readonly Func<object, float> displayRadius;
    private readonly Func<object, ICollection> blips;
    private readonly Func<object, float> zoom;
    private readonly Action<object, float> setZoom;
    private readonly Func<object, float> range;
    private readonly Action<object, float> setDisplayScale;
    private readonly Func<object, Barotrauma.GUIScrollBar> zoomSlider;

    private SonarBinding(Type sonar)
    {
        transducer = Accessors.Call<Vector2>(AccessTools.Method(sonar, "GetTransducerPos") ?? throw new MissingMethodException("Sonar.GetTransducerPos"));
        displayOffset = Accessors.Call<Vector2>(AccessTools.PropertyGetter(sonar, "DisplayOffset") ?? throw new MissingMethodException("Sonar.DisplayOffset"));
        displayScale = Accessors.Call<float>(AccessTools.PropertyGetter(sonar, "DisplayScale") ?? throw new MissingMethodException("Sonar.DisplayScale"));
        displayRadius = Accessors.Call<float>(AccessTools.PropertyGetter(sonar, "DisplayRadius") ?? throw new MissingMethodException("Sonar.DisplayRadius"));
        blips = Accessors.Field<ICollection>(AccessTools.Field(sonar, "sonarBlips") ?? throw new MissingFieldException("Sonar.sonarBlips"));
        FieldInfo zoomField = AccessTools.Field(sonar, "zoom") ?? throw new MissingFieldException("Sonar.zoom");
        zoom = Accessors.Field<float>(zoomField);
        setZoom = Accessors.SetField<float>(zoomField);
        range = Accessors.Field<float>(AccessTools.Field(sonar, "range") ?? throw new MissingFieldException("Sonar.range"));
        setDisplayScale = Accessors.SetField<float>(AccessTools.Field(sonar, "<DisplayScale>k__BackingField") ?? throw new MissingFieldException("Sonar.DisplayScale backing field"));
        zoomSlider = Accessors.Field<Barotrauma.GUIScrollBar>(AccessTools.Field(sonar, "zoomSlider") ?? throw new MissingFieldException("Sonar.zoomSlider"));
    }

    /// <summary>The sonar's zoom (1 to 4: the share of its range the display shows is 1/zoom).</summary>
    public float Zoom(object sonar) => zoom(sonar);

    /// <summary>The sonar's range, world display units.</summary>
    public float Range(object sonar) => range(sonar);

    /// <summary>
    /// Sets the zoom field without the game's 1–4 clamp, for one display pass (DrawSonar computes DisplayScale from it).
    /// <see cref="Restore"/> must follow: the game also divides its ping range by the zoom.
    /// </summary>
    public void SetDrawZoom(object sonar, float value) => setZoom(sonar, value);

    /// <summary>Puts back <paramref name="realZoom"/> and the display scale the game derives from it.</summary>
    public void Restore(object sonar, float realZoom)
    {
        setZoom(sonar, realZoom);
        setDisplayScale(sonar, displayRadius(sonar) / MathF.Max(range(sonar), 1f) * realZoom);
    }

    /// <summary>Sets only the display scale the game derives from <paramref name="mappedZoom"/>; the zoom itself stays real.</summary>
    public void SetScaleOnly(object sonar, float mappedZoom) =>
        setDisplayScale(sonar, displayRadius(sonar) / MathF.Max(range(sonar), 1f) * mappedZoom);

    /// <summary>The sonar component of an item, or null.</summary>
    public static object? SonarOf(Barotrauma.Item item)
    {
        Type? type = SonarType;
        foreach (Barotrauma.Items.Components.ItemComponent component in item.Components)
        {
            if (component.GetType() == type)
            {
                return component;
            }
        }
        return null;
    }

    /// <summary>Moves the zoom slider to its widest end (zoom 1).</summary>
    public void ResetZoom(object sonar)
    {
        setZoom(sonar, 1f);
        if (zoomSlider(sonar) is { } slider)
        {
            slider.BarScroll = 0f;
        }
    }

    /// <summary>The game's Sonar component (internal to the game), looked up once.</summary>
    public static readonly Type? SonarType = AccessTools.TypeByName("Barotrauma.Items.Components.Sonar");

    /// <summary>The display method patched by the runtime.</summary>
    public static MethodInfo? DrawMethod => SonarType is { } type
        ? AccessTools.Method(type, "DrawSonar", [typeof(Microsoft.Xna.Framework.Graphics.SpriteBatch), typeof(Rectangle)])
        : null;

    public static SonarBinding Create() => new(SonarType ?? throw new TypeLoadException("Barotrauma.Items.Components.Sonar"));

    /// <summary>The viewport the sonar draws into, for the display rectangle it was given.</summary>
    public Viewport ViewportOf(object sonar, Rectangle rect)
    {
        float radius = displayRadius(sonar);
        return new Viewport(transducer(sonar) + displayOffset(sonar), displayScale(sonar), rect.Center.ToVector2(), new Vector2(radius), ViewportShape.Circle);
    }

    /// <summary>True when the sonar re-began its batch in non-premultiplied mode (it does after drawing blips).</summary>
    public bool LeftNonPremultiplied(object sonar) => blips(sonar).Count > 0;
}
