using System.Globalization;
using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Core.Settings;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Interface;

/// <summary>
/// One option changed in play with a click: a switch, a value stepped forward or back, an action, a slider over
/// <paramref name="Steps"/> (dragged, or stepped with a click on its label), or a key (<paramref name="Binding"/>: a click,
/// then the key).
/// </summary>
internal sealed record QuickOption(string Key, Func<ModSettings, bool>? Get = null, Action<ModSettings, bool>? Set = null,
    Func<ModSettings, string>? Value = null, Action<ModSettings, int>? Step = null, Action? Act = null,
    float[]? Steps = null, Func<ModSettings, float>? Number = null, Action<ModSettings, float>? SetNumber = null, KeyBinding? Binding = null);

/// <summary>
/// The options the player changes in play, by section, and how each one's control is drawn: a switch, a value between
/// chevrons, or a bracketed action (the Forgive button, red while someone holds a grudge). Changes go to the settings,
/// written a moment later.
/// </summary>
internal sealed class QuickOptions(ClientContext context)
{
    /// <summary>A section: its title's text key and its options.</summary>
    internal readonly record struct Section(string Title, QuickOption[] Options);

    /// <summary>A slider's track, pixels at the overlay's scale.</summary>
    private const float TrackWidth = 120f;

    private readonly Dictionary<float, string> zooms = [];
    private readonly Dictionary<float, string> pixels = [];
    private Section[]? sections;

    /// <summary>The key options' waiting for a key.</summary>
    public QuickKeys Keys { get; } = new(context);

    public Section[] Sections => sections ??=
    [
        new("settings.section.aim",
        [
            Switch("settings.aim.predict", s => s.Aim.Predict, (s, v) => s.Aim.Predict = v),
            new("settings.aim.targets", Value: s => context.Texts.Get(TargetKey(s.Aim.Targets)),
                Step: (s, d) => s.Aim.Targets = Steps.Cycle(Enum.GetValues<TargetFilter>(), s.Aim.Targets, d)),
            new("settings.aim.reach", Value: s => context.Texts.Get(ReachKey(s.Aim.Reach)),
                Step: (s, d) => s.Aim.Reach = Steps.Cycle(Enum.GetValues<PredictionReach>(), s.Aim.Reach, d)),
            Switch("settings.aim.trajectory", s => s.Aim.ShowTrajectory, (s, v) => s.Aim.ShowTrajectory = v),
            Switch("settings.aim.handLine", s => s.Aim.HandLine, (s, v) => s.Aim.HandLine = v),
            Switch("settings.aim.brackets", s => s.Aim.Brackets, (s, v) => s.Aim.Brackets = v),
            new("settings.aim.zoom", Value: s => Zoom(s.Aim.WeaponZoom), Step: (s, d) => s.Aim.WeaponZoom = Steps.Cycle(AimSettings.WeaponZoomSteps, s.Aim.WeaponZoom, d)),
            new("settings.aim.handZoom", Value: s => Zoom(s.Aim.HandZoom), Step: (s, d) => s.Aim.HandZoom = Steps.Cycle(AimSettings.HandZoomSteps, s.Aim.HandZoom, d)),
        ]),
        new("settings.key.lock",
        [
            new("quick.lock.key", Binding: KeyBindings.Lock),
            Switch("settings.aim.lockAlways", s => s.Aim.LockAlwaysOn, (s, v) => s.Aim.LockAlwaysOn = v),
            Slider("settings.aim.lockRadius", AimSettings.LockRadiusSteps, s => s.Aim.LockRadius, (s, v) => s.Aim.LockRadius = v),
            Slider("settings.aim.turretLockRadius", AimSettings.LockRadiusSteps, s => s.Aim.TurretLockRadius, (s, v) => s.Aim.TurretLockRadius = v),
        ]),
        new("quick.section.sight",
        [
            Switch("settings.hud.tracers", s => s.Hud.Tracers, (s, v) => s.Hud.Tracers = v),
            Switch("settings.hud.grenades", s => s.Hud.Grenades, (s, v) => s.Hud.Grenades = v),
            Switch("settings.hud.doors", s => s.Hud.Doors, (s, v) => s.Hud.Doors = v),
            Switch("settings.hud.arrows", s => s.Hud.ThreatArrows, (s, v) => s.Hud.ThreatArrows = v),
        ]),
        new("settings.section.map",
        [
            Switch("settings.sonar.enhanced", s => s.Sonar.Enhanced, (s, v) => s.Sonar.Enhanced = v),
            new("settings.map.corner", Value: s => context.Texts.Get(CornerKey(s.Map.Corner)),
                Step: (s, d) => s.Map.Corner = Steps.Cycle(Enum.GetValues<ScreenCorner>(), s.Map.Corner, d)),
        ]),
        new("quick.section.hostility",
        [
            // Allies turned hostile by blows are forgiven at once (alone), or by the server.
            new("hostility.reset", Value: _ => context.Hud.Texts.Number(context.Texts.Get("hostility.reset.button"), context.Relations.Grudges).Text, Act: Forgive),
        ]),
        new("quick.section.mod",
        [
            // What the console's 'barohaka reset' does, for a player who has no console on a server.
            new("quick.retry", Value: _ => context.Hud.Texts.Number(context.Texts.Get("quick.retry.button"), context.Stopped).Text, Act: context.RetryStopped),
        ]),
    ];

    private static QuickOption Switch(string key, Func<ModSettings, bool> get, Action<ModSettings, bool> set) => new(key, get, set);

    private QuickOption Slider(string key, float[] steps, Func<ModSettings, float> get, Action<ModSettings, float> set) =>
        new(key, Value: s => Pixels(get(s)), Step: (s, d) => set(s, steps[Math.Clamp(Nearest(steps, get(s)) + d, 0, steps.Length - 1)]),
            Steps: steps, Number: get, SetNumber: set);

    private static int Nearest(float[] steps, float value)
    {
        int best = 0;
        for (int i = 1; i < steps.Length; i++)
        {
            best = MathF.Abs(steps[i] - value) < MathF.Abs(steps[best] - value) ? i : best;
        }
        return best;
    }

    private string Pixels(float value)
    {
        if (!pixels.TryGetValue(value, out string? text))
        {
            pixels[value] = text = value.ToString(CultureInfo.InvariantCulture) + " px";
        }
        return text;
    }

    /// <summary>A slider's track, its ends' x, for a control whose right edge is at <paramref name="right"/>.</summary>
    public (float From, float To) Track(QuickOption option, float right, float s)
    {
        float to = right - ValueWidth(option) - 12f * s;
        return (to - TrackWidth * s, to);
    }

    /// <summary>The slider set to the step nearest <paramref name="x"/> on its track (a drag); nothing written when it is already there.</summary>
    public void SlideTo(QuickOption option, float x, (float From, float To) track)
    {
        float[] steps = option.Steps!;
        float at = Math.Clamp((x - track.From) / (track.To - track.From), 0f, 1f);
        float value = steps[(int)MathF.Round(at * (steps.Length - 1))];
        if (value != option.Number!(context.Settings))
        {
            context.ChangeSettings(settings => option.SetNumber!(settings, value));
        }
    }

    /// <summary>The widest of a slider's values, so its track does not move as the value changes.</summary>
    private float ValueWidth(QuickOption option)
    {
        float widest = 0f;
        foreach (float step in option.Steps!)
        {
            widest = MathF.Max(widest, context.Hud.Texts.Measure(Pixels(step)).X);
        }
        return widest;
    }

    private static string ReachKey(PredictionReach reach) => reach == PredictionReach.Sight ? "settings.aim.reach.Sight" : "settings.aim.reach.Projectile";

    private static string TargetKey(TargetFilter filter) => filter switch
    {
        TargetFilter.HostileAndNeutral => "settings.aim.targets.HostileAndNeutral",
        TargetFilter.All => "settings.aim.targets.All",
        _ => "settings.aim.targets.Hostile",
    };

    private static string CornerKey(ScreenCorner corner) => corner switch
    {
        ScreenCorner.TopLeft => "settings.corner.TopLeft",
        ScreenCorner.BottomLeft => "settings.corner.BottomLeft",
        ScreenCorner.BottomRight => "settings.corner.BottomRight",
        _ => "settings.corner.TopRight",
    };

    private string Zoom(float zoom)
    {
        if (zoom <= 1f)
        {
            return context.Texts.Get("settings.aim.zoom.default");
        }
        if (!zooms.TryGetValue(zoom, out string? text))
        {
            zooms[zoom] = text = zoom.ToString(CultureInfo.InvariantCulture) + "×";
        }
        return text;
    }

    private void Forgive()
    {
        context.Forgive();
        GUI.AddMessage(context.Texts.Get("hostility.cleared"), Theme.Friendly, 3f);
    }

    /// <summary>A click on <paramref name="option"/>: a switch flips, a value steps (1 forward, -1 back), an action runs, a key waits for a key.</summary>
    public void Click(QuickOption option, int direction)
    {
        if (option.Binding is not null)
        {
            Keys.Click(option, direction);
            return;
        }
        if (option.Act is { } act)
        {
            act();
            return;
        }
        context.ChangeSettings(settings =>
        {
            if (option.Set is not null)
            {
                option.Set(settings, !option.Get!(settings));
            }
            else
            {
                option.Step!(settings, direction);
            }
        });
    }

    /// <summary>How wide the option's control is drawn, pixels.</summary>
    public float ControlWidth(QuickOption option, ModSettings settings, float s) =>
        option.Binding is not null ? context.Hud.Texts.Measure(Keys.Text(option)).X + 16f * s
        : option.Get is not null ? 30f * s
        : option.Steps is not null ? ValueWidth(option) + (TrackWidth + 12f) * s
        : context.Hud.Texts.Measure(option.Value!(settings)).X + (option.Act is not null ? 12f : 26f) * s;

    /// <summary>The option's control, its right edge at <paramref name="right"/>, centred on <paramref name="middle"/>.</summary>
    public void DrawControl(SpriteBatch sb, Pen pen, QuickOption option, ModSettings settings, float right, float middle, float s, float width)
    {
        TextCache text = context.Hud.Texts;
        if (option.Get is not null)
        {
            // A switch: a track with a knob, green and right when on, dim and left when off.
            bool on = option.Get(settings);
            Vector2 min = new(right - 30f * s, middle - 7f * s), max = new(right, middle + 7f * s);
            pen.Fill(sb, min, max, on ? Theme.Friendly * 0.35f : Theme.Ink * 0.1f);
            pen.Brackets(sb, min, max, 4f * s, on ? Theme.Friendly : Theme.Ink * 0.45f, width);
            pen.Dot(sb, on ? new Vector2(max.X - 7f * s, middle) : new Vector2(min.X + 7f * s, middle), 8f * s, on ? Theme.Friendly : Theme.Ink * 0.55f);
        }
        else if (option.Binding is { } binding)
        {
            // A key: its chord in brackets, amber while it waits for a key, red when another action has it too.
            string label = Keys.Text(option);
            Vector2 size = text.Measure(label);
            bool waiting = Keys.Capturing == option;
            Color tint = waiting ? Theme.Lock * (0.65f + 0.35f * MathF.Sin((float)Timing.TotalTime * 6f)) : QuickKeys.Repeated(binding, settings) ? Theme.Hostile : Theme.Ink * 0.85f;
            var min = new Vector2(right - size.X - 16f * s, middle - size.Y / 2f - 4f * s);
            var max = new Vector2(right, middle + size.Y / 2f + 4f * s);
            pen.Brackets(sb, min, max, 4f * s, tint, width);
            pen.Text(sb, GUIStyle.SmallFont, label, new Vector2((min.X + max.X) / 2f, middle), tint, new Vector2(0.5f, 0.5f), size);
        }
        else if (option.Steps is { } steps)
        {
            // A slider: a track with a notch per step, lit up to the knob, and the value at its right.
            var (from, to) = Track(option, right, s);
            int at = Nearest(steps, option.Number!(settings));
            float knob = from + (to - from) * at / (steps.Length - 1);
            pen.Line(sb, new Vector2(from, middle), new Vector2(to, middle), Theme.Ink * 0.25f, width, shadow: false);
            pen.Line(sb, new Vector2(from, middle), new Vector2(knob, middle), Theme.Lock * 0.8f, width * 1.6f, shadow: false);
            for (int i = 0; i < steps.Length; i++)
            {
                float x = from + (to - from) * i / (steps.Length - 1);
                pen.Line(sb, new Vector2(x, middle - 3f * s), new Vector2(x, middle + 3f * s), (i <= at ? Theme.Lock : Theme.Ink) * 0.5f, width, shadow: false);
            }
            pen.Dot(sb, new Vector2(knob, middle), 10f * s, Theme.Lock);
            string value = option.Value!(settings);
            pen.Text(sb, GUIStyle.SmallFont, value, new Vector2(right, middle), Theme.Lock, new Vector2(1f, 0.5f), text.Measure(value));
        }
        else if (option.Act is not null)
        {
            string label = option.Value!(settings);
            Vector2 size = text.Measure(label);
            Color tint = (option.Key == "quick.retry" ? context.Stopped : context.Relations.Grudges) > 0 ? Theme.Hostile : Theme.Ink * 0.6f;
            var min = new Vector2(right - size.X - 12f * s, middle - size.Y / 2f - 3f * s);
            var max = new Vector2(right, middle + size.Y / 2f + 3f * s);
            pen.Brackets(sb, min, max, 4f * s, tint, width);
            pen.Text(sb, GUIStyle.SmallFont, label, new Vector2((min.X + max.X) / 2f, middle), tint, new Vector2(0.5f, 0.5f), size);
        }
        else
        {
            string value = option.Value!(settings);
            Vector2 size = text.Measure(value);
            pen.Chevron(sb, new Vector2(right, middle), Vector2.UnitX, 4f * s, Theme.Ink * 0.6f, width);
            pen.Text(sb, GUIStyle.SmallFont, value, new Vector2(right - 10f * s, middle), Theme.Lock, new Vector2(1f, 0.5f), size);
            pen.Chevron(sb, new Vector2(right - 16f * s - size.X, middle), -Vector2.UnitX, 4f * s, Theme.Ink * 0.6f, width);
        }
    }
}
