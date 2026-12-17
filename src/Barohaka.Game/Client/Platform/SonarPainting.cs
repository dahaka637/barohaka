using Barohaka.Client.Platform.Bindings;
using Barohaka.Core.Runtime;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Platform;

/// <summary>
/// The sonar hooks' side of the runtime (<see cref="Hooks.SonarHooks"/>, ADR 0024). The game draws the sonar from its
/// zoom field; to show it wider than the instrument, the zoom is written for one pass and put back. This is the one
/// place that writes and puts it back: a write in a prefix, the put-back in the finalizer of the same call (which runs
/// even when the game's method throws), so no path leaves the value changed. The game sends the zoom to the server only
/// from its update (Sonar.ClientEventWrite, queued in UpdateHUDComponentSpecific), never during these draw and input
/// passes, so what it sends is always the real zoom.
/// </summary>
internal sealed class SonarPainting(FeatureHost host, Func<bool> alive)
{
    private Feature? painter;
    private object? pending, current;
    private float realZoom, widening = 1f, drawnWidening = 1f;
    private SpriteBatch? batch;
    private Rectangle rect;
    private SubmarineEncounterMission? mission;
    private IEnumerable<(LocalizedString Label, Vector2 Position)>? labels;

    public void Add(Feature feature)
    {
        if (feature is ISonarPainter)
        {
            painter = feature;
        }
    }

    /// <summary>DrawSonar prefix: the display widened for this pass, when the painter asks.</summary>
    public void BeforeDraw(object sonar)
    {
        PutBack();
        drawnWidening = 1f;
        if (!Ready() || !SonarBindings.Complete)
        {
            return;
        }
        current = sonar;
        widening = 1f;
        host.Run(painter!, this, static (f, p) => p.widening = ((ISonarPainter)f).WideningFor(p.current!));
        if (widening > 1.001f)
        {
            Write(sonar, SonarBindings.Zoom(sonar) / widening, scaleOnly: false);
            drawnWidening = widening;
        }
    }

    /// <summary>DrawSonar postfix: the overlay, over the view as the game just drew it (still widened).</summary>
    public void AfterDraw(SpriteBatch spriteBatch, object sonar, Rectangle area)
    {
        if (!Ready() || !SonarBindings.Complete)
        {
            return;
        }
        (batch, current, rect) = (spriteBatch, sonar, area);
        host.Run(painter!, this, static (f, p) =>
        {
            var (center, scale, radius) = SonarBindings.View(p.current!);
            ((ISonarPainter)f).DrawSonar(p.batch!, p.current!, p.rect, center, scale, radius);
        });
        batch = null;
    }

    /// <summary>
    /// The navigation terminal reads the sonar's scale to place its maintain-position mark (drawing) and its zoom to turn a
    /// click into a world position (input): on a widened display both get what the player sees.
    /// </summary>
    public void BeforeSteering(Steering steering, bool drawing)
    {
        PutBack();
        if (drawnWidening > 1.001f && SonarBindings.Complete && SonarBindings.SonarOf(steering.Item) is { } sonar && sonar == current)
        {
            Write(sonar, SonarBindings.Zoom(sonar) / drawnWidening, scaleOnly: drawing);
        }
    }

    /// <summary>Every finalizer: the real zoom and scale back.</summary>
    public void PutBack()
    {
        if (pending is not { } sonar)
        {
            return;
        }
        pending = null;
        SonarBindings.Restore(sonar, realZoom);
    }

    public void SonarLabels(SubmarineEncounterMission encounter, ref IEnumerable<(LocalizedString Label, Vector2 Position)> marks)
    {
        if (!Ready())
        {
            return;
        }
        (mission, labels) = (encounter, marks);
        host.Run(painter!, this, static (f, p) => ((ISonarPainter)f).SonarLabels(p.mission!, ref p.labels!));
        marks = labels!;
        (mission, labels) = (null, null);
    }

    /// <summary>A new display (or none): it starts at the instrument's own range.</summary>
    public void Forget() => (current, drawnWidening) = (null, 1f);

    /// <summary>The zoom (or only the scale derived from it) the pass sees; the real one kept for <see cref="PutBack"/>.</summary>
    private void Write(object sonar, float zoom, bool scaleOnly)
    {
        (pending, realZoom) = (sonar, SonarBindings.Zoom(sonar));
        if (scaleOnly)
        {
            SonarBindings.SetScaleOnly(sonar, zoom);
        }
        else
        {
            SonarBindings.SetDrawZoom(sonar, zoom);
        }
    }

    private bool Ready() => alive() && painter is not null;
}
