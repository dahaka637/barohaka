using System.Globalization;
using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Core.Settings;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Interface;

/// <summary>One option changed in play with a click: a switch, a value stepped forward or back, or an action.</summary>
internal sealed record QuickOption(string Key, Func<ModSettings, bool>? Get = null, Action<ModSettings, bool>? Set = null,
    Func<ModSettings, string>? Value = null, Action<ModSettings, int>? Step = null, Action? Act = null);

/// <summary>
/// The options the player changes in play, by section, and how each one's control is drawn: a switch, a value between
/// chevrons, or a bracketed action (the Forgive button, red while someone holds a grudge). Changes go to the settings,
/// written a moment later.
/// </summary>
internal sealed class QuickOptions(ClientContext context)
{
    /// <summary>A section: its title's text key and its options.</summary>
    internal readonly record struct Section(string Title, QuickOption[] Options);

    private readonly Dictionary<float, string> zooms = [];
    private Section[]? sections;

    public Section[] Sections => sections ??=
    [
        new("settings.section.aim",
        [
            Switch("settings.aim.predict", s => s.Aim.Predict, (s, v) => s.Aim.Predict = v),
            Switch("settings.aim.lockAlways", s => s.Aim.LockAlwaysOn, (s, v) => s.Aim.LockAlwaysOn = v),
            new("settings.aim.targets", Value: s => context.Texts.Get(TargetKey(s.Aim.Targets)),
                Step: (s, d) => s.Aim.Targets = Steps.Cycle(Enum.GetValues<TargetFilter>(), s.Aim.Targets, d)),
            Switch("settings.aim.trajectory", s => s.Aim.ShowTrajectory, (s, v) => s.Aim.ShowTrajectory = v),
            Switch("settings.aim.handLine", s => s.Aim.HandLine, (s, v) => s.Aim.HandLine = v),
            new("settings.aim.zoom", Value: s => Zoom(s.Aim.WeaponZoom), Step: (s, d) => s.Aim.WeaponZoom = Steps.Cycle(AimSettings.WeaponZoomSteps, s.Aim.WeaponZoom, d)),
            new("settings.aim.handZoom", Value: s => Zoom(s.Aim.HandZoom), Step: (s, d) => s.Aim.HandZoom = Steps.Cycle(AimSettings.HandZoomSteps, s.Aim.HandZoom, d)),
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

    /// <summary>A click on <paramref name="option"/>: a switch flips, a value steps (1 forward, -1 back), an action runs.</summary>
    public void Click(QuickOption option, int direction)
    {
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
        option.Get is not null ? 30f * s : context.Hud.Texts.Measure(option.Value!(settings)).X + (option.Act is not null ? 12f : 26f) * s;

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
