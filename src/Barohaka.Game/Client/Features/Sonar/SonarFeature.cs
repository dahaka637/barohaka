using Barohaka.Client.Platform;
using Barohaka.Client.Platform.Bindings;
using Barohaka.Client.Platform.Input;
using Barohaka.Client.Presentation;
using Barohaka.Client.Presentation.Tactical;
using Barohaka.Core.Layout;
using Barohaka.Core.Runtime;
using Barohaka.Core.Settings;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Viewport = Barohaka.Client.Presentation.Tactical.Viewport;

namespace Barohaka.Client.Features.Sonar;

/// <summary>
/// The tactical picture over the sonar display (S1, an option): crisp terrain without waiting for a ping, hulls and
/// characters by relation, zones, trails and objectives, hostile submarines named with their distance, inside the game's
/// own sonar pass, clipped to its disc, at its zoom; only with power. Wider than the instrument: with the zoom slider at
/// its widest, the wheel keeps zooming out to the settings' radius (<see cref="SonarWidening"/>; the game's zoom written
/// for the pass and put back in one place, <see cref="SonarPainting"/>), the radius shown. An encounter's rough marks
/// give way to one where its submarine really is.
/// </summary>
internal sealed class SonarFeature(ClientContext context) : Feature, ITicked, ISonarPainter
{
    private const float WheelNotch = 120f;

    private readonly SonarWidening widening = new();
    private readonly Dictionary<SubmarineEncounterMission, (LocalizedString, Vector2)[]> marks = [];
    private TacticalRenderer? renderer;
    private object? shown;
    private Rectangle shownRect;
    private double shownAt = double.NegativeInfinity;

    public override string Name => "sonar";

    public override bool IsWanted(ModSettings settings) => settings.Sonar.Enhanced && SonarBindings.Complete;

    protected internal override void OnDisable()
    {
        Forget();
        marks.Clear(); // off across a round change, it would hold the last round's missions
    }

    protected internal override void OnRoundChanged()
    {
        Forget();
        marks.Clear();
    }

    /// <summary>The last round's sonar let go (kept, it would hold its submarine through the next round).</summary>
    private void Forget()
    {
        shown = null;
        widening.Restart();
    }

    public void Tick(ClientContext context, float deltaTime)
    {
        if (shown is null || Timing.TotalTime - shownAt > 0.25)
        {
            return;
        }
        float most = MostWidening(shown);
        float wheel = PlayerInput.ScrollWheelSpeed;
        if (wheel != 0f && shownRect.Contains(PlayerInput.MousePosition) && !InputGuard.MenuOrUnfocused
            && widening.Wheel(wheel / WheelNotch, SonarBindings.Zoom(shown) <= 1.001f, most))
        {
            SonarBindings.ResetZoom(shown); // zooming in from a widened view narrows it first; the game moved its slider too
        }
        widening.Ease(deltaTime, most);
    }

    public float WideningFor(object sonar)
    {
        if (sonar != shown)
        {
            shown = sonar; // another display (or the first): the instrument's own range
            widening.Restart();
        }
        return widening.Widened ? widening.Shown : 1f;
    }

    public void DrawSonar(SpriteBatch sb, object sonar, Rectangle rect, Vector2 center, float scale, float radius)
    {
        (shownRect, shownAt) = (rect, Timing.TotalTime);
        // Part of the instrument: no power, no picture.
        if (Character.Controlled is not { } me || sonar is not Powered { HasPower: true } powered || powered.Item.Condition <= 0f)
        {
            return;
        }
        HudFrame hud = context.Hud;
        context.Tactical.Refresh(me, me.WorldPosition, Timing.TotalTime);
        var view = new Viewport(center, scale, rect.Center.ToVector2(), new Vector2(radius), ViewportShape.Circle);
        string metres = context.Texts.Get("unit.meters");
        renderer ??= new TacticalRenderer(hud.Pen, context.Texts);
        renderer.Draw(sb, context.Tactical, context.Rounds, context.Hazards, view,
            new TacticalLayers(Terrain: true, Rooms: false, Outlines: true, Contacts: true, Objectives: true, SelfMarker: false, HostileLabels: true, Trails: true, TerrainFill: true),
            hud.Texts, metres);
        if (widening.Widened)
        {
            // The radius shown, so a widened display is never mistaken for the instrument's own range.
            float s = hud.Scale;
            var (label, size) = hud.Texts.Number(metres, (int)MathF.Round(view.Radius / view.Scale / 100f));
            hud.Pen.Text(sb, GUIStyle.SmallFont, label, view.ScreenCenter + new Vector2(0f, view.Radius - 8f * s), Theme.Ink * 0.8f, new Vector2(0.5f, 1f), size);
        }
    }

    /// <summary>
    /// Out of sonar range, a pirate-like encounter marks its submarine only roughly (where it patrols, or where it was last
    /// seen); with this sonar, which shows submarines as they are, those guesses give way to one mark where it really is.
    /// </summary>
    public void SonarLabels(SubmarineEncounterMission mission, ref IEnumerable<(LocalizedString Label, Vector2 Position)> labels)
    {
        if (mission.EncounterType == EncounterType.Transport || mission.MissionSub is not { Removed: false } sub
            || !MissionBindings.GuessesItsSubmarine(mission) || !labels.Any())
        {
            return;
        }
        if (!marks.TryGetValue(mission, out var one))
        {
            marks[mission] = one = new (LocalizedString, Vector2)[1];
        }
        one[0] = (mission.Prefab.SonarLabel, sub.WorldPosition);
        labels = one;
    }

    /// <summary>The widest the display may go: the settings' radius over the instrument's own range.</summary>
    private float MostWidening(object sonar)
    {
        float range = SonarBindings.Range(sonar);
        return range <= 0f ? 1f : MathF.Max(1f, context.Settings.Sonar.RangeMeters * 100f / range);
    }
}
