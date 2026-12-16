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

    private readonly Interface.QuickOptions options = new(context);
    private bool open;
    private int hovered = -1;
    private bool barHovered;
    private GUIFrame? shield;
    private int textVersion = -1;
    private string toggleKey = "", sightKey = "", cycleKey = "";
    private string title = "", hint = "";

    private Interface.QuickOption[]? rows;

    /// <summary>The quick options' sections in a row, the camera's speed before the hostility reset.</summary>
    private Interface.QuickOption[] Rows => rows ??=
    [
        .. options.Sections[..^1].SelectMany(section => section.Options),
        options.CameraSpeed,
        .. options.Sections[^1].Options,
    ];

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
        else if (hovered >= 0 && (left || right))
        {
            options.Click(Rows[hovered], right ? -1 : 1);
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
            Interface.QuickOption row = Rows[i];
            float top = panelMin.Y + Pad * s + i * RowHeight * s, middle = top + RowHeight * s / 2f;
            if (i == hovered)
            {
                Rendering.Draw.Fill(sb, new Vector2(panelMin.X + 4f * s, top), new Vector2(panelMax.X - 4f * s, top + RowHeight * s), Theme.Ink * 0.08f);
            }
            string name = Texts.Get(row.Key);
            Rendering.Draw.Text(sb, GUIStyle.SmallFont, name, new Vector2(panelMin.X + Pad * s, middle), Theme.Ink * 0.9f, new Vector2(0f, 0.5f), context.TextCache.Measure(name));
            options.DrawControl(sb, row, settings, panelMax.X - Pad * s, middle, s, width);
        }
    }

    private void RefreshTexts()
    {
        CameraSettings camera = context.Settings.Current.Camera;
        // Every frame: compared one by one, nothing built to compare.
        if (textVersion == Texts.Localizer.Version && toggleKey == camera.ToggleBinding && sightKey == camera.SightBinding
            && cycleKey == camera.CycleBinding)
        {
            return;
        }
        textVersion = Texts.Localizer.Version;
        (toggleKey, sightKey, cycleKey) = (camera.ToggleBinding, camera.SightBinding, camera.CycleBinding);
        title = Texts.Get("camera.active");
        hint = Texts.Localizer.Format("camera.hint", camera.ToggleBinding, camera.SightBinding, camera.CycleBinding);
    }

    private static bool Inside(Vector2 point, Vector2 min, Vector2 max) => point.X >= min.X && point.X <= max.X && point.Y >= min.Y && point.Y <= max.Y;

}
