using Barohaka.Client.Platform;
using Barohaka.Client.Platform.Bindings;
using Barohaka.Client.Platform.Input;
using Barohaka.Client.Presentation;
using Barohaka.Client.Presentation.Tactical;
using Barohaka.Client.World.Tactical;
using Barohaka.Core.Layout;
using Barohaka.Core.Relations;
using Barohaka.Core.Runtime;
using Barohaka.Core.Settings;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Viewport = Barohaka.Client.Presentation.Tactical.Viewport;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Client.Features.Map;

/// <summary>
/// The tactical map (M1): M opens and closes it, N cycles 15/40/120/400 m, the wheel over it zooms smoothly to any range;
/// a square panel in the chosen corner centred on the player, with terrain, rooms and water, hulls by relation,
/// characters, damage, zones, trails and objectives. Away from a turret the left button held over it drags the view (not
/// while aiming), which slides back once let go; it fades while a hostile is behind it. At a turret it becomes the
/// fire-control map (M2, <see cref="FireMap"/>), by itself (M hides it there); N frames the own hull with the nearest
/// hostile one, or a radius around it. Hidden at a sonar, which shows the surroundings itself.
/// </summary>
internal sealed class MapFeature(ClientContext context) : Feature, ITicked, IHudDrawer, IGuiLayer
{
    private const float WheelStep = 1.2f, MinMeters = 8f, MaxMeters = 1200f, FadedOpacity = 0.3f;

    private readonly FireMap fire = new(context);
    private TacticalRenderer? renderer;
    private float wheelFactor = 1f, shownHalf = -1f, fade = 1f;
    private Vector2 shownCenter, pan, lastMouse;
    private bool fireMode, visible, fireHidden, dragging, grabbable;
    private GUIFrame? shield;

    public override string Name => "map";

    public override bool IsWanted(ModSettings settings) => true;

    protected internal override void OnRoundChanged() => context.Tactical.Invalidate();

    protected internal override void OnDisable()
    {
        (dragging, grabbable, visible) = (false, false, false);
        if (shield is not null)
        {
            shield.RectTransform.Parent = null; // off the game's canvas: nothing of the mod stays on screen after it goes
        }
        shield = null;
    }

    public void Tick(ClientContext context, float deltaTime)
    {
        ModSettings settings = context.Settings;
        grabbable = false;
        if (Character.Controlled is not { } me)
        {
            dragging = false;
            return;
        }
        AimFrame aim = context.Aim;
        bool atTurret = aim.HasWeapon && aim.HasPicture;
        if (context.Keys.Pressed(KeyBindings.Map))
        {
            if (atTurret)
            {
                fireHidden = !fireHidden;
            }
            else
            {
                context.ChangeSettings(static s => s.Map.Visible = !s.Map.Visible);
            }
        }
        else if (context.Keys.Pressed(KeyBindings.Range))
        {
            if (atTurret && !fireHidden)
            {
                fire.ToggleFrame();
            }
            else if (!atTurret && settings.Map.Visible)
            {
                context.ChangeSettings(static s => s.Map.RangeIndex = (s.Map.RangeIndex + 1) % MapSettings.RangesMeters.Length);
                wheelFactor = 1f;
            }
        }
        visible = atTurret ? !fireHidden : settings.Map.Visible;
        if (!visible)
        {
            (dragging, pan) = (false, Vector2.Zero);
            return;
        }
        bool wasFire = fireMode;
        fireMode = atTurret;
        if (fireMode != wasFire)
        {
            fire.Reset();
        }
        var (panel, half) = Panel(settings);
        Vector2 mouse = PlayerInput.MousePosition;
        bool overPanel = MathF.Abs(mouse.X - panel.X) <= half && MathF.Abs(mouse.Y - panel.Y) <= half;
        // The wheel over the panel zooms it; while dragging, anywhere (the drag's frame covers the screen, so the game takes none).
        float wheel = PlayerInput.ScrollWheelSpeed, step = 1f;
        if (wheel != 0f && !InputGuard.MenuOrUnfocused && (dragging || overPanel))
        {
            step = MathF.Pow(WheelStep, -wheel / 120f);
        }
        Vector2 wantedCenter;
        float wantedHalf;
        if (fireMode)
        {
            (wantedCenter, wantedHalf) = fire.View(context.Tactical, step);
        }
        else
        {
            float preset = MapSettings.RangesMeters[settings.Map.RangeIndex];
            wheelFactor = Math.Clamp(wheelFactor * step, MinMeters / preset, MaxMeters / preset);
            (wantedCenter, wantedHalf) = (me.WorldPosition, preset * wheelFactor * 100f);
        }
        wantedHalf = Math.Clamp(wantedHalf, MinMeters * 100f, MaxMeters * 100f);
        float ease = MathF.Min(1f, deltaTime * 8f);
        if (shownHalf < 0f || fireMode != wasFire && !fireMode)
        {
            (shownHalf, shownCenter) = (wantedHalf, wantedCenter);
        }
        else
        {
            shownHalf += (wantedHalf - shownHalf) * ease;
            shownCenter = fireMode ? shownCenter + (wantedCenter - shownCenter) * ease : wantedCenter;
        }
        grabbable = overPanel && !fireMode && !GUI.DisableHUD && !InputGuard.MenuOrUnfocused && !context.Keys.WindowOpen && !PlayerInput.KeyDown(InputType.Aim) && !AtSonar(me);
        if (dragging && PlayerInput.PrimaryMouseButtonHeld() && !InputGuard.MenuOrUnfocused)
        {
            // The picture follows the mouse: the view's centre moves the other way (screen Y down, world Y up).
            Vector2 moved = mouse - lastMouse;
            pan += new Vector2(-moved.X, moved.Y) * (shownHalf / half);
        }
        else
        {
            dragging = grabbable && PlayerInput.PrimaryMouseButtonDown();
            pan *= 1f - ease;
        }
        lastMouse = mouse;
        // Distances read from the weapon at a turret, else from the player.
        context.Tactical.Refresh(me, fireMode ? aim.Pivot : me.WorldPosition, Timing.TotalTime);
        float wantedFade = !overPanel && ThreatBehind(panel, half + 24f * Scale(settings)) ? FadedOpacity : 1f;
        fade += (wantedFade - fade) * MathF.Min(1f, deltaTime * 6f);
    }

    /// <summary>A transparent frame over the panel while it takes the click, over the whole screen while dragging: the game reads no shot under the GUI.</summary>
    public void AddToGuiUpdateList()
    {
        if (!grabbable && !dragging)
        {
            return;
        }
        Rectangle rect = new(0, 0, GameMain.GraphicsWidth, GameMain.GraphicsHeight);
        if (!dragging)
        {
            var (center, half) = Panel(context.Settings);
            rect = new Rectangle((int)(center.X - half), (int)(center.Y - half), (int)(2f * half), (int)(2f * half));
        }
        shield ??= new GUIFrame(new RectTransform(rect.Size, GUI.Canvas), style: null) { Color = Color.Transparent };
        shield.RectTransform.NonScaledSize = rect.Size;
        shield.RectTransform.AbsoluteOffset = rect.Location;
        shield.AddToGUIUpdateList();
    }

    public void Plan(HudFrame hud)
    {
        if (Shown(out _))
        {
            var (center, half) = Panel(context.Settings);
            hud.Layout.Reserve(Callouts.Num(center - new Vector2(half)), Callouts.Num(center + new Vector2(half)));
        }
    }

    public void Draw(SpriteBatch sb, HudFrame hud)
    {
        if (!Shown(out Character? me))
        {
            return;
        }
        float s = hud.Scale;
        var (center, half) = Panel(context.Settings);
        Vector2 focus = (fireMode ? shownCenter : me!.DrawPosition) + pan;
        var view = new Viewport(focus, half / shownHalf, center, new Vector2(half), ViewportShape.Rectangle);
        float opacity = hud.Pen.Opacity;
        hud.Pen.Opacity = opacity * fade;
        try
        {
            DrawPanel(sb, hud, view, center, half, s);
        }
        finally
        {
            hud.Pen.Opacity = opacity;
        }
    }

    private void DrawPanel(SpriteBatch sb, HudFrame hud, in Viewport view, Vector2 center, float half, float s)
    {
        string metres = context.Texts.Get("unit.meters");
        hud.Pen.Fill(sb, center - new Vector2(half), center + new Vector2(half), Theme.Shadow * 0.62f);
        renderer ??= new TacticalRenderer(hud.Pen, context.Texts);
        renderer.Draw(sb, context.Tactical, context.Rounds, context.Hazards, view,
            new TacticalLayers(Terrain: true, Rooms: true, Outlines: true, Contacts: true, Objectives: true, SelfMarker: !fireMode || context.Aim.Kind == Core.Aim.WeaponKind.Handheld,
                HostileLabels: true, Damage: true, Trails: true, TerrainFill: true, Corpses: true, Pings: true),
            hud.Texts, metres);
        float width = MathF.Max(1f, Theme.Stroke * s);
        if (fireMode)
        {
            fire.Draw(sb, hud, view, width);
        }
        hud.Pen.Brackets(sb, center - new Vector2(half), center + new Vector2(half), 14f * s, (fireMode ? Theme.Lock : Theme.Ink) * 0.8f, width);
        // The language's own unit (м, 米): the format is the texts', so the cache keeps one per language.
        var (label, size) = hud.Texts.Number(metres, (int)MathF.Round(shownHalf / 100f));
        hud.Pen.Text(sb, GUIStyle.SmallFont, label, center + new Vector2(-half + 8f * s, half - 6f * s), Theme.Ink * 0.65f, new Vector2(0f, 1f), size);
    }

    private bool Shown(out Character? me)
    {
        me = Character.Controlled;
        // At a sonar display the game's panels fill that corner and the sonar already shows the surroundings.
        return visible && me is not null && !AtSonar(me) && shownHalf > 0f;
    }

    /// <summary>A hostile contact or hull drawn by the game under the panel: the panel gives way so it can be seen.</summary>
    private bool ThreatBehind(Vector2 panel, float reach)
    {
        Camera cam = GameMain.GameScreen.Cam;
        foreach (Contact contact in context.Tactical.Contacts)
        {
            if (contact.Relation == Relation.Hostile && Under(cam.WorldToScreen(contact.Position)))
            {
                return true;
            }
        }
        foreach (Outline outline in context.Tactical.Outlines)
        {
            if (outline.Relation == Relation.Hostile && Under(cam.WorldToScreen(outline.Center)))
            {
                return true;
            }
        }
        return false;

        bool Under(Vector2 point) => MathF.Abs(point.X - panel.X) <= reach && MathF.Abs(point.Y - panel.Y) <= reach;
    }

    private static bool AtSonar(Character me) => me.SelectedItem is { } item && SonarBindings.SonarOf(item) is not null;

    private static float Scale(ModSettings settings) => GUI.Scale * settings.Hud.Scale;

    /// <summary>The panel in the chosen corner (Core MapPanel, the lock strip's neighbour), at the HUD's scale.</summary>
    private static (Vector2 Center, float Half) Panel(ModSettings settings)
    {
        var (center, half) = MapPanel.Place(settings.Map.Corner, Scale(settings), new NumVector2(GameMain.GraphicsWidth, GameMain.GraphicsHeight));
        return (Callouts.Xna(center), half);
    }
}
