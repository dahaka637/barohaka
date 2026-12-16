using Barohaka.Aim;
using Barohaka.Core.Settings;
using Barohaka.Input;
using Barohaka.Rendering;
using Barohaka.Runtime;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Tactical;

/// <summary>
/// The tactical map (M opens and closes, N cycles 15/40/120/400 m, the wheel over it zooms smoothly to any range): a square
/// panel in the chosen corner, centred on the player, with terrain, rooms and water at short range, hulls by relationship,
/// characters and mission objectives. At a turret it becomes the fire-control map, shown by itself (M hides it there): the
/// barrel's predicted flight up to what it meets (rock, hull, body) and the meeting point (<see cref="FireControlPicture"/>).
/// N switches its frame between the own hull with the nearest hostile submarine (and the target in focus) and a radius
/// around the own hull; the wheel zooms either. Away from a turret, the left button held over the panel drags the view
/// (not while aiming: then the click is the weapon's), and it slides back to its centre once let go.
/// </summary>
internal sealed partial class MapModule(ClientContext context) : Module, IUpdates, IDrawsHud, IGuiLayer
{
    /// <summary>Panel side at 1080p, pixels.</summary>
    private const float PanelSize = 280f;

    /// <summary>Distance from the screen edges, pixels at 1080p.</summary>
    private const float Margin = 24f;

    /// <summary>Rooms are drawn up to this range, metres (beyond it they are a few pixels wide).</summary>
    private const float RoomsUpToMeters = 40f;

    /// <summary>Range change per wheel notch over the panel.</summary>
    private const float WheelStep = 1.2f;

    /// <summary>Closest and widest range the wheel reaches, metres.</summary>
    private const float MinMeters = 8f, MaxMeters = 1200f;

    /// <summary>The fire-control frame never shows less than this around the hulls, metres.</summary>
    private const float MinFireMeters = 25f;

    /// <summary>The fire-control map's radius around the own hull, before the wheel, metres.</summary>
    private const float FireAroundMeters = 100f;

    private Binding? toggle, range;

    // What the panel shows, eased toward the wanted frame each tick (world display units).
    private float wheelFactor = 1f, fireWheelFactor = 1f;
    private Vector2 shownCenter;
    private float shownHalf = -1f;
    private bool fireMode;
    private bool visible;
    // At a turret: hidden with M, and framed on the hostile submarine (true) or a radius around the own hull (N).
    private bool fireHidden, fireFramed = true;
    // Framed and zoomed in past the frame: centred on the own hull at this half size until the frame fits again or the
    // enemy comes into view (then the automatic frame takes over).
    private float? manualHalf;
    private bool enemyWasInside;
    // Free camera: the map's own zoom over the camera's view (the wheel over the map, or past the camera's widest), and
    // the camera zoom it was set against (a change of the camera's zoom brings the map back to the view).
#if SPECIAL
    private float freeExtra = 1f, freeCameraZoom = float.NaN;
#endif
    private float fade = 1f;
    // The drag: how far the view is moved from its centre (world display units), and whether the panel takes the click
    // (a transparent frame then keeps the game from reading it, see AddToGuiUpdateList).
    private Vector2 pan, lastMouse;
    private bool dragging, grabbable;
    private GUIFrame? shield;

    /// <summary>Panel opacity while a hostile contact is behind it (the cursor over it brings it back).</summary>
    private const float FadedOpacity = 0.3f;

    public override string Name => "map";

    public override bool IsWanted(BarohakaSettings settings) => settings.General.Vision;

    public void Update(float deltaTime)
    {
        BarohakaSettings settings = context.Settings.Current;
        toggle = Binding.Track(toggle, settings.Map.ToggleBinding);
        range = Binding.Track(range, settings.Map.RangeBinding);
        bool togglePressed = toggle!.Pressed(), rangePressed = range!.Pressed();
        Character? me = Character.Controlled;
        grabbable = false;
        if (me is null)
        {
            dragging = false;
            return;
        }
        FireControlPicture fire = context.FireControl;
        // At a turret, or aiming a predicted handheld weapon (RPG, rifles) in open water: the fire-control map.
        bool atTurret = fire.Active && !context.FreeCameraActive;
        if (!InputGuard.Blocked)
        {
            if (togglePressed)
            {
                if (atTurret)
                {
                    fireHidden = !fireHidden;
                }
                else
                {
                    context.Settings.Update(s => s.Map.Visible = !s.Map.Visible);
                }
            }
            else if (rangePressed && atTurret && !fireHidden)
            {
                fireFramed = !fireFramed;
                fireWheelFactor = 1f;
                manualHalf = null;
            }
            else if (rangePressed && !atTurret && settings.Map.Visible)
            {
                context.Settings.Update(s => s.Map.RangeIndex = (s.Map.RangeIndex + 1) % MapSettings.RangesMeters.Length);
                wheelFactor = 1f;
            }
        }
        settings = context.Settings.Current;
        visible = atTurret ? !fireHidden : settings.Map.Visible;
        if (!visible)
        {
            dragging = false;
            pan = Vector2.Zero;
            return;
        }

        bool wasFire = fireMode;
        fireMode = atTurret;
        if (fireMode != wasFire)
        {
            fireWheelFactor = 1f;
            manualHalf = null;
        }

        // The wheel over the panel zooms the map smoothly, at any range (N goes back to the fixed steps).
        var (panelCenter, panelHalf) = Panel(settings, Draw.Scale);
        Vector2 mouse = PlayerInput.MousePosition;
        float wheel = PlayerInput.ScrollWheelSpeed;
        float step = 1f;
        if (wheel != 0f && !InputGuard.MenuOrUnfocused
            && MathF.Abs(mouse.X - panelCenter.X) <= panelHalf && MathF.Abs(mouse.Y - panelCenter.Y) <= panelHalf)
        {
            step = MathF.Pow(WheelStep, -wheel / 120f);
        }

        Vector2 wantedCenter;
        float wantedHalf;
        if (fireMode)
        {
            (wantedCenter, wantedHalf) = FireView(fire, step);
        }
#if SPECIAL
        else if (context.FreeCameraActive)
        {
            // The free camera's own zoom (the map shows what the view shows); at its widest, zooming out goes on in the map.
            Camera cam = GameMain.GameScreen.Cam;
            if (!(MathF.Abs(cam.Zoom - freeCameraZoom) <= cam.Zoom * 1e-3f))
            {
                freeCameraZoom = cam.Zoom;
                freeExtra = 1f; // the camera's zoom moved: back to its view
            }
            bool widest = cam.Zoom <= FreeCamera.FreeCameraModule.MinZoom * 1.001f;
            float wheelAnywhere = InputGuard.MenuOrUnfocused ? 0f : PlayerInput.ScrollWheelSpeed;
            if (step != 1f)
            {
                freeExtra *= step; // the wheel over the map: the map alone (the camera leaves it alone, see MouseOverPanel)
            }
            else if (widest && wheelAnywhere < 0f)
            {
                freeExtra *= MathF.Pow(WheelStep, -wheelAnywhere / 120f); // the camera can go no wider: the map goes on
            }
            freeExtra = Math.Clamp(freeExtra, 0.05f, 50f);
            wantedCenter = context.FreeCameraPosition;
            // What the camera really shows (its zoom also carries the resolution's scale): half its wider side, so the
            // map covers at least the screen.
            Rectangle shown = cam.WorldView;
            wantedHalf = MathF.Max(shown.Width, shown.Height) / 2f * freeExtra;
        }
#endif
        else
        {
            wantedCenter = me.WorldPosition; // the free camera has its own branch above
            float preset = MapSettings.RangesMeters[settings.Map.RangeIndex];
            wheelFactor = Math.Clamp(wheelFactor * step, MinMeters / preset, MaxMeters / preset);
            wantedHalf = preset * wheelFactor * 100f;
        }
        wantedHalf = Math.Clamp(wantedHalf, MinMeters * 100f, MaxMeters * 100f);
        float ease = MathF.Min(1f, deltaTime * 8f);
        if (shownHalf < 0f || fireMode != wasFire && !fireMode)
        {
            shownHalf = wantedHalf;
            shownCenter = wantedCenter;
        }
        else
        {
            shownHalf += (wantedHalf - shownHalf) * ease;
            shownCenter = fireMode ? shownCenter + (wantedCenter - shownCenter) * ease : wantedCenter;
        }

        bool overPanel = MathF.Abs(mouse.X - panelCenter.X) <= panelHalf && MathF.Abs(mouse.Y - panelCenter.Y) <= panelHalf;
        grabbable = overPanel && !fireMode && !InputGuard.Blocked && !PlayerInput.KeyDown(InputType.Aim) && !AtSonar(me);
        if (dragging && PlayerInput.PrimaryMouseButtonHeld() && !InputGuard.MenuOrUnfocused)
        {
            // The picture follows the mouse: the view's centre moves the other way (screen Y is down, world Y up).
            Vector2 moved = mouse - lastMouse;
            pan += new Vector2(-moved.X, moved.Y) * (shownHalf / panelHalf);
        }
        else
        {
            dragging = grabbable && PlayerInput.PrimaryMouseButtonDown();
            pan *= 1f - MathF.Min(1f, deltaTime * 8f);
        }
        lastMouse = mouse;

        context.Scene.Tracks.Update(Timing.TotalTime);
        // Distances read from the player, the turret at a turret, or the free camera (the runtime's one focus).
        context.Scene.Refresh(me, context.SceneFocus, Timing.TotalTime);

        float wantedFade = !overPanel && ThreatBehind(GameMain.GameScreen.Cam, panelCenter, panelHalf + 24f * Draw.Scale) ? FadedOpacity : 1f;
        fade += (wantedFade - fade) * MathF.Min(1f, deltaTime * 6f);
    }

    /// <summary>A hostile contact or hull drawn by the game under the panel: the panel gives way so it can be seen.</summary>
    private bool ThreatBehind(Camera cam, Vector2 panelCenter, float reach)
    {
        for (int i = 0; i < context.Scene.Contacts.Count; i++)
        {
            Contact contact = context.Scene.Contacts[i];
            if (contact.Relation == Aim.Relation.Hostile && Under(cam.WorldToScreen(contact.Position)))
            {
                return true;
            }
        }
        for (int i = 0; i < context.Scene.Outlines.Count; i++)
        {
            Outline outline = context.Scene.Outlines[i];
            if (outline.Relation == Aim.Relation.Hostile && Under(cam.WorldToScreen(outline.Center)))
            {
                return true;
            }
        }
        return false;

        bool Under(Vector2 point) => MathF.Abs(point.X - panelCenter.X) <= reach && MathF.Abs(point.Y - panelCenter.Y) <= reach;
    }

    /// <summary>
    /// What the fire-control map shows. Framed (N), the wheel widens the frame, or zooms in past it onto the own hull; it
    /// goes back to the automatic frame once zoomed out to it again, or when the enemy comes into the zoomed-in view.
    /// </summary>
    private (Vector2 Center, float Half) FireView(FireControlPicture fire, float step)
    {
        var (center, half, framed) = FireFrame(fire);
        // Around the weapon itself (the turret, or the player with a handheld one), not the hull's centre.
        Vector2 own = fire.Pivot;
        if (!framed)
        {
            manualHalf = null;
            fireWheelFactor = Math.Clamp(fireWheelFactor * step, 0.25f, 8f);
            return (center, half * fireWheelFactor);
        }
        Vector2 enemy = NearestEnemy(own)?.Center ?? fire.FocusPosition;
        if (manualHalf is { } zoomed)
        {
            manualHalf = zoomed * step;
        }
        else if (fireWheelFactor * step < 1f)
        {
            manualHalf = half * fireWheelFactor * step;
            fireWheelFactor = 1f;
            enemyWasInside = Inside(enemy, own, manualHalf.Value);
        }
        else
        {
            fireWheelFactor = MathF.Min(fireWheelFactor * step, 8f);
        }
        if (manualHalf is { } h)
        {
            bool inside = Inside(enemy, own, h);
            if (h >= half || inside && !enemyWasInside)
            {
                manualHalf = null;
            }
            else
            {
                enemyWasInside = inside;
                return (own, h);
            }
        }
        return (center, half * fireWheelFactor);

        static bool Inside(Vector2 point, Vector2 center, float half) => MathF.Abs(point.X - center.X) < half && MathF.Abs(point.Y - center.Y) < half;
    }

    private Outline? NearestEnemy(Vector2 own)
    {
        Outline? enemy = null;
        float nearest = float.MaxValue;
        for (int i = 0; i < context.Scene.Outlines.Count; i++)
        {
            Outline outline = context.Scene.Outlines[i];
            float distance = Vector2.DistanceSquared(outline.Center, own);
            if (!outline.IsOwn && outline.Relation == Aim.Relation.Hostile && distance < nearest)
            {
                nearest = distance;
                enemy = outline;
            }
        }
        return enemy;
    }

    private (Vector2 Center, float Half, bool Framed) FireFrame(FireControlPicture fire)
    {
        Vector2 own = fire.OwnSubmarine?.WorldPosition ?? fire.Pivot;
        Outline? enemy = fireFramed ? NearestEnemy(own) : null;
        if (!fireFramed || enemy is null && !fire.HasFocus)
        {
            return (fire.Pivot, FireAroundMeters * 100f, false);
        }
        float ownExtent = fire.OwnSubmarine is { } sub ? MathF.Max(sub.Borders.Width, sub.Borders.Height) / 2f : 1000f;
        Vector2 min = own - new Vector2(ownExtent), max = own + new Vector2(ownExtent);
        if (enemy is { } hull)
        {
            min = Vector2.Min(min, hull.Min);
            max = Vector2.Max(max, hull.Max);
        }
        if (fire.HasFocus)
        {
            min = Vector2.Min(min, fire.FocusMin);
            max = Vector2.Max(max, fire.FocusMax);
        }
        if (fire.HasFocus && fire.HasMeeting)
        {
            min = Vector2.Min(min, fire.Meeting);
            max = Vector2.Max(max, fire.Meeting);
        }
        Vector2 size = max - min;
        float half = MathF.Max(MathF.Max(size.X, size.Y) / 2f * 1.2f, MinFireMeters * 100f);
        return ((min + max) / 2f, half, true);
    }

    private static bool AtSonar(Character me) => me.SelectedItem is { } item && SonarBinding.SonarOf(item) is not null;

    /// <summary>True when the map is open and the mouse is over it (the free camera then leaves the wheel to the map).</summary>
    internal static bool MouseOverPanel(BarohakaSettings settings)
    {
        if (!settings.Map.Visible)
        {
            return false;
        }
        var (center, half) = Panel(settings, Draw.Scale);
        Vector2 mouse = PlayerInput.MousePosition;
        return MathF.Abs(mouse.X - center.X) <= half && MathF.Abs(mouse.Y - center.Y) <= half;
    }

    /// <summary>Centre and half side of the map panel in the chosen corner, screen pixels (the lock state sits beside it).</summary>
    internal static (Vector2 Center, float Half) Panel(BarohakaSettings settings, float s)
    {
        float half = PanelSize * s / 2f, margin = Margin * s;
        float x = settings.Map.Corner is ScreenCorner.TopLeft or ScreenCorner.BottomLeft ? margin + half : GameMain.GraphicsWidth - margin - half;
        float y = settings.Map.Corner is ScreenCorner.TopLeft or ScreenCorner.TopRight ? margin + half + 40f * s : GameMain.GraphicsHeight - margin - half - 60f * s;
        return (new Vector2(x, y), half);
    }

    /// <summary>
    /// A transparent frame over the panel while it takes the click, over the whole screen while dragging (the button held
    /// past the panel must not fire either): the game reads no shot under the GUI and holds its mouse look still.
    /// </summary>
    public void AddToGuiUpdateList()
    {
        if (!grabbable && !dragging)
        {
            return;
        }
        Rectangle rect = new(0, 0, GameMain.GraphicsWidth, GameMain.GraphicsHeight);
        if (!dragging)
        {
            var (center, half) = Panel(context.Settings.Current, Draw.Scale);
            rect = new Rectangle((int)(center.X - half), (int)(center.Y - half), (int)(2f * half), (int)(2f * half));
        }
        shield ??= new GUIFrame(new RectTransform(rect.Size, GUI.Canvas), style: null) { Color = Color.Transparent };
        shield.RectTransform.NonScaledSize = rect.Size;
        shield.RectTransform.AbsoluteOffset = rect.Location;
        shield.AddToGUIUpdateList();
    }

    public void DrawHud(SpriteBatch spriteBatch, Camera cam)
    {
        BarohakaSettings settings = context.Settings.Current;
        Character? me = Character.Controlled;
        // At a sonar display the game's panels fill that corner and the sonar already shows the surroundings.
        if (!visible || me is null || AtSonar(me) || shownHalf <= 0f)
        {
            return;
        }
        float s = Draw.Scale;
        var (center, half) = Panel(settings, s);
        float meters = shownHalf / 100f;
        Vector2 focus = (fireMode ? shownCenter : context.FreeCameraActive ? context.FreeCameraPosition : me.DrawPosition) + pan;
        var view = new Viewport(focus, half / shownHalf, center, new Vector2(half), ViewportShape.Rectangle);

        float opacity = Draw.Opacity;
        Draw.Opacity = opacity * fade;
        try
        {
            DrawPanel(spriteBatch, view, center, half, meters, s);
        }
        finally
        {
            Draw.Opacity = opacity;
        }
    }

    private void DrawPanel(SpriteBatch spriteBatch, in Viewport view, Vector2 center, float half, float meters, float s)
    {
        Draw.Fill(spriteBatch, center - new Vector2(half), center + new Vector2(half), Theme.Shadow * 0.62f);
        TacticalRenderer.Draw(spriteBatch, context.Scene, view,
            new TacticalLayers(Terrain: true, Rooms: meters <= RoomsUpToMeters, Outlines: true, Contacts: true, Objectives: true, SelfMarker: !fireMode || context.FireControl.Handheld, HostileLabels: true, Damage: true, Trails: true, TerrainFill: true, Corpses: true),
            context.TextCache, Localization.Texts.Get("unit.meters"));
        float width = MathF.Max(1f, Theme.Stroke * s);
        if (fireMode)
        {
            DrawFireControl(spriteBatch, context.FireControl, view, width, s);
        }
        Draw.Brackets(spriteBatch, center - new Vector2(half), center + new Vector2(half), 14f * s, (fireMode ? Theme.Lock : Theme.Ink) * 0.8f, width);

        // The language's own unit (м, 米, 公尺): the format string is the texts', so the cache keeps one per language.
        var (label, size) = context.TextCache.Number(Localization.Texts.Get("unit.meters"), (int)MathF.Round(meters));
        Draw.Text(spriteBatch, GUIStyle.SmallFont, label, center + new Vector2(-half + 8f * s, half - 6f * s), Theme.Ink * 0.65f, new Vector2(0f, 1f), size);
    }

    protected internal override void OnRoundChanged() => context.Scene.Invalidate();
}
