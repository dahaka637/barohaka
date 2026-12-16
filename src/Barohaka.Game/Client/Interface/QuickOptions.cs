using System.Globalization;
using Barohaka.Core.Settings;
using Barohaka.Localization;
using Barohaka.Rendering;
using Barohaka.Runtime;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Interface;

/// <summary>
/// One option changed in play with a click: a switch (<see cref="Get"/>/<see cref="Set"/>), a value stepped forward or
/// back (<see cref="Value"/>/<see cref="Step"/>), or an action (<see cref="Act"/>, <see cref="Value"/> its label).
/// </summary>
internal sealed record QuickOption(string Key, Func<BarohakaSettings, bool>? Get = null, Action<BarohakaSettings, bool>? Set = null,
    Func<BarohakaSettings, string>? Value = null, Action<BarohakaSettings, int>? Step = null, Action? Act = null);

/// <summary>
/// The options the player changes in play, by section, shared by the quick options window (F4 with the free camera off)
/// and the free camera's menu, and how each one's control is drawn: a switch, a value between chevrons, or a bracketed
/// action. Changes are saved like the settings tab's.
/// </summary>
internal sealed class QuickOptions(ClientContext context)
{
    /// <summary>A section: its title's text key and its options.</summary>
    internal readonly record struct Section(string Title, QuickOption[] Options);

    private Section[]? sections;

    public Section[] Sections => sections ??=
    [
        new("settings.section.aim",
        [
            Switch("settings.aim.predict", s => s.Aim.Predict, (s, v) => s.Aim.Predict = v),
            Switch("settings.aim.lockAlways", s => s.Aim.LockAlwaysOn, (s, v) => s.Aim.LockAlwaysOn = v),
            new("settings.aim.targets", Value: s => Texts.Get($"settings.aim.targets.{s.Aim.Targets}"),
                Step: (s, d) => s.Aim.Targets = Steps.Cycle(Enum.GetValues<TargetFilter>(), s.Aim.Targets, d)),
            Switch("settings.aim.trajectory", s => s.Aim.ShowTrajectory, (s, v) => s.Aim.ShowTrajectory = v),
            Switch("settings.aim.handLine", s => s.Aim.HandLine, (s, v) => s.Aim.HandLine = v),
            new("settings.aim.zoom", Value: s => s.Aim.WeaponZoom <= 1f ? Texts.Get("settings.aim.zoom.default") : $"{s.Aim.WeaponZoom.ToString(CultureInfo.InvariantCulture)}×",
                Step: (s, d) => s.Aim.WeaponZoom = Steps.Cycle(AimSettings.WeaponZoomSteps, s.Aim.WeaponZoom, d)),
            new("settings.aim.handZoom", Value: s => s.Aim.HandZoom <= 1f ? Texts.Get("settings.aim.zoom.default") : $"{s.Aim.HandZoom.ToString(CultureInfo.InvariantCulture)}×",
                Step: (s, d) => s.Aim.HandZoom = Steps.Cycle(AimSettings.HandZoomSteps, s.Aim.HandZoom, d)),
        ]),
        new("quick.section.sight",
        [
            new("settings.camera.sight", Value: s => Texts.Get($"settings.camera.sight.{s.Camera.Sight}"),
                Step: (s, d) => s.Camera.Sight = Steps.Cycle(SightModes, s.Camera.Sight, d)),
            Switch("settings.hud.tracers", s => s.Hud.Tracers, (s, v) => s.Hud.Tracers = v),
            Switch("settings.hud.grenades", s => s.Hud.Grenades, (s, v) => s.Hud.Grenades = v),
            Switch("settings.hud.arrows", s => s.Hud.ThreatArrows, (s, v) => s.Hud.ThreatArrows = v),
#if SPECIAL
            Switch("settings.hud.traitors", s => s.Hud.Traitors, (s, v) => s.Hud.Traitors = v),
#endif
        ]),
        new("settings.section.map",
        [
            Switch("settings.sonar.enhanced", s => s.Sonar.Enhanced, (s, v) => s.Sonar.Enhanced = v),
            new("settings.map.corner", Value: s => Texts.Get($"settings.corner.{s.Map.Corner}"),
                Step: (s, d) => s.Map.Corner = Steps.Cycle(Enum.GetValues<ScreenCorner>(), s.Map.Corner, d)),
        ]),
        new("quick.section.hostility",
        [
            // Allies turned hostile by blows (and provoked NPCs) are forgiven at once.
            new("hostility.reset", Value: _ => context.TextCache.Number(Texts.Get("hostility.reset.button"), context.Hostility.Grudges).Text, Act: Forgive),
        ]),
    ];

#if SPECIAL
    /// <summary>The free camera's pan speed: in its own menu only.</summary>
    public QuickOption CameraSpeed { get; } = new("settings.camera.speed", Value: s => $"{s.Camera.Speed.ToString(CultureInfo.InvariantCulture)}×",
        Step: (s, d) => s.Camera.Speed = Steps.Cycle(CameraSettings.SpeedSteps, s.Camera.Speed, d));

    // Full light is the special edition's (docs/adr/0015).
    private static readonly SightMode[] SightModes = Enum.GetValues<SightMode>();
#else
    // Two sight modes in the public edition (docs/adr/0015).
    private static readonly SightMode[] SightModes = [SightMode.Normal, SightMode.NightVision];
#endif

    private static QuickOption Switch(string key, Func<BarohakaSettings, bool> get, Action<BarohakaSettings, bool> set) => new(key, get, set);

    private void Forgive()
    {
        context.Hostility.Forgive();
        GUI.AddMessage(Texts.Get("hostility.cleared"), Theme.Friendly, 3f);
    }

    /// <summary>A click on <paramref name="option"/>: a switch flips, a value steps (1 forward, -1 back), an action runs.</summary>
    public void Click(QuickOption option, int direction)
    {
        if (option.Act is { } act)
        {
            act();
            return;
        }
        context.Settings.Update(settings =>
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

    /// <summary>How wide the option's control is drawn (<see cref="DrawControl"/>), pixels.</summary>
    public float ControlWidth(QuickOption option, BarohakaSettings settings, float s) =>
        option.Get is not null ? 30f * s
        : context.TextCache.Measure(option.Value!(settings)).X + (option.Act is not null ? 12f : 26f) * s;

    /// <summary>The option's control, its right edge at <paramref name="right"/>, centred on <paramref name="middle"/>.</summary>
    public void DrawControl(SpriteBatch sb, QuickOption option, BarohakaSettings settings, float right, float middle, float s, float width)
    {
        if (option.Get is not null)
        {
            DrawSwitch(sb, new Vector2(right - 30f * s, middle), option.Get(settings), s, width);
        }
        else if (option.Act is not null)
        {
            // An action: its label as a small bracketed button, red while there is something to undo.
            string label = option.Value!(settings);
            Vector2 size = context.TextCache.Measure(label);
            Color tint = context.Hostility.Grudges > 0 ? Theme.Hostile : Theme.Ink * 0.6f;
            var min = new Vector2(right - size.X - 12f * s, middle - size.Y / 2f - 3f * s);
            var max = new Vector2(right, middle + size.Y / 2f + 3f * s);
            Draw.Brackets(sb, min, max, 4f * s, tint, width);
            Draw.Text(sb, GUIStyle.SmallFont, label, new Vector2((min.X + max.X) / 2f, middle), tint, new Vector2(0.5f, 0.5f), size);
        }
        else
        {
            string value = option.Value!(settings);
            Vector2 size = context.TextCache.Measure(value);
            Draw.Chevron(sb, new Vector2(right, middle), Vector2.UnitX, 4f * s, Theme.Ink * 0.6f, width);
            Draw.Text(sb, GUIStyle.SmallFont, value, new Vector2(right - 10f * s, middle), Theme.Lock, new Vector2(1f, 0.5f), size);
            Draw.Chevron(sb, new Vector2(right - 16f * s - size.X, middle), -Vector2.UnitX, 4f * s, Theme.Ink * 0.6f, width);
        }
    }

    /// <summary>A switch: a rounded track (a bar here) with a knob, green and right when on, dim and left when off.</summary>
    private static void DrawSwitch(SpriteBatch sb, Vector2 left, bool on, float s, float width)
    {
        Vector2 min = left - new Vector2(0f, 7f * s), max = left + new Vector2(30f * s, 7f * s);
        Draw.Fill(sb, min, max, on ? Theme.Friendly * 0.35f : Theme.Ink * 0.1f);
        Draw.Brackets(sb, min, max, 4f * s, on ? Theme.Friendly : Theme.Ink * 0.45f, width);
        Vector2 knob = on ? new Vector2(max.X - 7f * s, left.Y) : new Vector2(min.X + 7f * s, left.Y);
        Draw.Dot(sb, knob, 8f * s, on ? Theme.Friendly : Theme.Ink * 0.55f);
    }
}
