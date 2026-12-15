using Barohaka.Core.Settings;
using Barohaka.Localization;
using Barohaka.Rendering;
using Barohaka.Runtime;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.FreeCamera;

/// <summary>
/// The free camera's bar at the top of the screen: its name and keys, and a chevron that opens the quick options under it
/// (switches and values the player changes while looking around, saved like the settings tab). Drawn in the mod's own
/// style; a click on a value moves forward, a right click back. The game's GUI under it gets no clicks (a transparent
/// frame covers it, see <see cref="AddToGuiUpdateList"/>).
/// </summary>
internal sealed class FreeCameraMenu(ClientContext context)
{
    private const float Width = 380f, BarHeight = 46f, RowHeight = 28f, Pad = 12f;

    private bool open;
    private int hovered = -1;
    private bool barHovered;
    private GUIFrame? shield;
    private int textVersion = -1;
    private string title = "", hint = "", defaultZoom = "";

    /// <summary>A switch (Get/Set), a value stepped by clicks (Value/Step), or an action (Act, with Value as its label).</summary>
    private readonly record struct Row(string Key, Func<BarohakaSettings, bool>? Get, Action<BarohakaSettings, bool>? Set, Func<BarohakaSettings, string>? Value, Action<BarohakaSettings, int>? Step, Action? Act = null);

    private Row[]? rows;

    private Row[] Rows => rows ??=
    [
        new("settings.camera.sight", null, null,
            s => Texts.Get($"settings.camera.sight.{s.Camera.Sight}"),
            (s, d) => s.Camera.Sight = Steps.Cycle(Enum.GetValues<SightMode>(), s.Camera.Sight, d)),
        new("settings.sonar.enhanced", s => s.Sonar.Enhanced, (s, v) => s.Sonar.Enhanced = v, null, null),
        new("settings.aim.predict", s => s.Aim.Predict, (s, v) => s.Aim.Predict = v, null, null),
        new("settings.aim.trajectory", s => s.Aim.ShowTrajectory, (s, v) => s.Aim.ShowTrajectory = v, null, null),
        new("settings.aim.handLine", s => s.Aim.HandLine, (s, v) => s.Aim.HandLine = v, null, null),
        new("settings.aim.lock", s => s.Aim.Lock, (s, v) => s.Aim.Lock = v, null, null),
        new("settings.hud.tracers", s => s.Hud.Tracers, (s, v) => s.Hud.Tracers = v, null, null),
        new("settings.hud.grenades", s => s.Hud.Grenades, (s, v) => s.Hud.Grenades = v, null, null),
        new("settings.aim.targets", null, null,
            s => Texts.Get($"settings.aim.targets.{s.Aim.Targets}"),
            (s, d) => s.Aim.Targets = Steps.Cycle(Enum.GetValues<TargetFilter>(), s.Aim.Targets, d)),
        new("settings.aim.zoom", null, null,
            s => s.Aim.WeaponZoom <= 1f ? defaultZoom : $"{s.Aim.WeaponZoom.ToString(System.Globalization.CultureInfo.InvariantCulture)}×",
            (s, d) => s.Aim.WeaponZoom = Steps.Cycle(AimSettings.WeaponZoomSteps, s.Aim.WeaponZoom, d)),
        new("settings.camera.speed", null, null,
            s => $"{s.Camera.Speed.ToString(System.Globalization.CultureInfo.InvariantCulture)}×",
            (s, d) => s.Camera.Speed = Steps.Cycle(CameraSettings.SpeedSteps, s.Camera.Speed, d)),
        new("settings.map.corner", null, null,
            s => Texts.Get($"settings.corner.{s.Map.Corner}"),
            (s, d) => s.Map.Corner = Steps.Cycle(Enum.GetValues<ScreenCorner>(), s.Map.Corner, d)),
        // Allies turned hostile by blows (and provoked NPCs) are forgiven at once.
        new("hostility.reset", null, null, _ => context.TextCache.Number(forgiveFormat, context.Hostility.Grudges).Text, null, Forgive),
    ];

    private string forgiveFormat = "{0}";

    private void Forgive()
    {
        context.Hostility.Forgive();
        GUI.AddMessage(Texts.Get("hostility.cleared"), Theme.Friendly, 3f);
    }

    /// <summary>Closed on every entry, so the view starts clear.</summary>
    public void Reset()
    {
        open = false;
        hovered = -1;
    }

    private (Vector2 Min, Vector2 Max) Bar(float s)
    {
        float half = Width * s / 2f, x = GameMain.GraphicsWidth / 2f, top = 14f * s;
        return (new Vector2(x - half, top), new Vector2(x + half, top + BarHeight * s));
    }

    private (Vector2 Min, Vector2 Max) Panel(float s)
    {
        var (barMin, barMax) = Bar(s);
        return (new Vector2(barMin.X, barMax.Y + 4f * s), new Vector2(barMax.X, barMax.Y + 4f * s + (Rows.Length * RowHeight + 2f * Pad) * s));
    }

    /// <summary>Hover and clicks; true when the mouse is over the menu (the camera then leaves the wheel alone).</summary>
    public bool Update()
    {
        float s = GUI.Scale; // a menu: sized as the game's fonts are (the HUD scale does not resize them)
        Vector2 mouse = PlayerInput.MousePosition;
        var (barMin, barMax) = Bar(s);
        barHovered = Inside(mouse, barMin, barMax);
        hovered = -1;
        var (panelMin, panelMax) = Panel(s);
        bool overPanel = open && Inside(mouse, panelMin, panelMax);
        if (overPanel)
        {
            int index = (int)((mouse.Y - panelMin.Y - Pad * s) / (RowHeight * s));
            hovered = index >= 0 && index < Rows.Length && mouse.Y >= panelMin.Y + Pad * s ? index : -1;
        }
        bool left = PlayerInput.PrimaryMouseButtonClicked(), right = PlayerInput.SecondaryMouseButtonClicked();
        if (barHovered && left)
        {
            open = !open;
        }
        else if (hovered >= 0 && (left || right) && Rows[hovered].Act is { } act)
        {
            act();
        }
        else if (hovered >= 0 && (left || right))
        {
            Row row = Rows[hovered];
            context.Settings.Update(settings =>
            {
                if (row.Set is not null)
                {
                    row.Set(settings, !row.Get!(settings));
                }
                else
                {
                    row.Step!(settings, right ? -1 : 1);
                }
            });
        }
        return barHovered || overPanel;
    }

    /// <summary>A transparent frame over the bar and the open panel, so the game's GUI under them takes no click.</summary>
    public void AddToGuiUpdateList()
    {
        float s = GUI.Scale; // a menu: sized as the game's fonts are (the HUD scale does not resize them)
        var (min, _) = Bar(s);
        Vector2 max = open ? Panel(s).Max : Bar(s).Max;
        var rect = new Rectangle((int)min.X, (int)min.Y, (int)(max.X - min.X), (int)(max.Y - min.Y));
        if (shield is null)
        {
            shield = new GUIFrame(new RectTransform(rect.Size, GUI.Canvas), style: null) { Color = Color.Transparent };
        }
        shield.RectTransform.NonScaledSize = rect.Size;
        shield.RectTransform.AbsoluteOffset = rect.Location;
        shield.AddToGUIUpdateList();
    }

    public void Render(SpriteBatch sb, float s, float width)
    {
        RefreshTexts();
        BarohakaSettings settings = context.Settings.Current;
        var (barMin, barMax) = Bar(s);

        // The bar: name and keys on a dark plate, bracketed, a chevron on the right that turns when open.
        Rendering.Draw.Fill(sb, barMin, barMax, Theme.Shadow * (barHovered ? 0.8f : 0.68f));
        Rendering.Draw.Brackets(sb, barMin, barMax, 10f * s, Theme.Friendly * (barHovered ? 1f : 0.75f), width);
        Vector2 titleSize = context.TextCache.Measure(title), hintSize = context.TextCache.Measure(hint);
        Rendering.Draw.Text(sb, GUIStyle.SmallFont, title, new Vector2(barMin.X + Pad * s, barMin.Y + 6f * s), Theme.Friendly, Vector2.Zero, titleSize);
        Rendering.Draw.Text(sb, GUIStyle.SmallFont, hint, new Vector2(barMin.X + Pad * s, barMax.Y - 6f * s), Theme.Ink * 0.7f, new Vector2(0f, 1f), hintSize);
        var chevron = new Vector2(barMax.X - 18f * s, barMin.Y + BarHeight * s / 2f);
        Rendering.Draw.Chevron(sb, chevron + new Vector2(0f, open ? -3f * s : 3f * s), open ? -Vector2.UnitY : Vector2.UnitY, 6f * s, Theme.Ink * (barHovered ? 1f : 0.7f), width);

        if (!open)
        {
            return;
        }
        var (panelMin, panelMax) = Panel(s);
        Rendering.Draw.Fill(sb, panelMin, panelMax, Theme.Shadow * 0.78f);
        Rendering.Draw.Line(sb, panelMin, new Vector2(panelMax.X, panelMin.Y), Theme.Friendly * 0.6f, width, shadow: false);
        for (int i = 0; i < Rows.Length; i++)
        {
            Row row = Rows[i];
            float top = panelMin.Y + Pad * s + i * RowHeight * s, middle = top + RowHeight * s / 2f;
            if (i == hovered)
            {
                Rendering.Draw.Fill(sb, new Vector2(panelMin.X + 4f * s, top), new Vector2(panelMax.X - 4f * s, top + RowHeight * s), Theme.Ink * 0.08f);
            }
            string name = Texts.Get(row.Key);
            Rendering.Draw.Text(sb, GUIStyle.SmallFont, name, new Vector2(panelMin.X + Pad * s, middle), Theme.Ink * 0.9f, new Vector2(0f, 0.5f), context.TextCache.Measure(name));
            float right = panelMax.X - Pad * s;
            if (row.Get is not null)
            {
                DrawSwitch(sb, new Vector2(right - 30f * s, middle), row.Get(settings), s, width);
            }
            else if (row.Act is not null)
            {
                // An action: its label as a small bracketed button, red while there is something to undo.
                string label = row.Value!(settings);
                Vector2 size = context.TextCache.Measure(label);
                Color tint = context.Hostility.Grudges > 0 ? Theme.Hostile : Theme.Ink * 0.6f;
                var min = new Vector2(right - size.X - 12f * s, middle - size.Y / 2f - 3f * s);
                var max = new Vector2(right, middle + size.Y / 2f + 3f * s);
                Rendering.Draw.Brackets(sb, min, max, 4f * s, tint, width);
                Rendering.Draw.Text(sb, GUIStyle.SmallFont, label, new Vector2((min.X + max.X) / 2f, middle), tint, new Vector2(0.5f, 0.5f), size);
            }
            else
            {
                string value = row.Value!(settings);
                Vector2 size = context.TextCache.Measure(value);
                Rendering.Draw.Chevron(sb, new Vector2(right, middle), Vector2.UnitX, 4f * s, Theme.Ink * 0.6f, width);
                Rendering.Draw.Text(sb, GUIStyle.SmallFont, value, new Vector2(right - 10f * s, middle), Theme.Lock, new Vector2(1f, 0.5f), size);
                Rendering.Draw.Chevron(sb, new Vector2(right - 16f * s - size.X, middle), -Vector2.UnitX, 4f * s, Theme.Ink * 0.6f, width);
            }
        }
    }

    /// <summary>A switch: a rounded track (a bar here) with a knob, green and right when on, dim and left when off.</summary>
    private static void DrawSwitch(SpriteBatch sb, Vector2 left, bool on, float s, float width)
    {
        Vector2 min = left - new Vector2(0f, 7f * s), max = left + new Vector2(30f * s, 7f * s);
        Rendering.Draw.Fill(sb, min, max, (on ? Theme.Friendly * 0.35f : Theme.Ink * 0.1f));
        Rendering.Draw.Brackets(sb, min, max, 4f * s, on ? Theme.Friendly : Theme.Ink * 0.45f, width);
        Vector2 knob = on ? new Vector2(max.X - 7f * s, left.Y) : new Vector2(min.X + 7f * s, left.Y);
        Rendering.Draw.Dot(sb, knob, 8f * s, on ? Theme.Friendly : Theme.Ink * 0.55f);
    }

    private void RefreshTexts()
    {
        if (textVersion == Texts.Localizer.Version)
        {
            return;
        }
        textVersion = Texts.Localizer.Version;
        title = Texts.Get("camera.active");
        hint = string.Format(System.Globalization.CultureInfo.InvariantCulture, Texts.Get("camera.hint"), context.Settings.Current.Camera.ToggleBinding,
            context.Settings.Current.Camera.SightBinding);
        defaultZoom = Texts.Get("settings.aim.zoom.default");
        forgiveFormat = Texts.Get("hostility.reset.button");
    }

    private static bool Inside(Vector2 point, Vector2 min, Vector2 max) => point.X >= min.X && point.X <= max.X && point.Y >= min.Y && point.Y <= max.Y;

}
