using Barohaka.Core.Settings;
using Barohaka.Input;
using Barohaka.Rendering;
using Barohaka.Runtime;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Tactical;

/// <summary>
/// Draws the tactical picture over the sonar display: crisp terrain without waiting for a ping, hulls and characters by
/// relationship, objectives, hostile submarines marked with name and distance. Drawn inside the game's sonar pass,
/// clipped to its disc, at its zoom.
/// <para>
/// Wider than the instrument: with the zoom slider at its widest, the mouse wheel keeps zooming out up to the radius
/// chosen in the settings (500 or 1000 m). The game draws the display from its zoom field (DisplayScale = radius / range
/// · zoom, clamped to 1–4); for that one pass the field holds zoom / widening, and the real zoom and scale are put back
/// right after, so blips, markers and this overlay stay aligned and the sonar's physical reach (its pings divide their
/// range by the zoom) does not change.
/// </para>
/// </summary>
internal sealed class SonarOverlayModule(ClientContext context) : Module, IDrawsSonar, IUpdates
{
    /// <summary>Widening per wheel notch.</summary>
    private const float WheelStep = 1.3f;

    /// <summary>MonoGame wheel units per notch.</summary>
    private const float WheelNotch = 120f;

    private SonarBinding? binding;
    private object? shownSonar;
    private Rectangle shownRect;
    private double shownAt = double.NegativeInfinity;
    private float widening = 1f, targetWidening = 1f;

    // The widening the last display pass was drawn with: what the player sees, so clicks and marks map by it.
    private float drawnWidening = 1f;

    // A display pass widened and not restored yet.
    private object? restoreSonar;
    private float restoreZoom;

    public override string Name => "sonar";

    public override bool IsWanted(BarohakaSettings settings) => settings.General.Vision && settings.Sonar.Enhanced;

    protected internal override void OnEnable() => binding = SonarBinding.Create();

    protected internal override void OnDisable()
    {
        RestorePending();
        binding = null;
        shownSonar = null;
        widening = targetWidening = 1f;
    }

    /// <summary>The last round's sonar is let go (kept, it would hold its submarine alive through the next round).</summary>
    protected internal override void OnRoundChanged()
    {
        RestorePending();
        shownSonar = null;
        widening = targetWidening = 1f;
    }

    public void Update(float deltaTime)
    {
        RestorePending();
        context.Scene.Tracks.Update(Timing.TotalTime);
        if (binding is null || shownSonar is null || Timing.TotalTime - shownAt > 0.25)
        {
            return;
        }
        float most = MostWidening(shownSonar);
        float wheel = PlayerInput.ScrollWheelSpeed;
        if (wheel != 0f && shownRect.Contains(PlayerInput.MousePosition) && !InputGuard.MenuOrUnfocused)
        {
            float notches = wheel / WheelNotch;
            if (wheel < 0f && binding.Zoom(shownSonar) <= 1.001f)
            {
                targetWidening *= MathF.Pow(WheelStep, -notches);
            }
            else if (wheel > 0f && targetWidening > 1f)
            {
                // Zooming in from a widened view narrows it first; the game moved its slider too, put it back.
                targetWidening /= MathF.Pow(WheelStep, notches);
                binding.ResetZoom(shownSonar);
            }
        }
        targetWidening = Math.Clamp(targetWidening, 1f, most);
        widening += (targetWidening - widening) * MathF.Min(1f, deltaTime * 12f);
        if (MathF.Abs(widening - targetWidening) < 0.002f)
        {
            widening = targetWidening;
        }
    }

    public void BeforeDrawSonar(object sonar)
    {
        RestorePending();
        if (binding is null)
        {
            return;
        }
        if (sonar != shownSonar)
        {
            // Another display (or the first): it starts at the instrument's own range.
            shownSonar = sonar;
            widening = targetWidening = 1f;
        }
        drawnWidening = widening <= 1.001f ? 1f : widening;
        if (widening <= 1.001f)
        {
            return;
        }
        restoreZoom = binding.Zoom(sonar);
        restoreSonar = sonar;
        binding.SetDrawZoom(sonar, restoreZoom / widening);
    }

    /// <summary>
    /// The navigation terminal reads the sonar's scale to place its maintain-position mark (drawing) and the zoom to turn a
    /// click into a world position (input). On a widened display both use the zoom the player sees: the drawing gets the
    /// widened scale (the zoom stays real, it sizes the mark), the click gets the widened zoom; <see cref="AfterSteering"/>
    /// puts the real ones back.
    /// </summary>
    public void BeforeSteering(Barotrauma.Items.Components.Steering steering, bool drawing)
    {
        RestorePending();
        if (binding is null || drawnWidening <= 1.001f || SonarBinding.SonarOf(steering.Item) is not { } sonar || sonar != shownSonar)
        {
            return;
        }
        float real = binding.Zoom(sonar);
        restoreSonar = sonar;
        restoreZoom = real;
        if (drawing)
        {
            binding.SetScaleOnly(sonar, real / drawnWidening);
        }
        else
        {
            binding.SetDrawZoom(sonar, real / drawnWidening);
        }
    }

    public void AfterSteering() => RestorePending();

    public void DrawSonar(SpriteBatch spriteBatch, object sonar, Rectangle rect)
    {
        if (binding is null)
        {
            return;
        }
        // The view as the game just drew it (widened or not), before the real scale comes back. The real zoom comes back
        // even if reading the view fails: a widened zoom left behind would also widen the pings and what AI hears.
        Viewport view;
        try
        {
            view = binding.ViewportOf(sonar, rect);
        }
        finally
        {
            RestorePending();
        }
        shownRect = rect;
        shownAt = Timing.TotalTime;

        Character? me = Character.Controlled;
        // The overlay is part of the instrument: no power, no picture.
        if (me is null || sonar is not Barotrauma.Items.Components.Powered { HasPower: true } powered || powered.Item.Condition <= 0f)
        {
            return;
        }
        context.Scene.Refresh(me, context.SceneFocus, Timing.TotalTime);
        bool previous = Draw.NonPremultiplied;
        Draw.NonPremultiplied = binding.LeftNonPremultiplied(sonar);
        try
        {
            string metres = Localization.Texts.Get("unit.meters");
            TacticalRenderer.Draw(spriteBatch, context.Scene, view,
                new TacticalLayers(Terrain: true, Rooms: false, Outlines: true, Contacts: true, Objectives: true, SelfMarker: false, HostileLabels: true, Trails: true, TerrainFill: true),
                context.TextCache, metres);
            if (widening > 1.001f)
            {
                // The radius shown, so a widened display is never mistaken for the instrument's own range.
                float s = Draw.Scale;
                var (label, size) = context.TextCache.Number(metres, (int)MathF.Round(view.Radius / view.Scale / 100f));
                Draw.Text(spriteBatch, GUIStyle.SmallFont, label, view.ScreenCenter + new Vector2(0f, view.Radius - 8f * s), Theme.Ink * 0.8f, new Vector2(0.5f, 1f), size);
            }
        }
        finally
        {
            Draw.NonPremultiplied = previous;
        }
    }

    /// <summary>The widest the display may go: the settings' radius over the instrument's own range.</summary>
    private float MostWidening(object sonar)
    {
        float range = binding!.Range(sonar);
        return range <= 0f ? 1f : MathF.Max(1f, context.Settings.Current.Sonar.RangeMeters * 100f / range);
    }

    private void RestorePending()
    {
        if (restoreSonar is null)
        {
            return;
        }
        object sonar = restoreSonar;
        restoreSonar = null;
        binding?.Restore(sonar, restoreZoom);
    }
}
