using Barohaka.Core.Settings;
using Barohaka.Input;
using Barohaka.Localization;
using Barohaka.Rendering;
using Barohaka.Runtime;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.FreeCamera;

/// <summary>
/// Free camera (the vision's key, F4, when the settings make it available): the view detaches from the character and moves with the player's own movement keys; the wheel zooms
/// beyond the usual limit; Shift is fast, Ctrl precise. The character stands still (its inputs are cleared after the game
/// reads them). Line of sight is lifted so the view is not black away from the character (the light itself is the sight mode's, see VisionModule).
/// Everything changed is restored on exit. In multiplayer a server without Barohaka streams only around the character; one
/// with it also around the free view (docs/adr/0010).
/// Entered at a sonar (piloting), the terminal is let go, so its display does not stay over the free view.
/// </summary>
internal sealed class FreeCameraModule(ClientContext context) : Module, IUpdates, ICursorHook, IDrawsHud, IGuiLayer
{
    private readonly FreeCameraMenu menu = new(context);

    /// <summary>Pan speed at zoom 1, display units per second.</summary>
    private const float PanSpeed = 1400f;

    /// <summary>Zoom limits while the camera is free (the game's usual minimum is about 0.1).</summary>
    internal const float MinZoom = 0.03f, MaxZoom = 2f;

    /// <summary>Zoom change per wheel notch.</summary>
    private const float ZoomStep = 1.12f;

    private Binding? toggle;
    private bool active;
    private Vector2 position;
    private float zoom = 1f;
    private bool savedLos;
    private bool closeSonar;

    public override string Name => "camera";

    internal Binding? ToggleBinding => toggle;

    internal bool Active => active;

    /// <summary>Only when the player wants it available; otherwise the same key opens the quick options (<see cref="Interface.QuickMenuModule"/>).</summary>
    public override bool IsWanted(BarohakaSettings settings) => settings.General.Vision && settings.General.FreeCamera;

    protected internal override void OnDisable() => Exit();

    protected internal override void OnRoundChanged() => Exit();

    public void Update(float deltaTime)
    {
        BarohakaSettings settings = context.Settings.Current;
        toggle = Binding.Track(toggle, settings.Camera.ToggleBinding);
        bool pressed = toggle!.Pressed();
        Character? me = Character.Controlled;
        if (me is null || Screen.Selected != GameMain.GameScreen)
        {
            Exit();
            return;
        }
        if (pressed && !InputGuard.Blocked)
        {
            if (active)
            {
                Exit();
            }
            else
            {
                Enter();
            }
        }
        if (!active)
        {
            return;
        }

        Camera cam = GameMain.GameScreen.Cam;
        bool overMenu = !InputGuard.MenuOrUnfocused && menu.Update();
        if (!InputGuard.Blocked)
        {
            Vector2 direction = Vector2.Zero;
            if (PlayerInput.KeyDown(InputType.Left)) { direction.X -= 1f; }
            if (PlayerInput.KeyDown(InputType.Right)) { direction.X += 1f; }
            if (PlayerInput.KeyDown(InputType.Up)) { direction.Y += 1f; }
            if (PlayerInput.KeyDown(InputType.Down)) { direction.Y -= 1f; }
            float boost = PlayerInput.IsShiftDown() ? 4f : PlayerInput.IsCtrlDown() ? 0.25f : 1f;
            if (direction != Vector2.Zero)
            {
                position += Vector2.Normalize(direction) * (PanSpeed * settings.Camera.Speed * boost * deltaTime / zoom);
            }
            int wheel = PlayerInput.ScrollWheelSpeed;
            if (wheel != 0 && !overMenu && GUI.MouseOn is null && !Tactical.MapModule.MouseOverPanel(settings))
            {
                zoom = Math.Clamp(wheel > 0 ? zoom * ZoomStep : zoom / ZoomStep, MinZoom, MaxZoom);
            }
        }
        context.ZoomLimit.Request(Name, MinZoom);
        cam.Zoom = zoom;
        cam.Position = position;
        context.FreeCameraPosition = position;

        // The game re-enables these on its own (level start, character changes); hold them every tick while active.
        GameMain.LightManager.LosEnabled = false;
    }

    public void AfterLocalCursor(Character character)
    {
        if (active && character == Character.Controlled)
        {
            character.ClearInputs();
            if (closeSonar)
            {
                closeSonar = false;
                // As the game closes a panel clicked out of: the server hears Deselect (with nothing in focus, so it lets
                // go whatever its key binding), the client lets go at once.
                character.DisableFocusingOnEntities = true;
                character.FocusedItem = null;
                character.FocusedCharacter = null;
                if (GameMain.Client != null)
                {
                    character.EmulateInput(InputType.Deselect);
                }
                character.SelectedItem = null;
            }
        }
    }

    public void AddToGuiUpdateList()
    {
        if (active)
        {
            menu.AddToGuiUpdateList();
        }
    }

    public void DrawHud(SpriteBatch spriteBatch, Camera cam)
    {
        if (!active)
        {
            return;
        }
        float s = Draw.Scale;
        Vector2 center = new(GameMain.GraphicsWidth / 2f, GameMain.GraphicsHeight / 2f);
        float arm = 6f * s, width = MathF.Max(1f, Theme.Stroke * s);
        DrawSubmarines(spriteBatch, cam, s, width);
        menu.Render(spriteBatch, GUI.Scale, MathF.Max(1f, Theme.Stroke * GUI.Scale));
        Draw.Line(spriteBatch, center - new Vector2(arm, 0f), center + new Vector2(arm, 0f), Theme.Ink * 0.6f, width);
        Draw.Line(spriteBatch, center - new Vector2(0f, arm), center + new Vector2(0f, arm), Theme.Ink * 0.6f, width);
    }

    /// <summary>
    /// Every loaded submarine and station, coloured by relationship, with name and distance from the character: a
    /// diamond on it when in view, a chevron on the screen edge pointing at it when not, so the enemy (or the way home)
    /// is found from anywhere.
    /// </summary>
    private void DrawSubmarines(SpriteBatch sb, Camera cam, float s, float width)
    {
        Character? me = Character.Controlled;
        if (me is null)
        {
            return;
        }
        double now = Timing.TotalTime;
        string metres = Texts.Get("unit.meters");
        float inset = 34f * s;
        var screen = new Rectangle((int)inset, (int)inset, (int)(GameMain.GraphicsWidth - 2f * inset), (int)(GameMain.GraphicsHeight - 2f * inset));
        Vector2 middle = new(GameMain.GraphicsWidth / 2f, GameMain.GraphicsHeight / 2f);
        foreach (Submarine sub in Submarine.Loaded)
        {
            if (sub.Info is null || sub.HullVertices is null)
            {
                continue;
            }
            Aim.Relation relation = sub == me.Submarine ? Aim.Relation.Friendly : context.Hostility.Of(me, sub, now);
            Color color = Tactical.TacticalRenderer.ColorOf(relation);
            string name = context.Hostility.Label(me, sub, now);
            var (distance, distanceSize) = context.TextCache.Number(metres, (int)MathF.Round(Vector2.Distance(sub.WorldPosition, me.WorldPosition) / 100f));
            Vector2 nameSize = context.TextCache.Measure(name);
            Vector2 point = cam.WorldToScreen(sub.WorldPosition);
            if (screen.Contains(point.ToPoint()))
            {
                Draw.Diamond(sb, point, 7f * s, color, width * 1.3f);
                Vector2 below = point + new Vector2(0f, 10f * s);
                Draw.Text(sb, GUIStyle.SmallFont, name, below, color, new Vector2(0.5f, 0f), nameSize);
                Draw.Text(sb, GUIStyle.SmallFont, distance, below + new Vector2(0f, nameSize.Y), Theme.Ink * 0.8f, new Vector2(0.5f, 0f), distanceSize);
                continue;
            }
            if (!ScreenEdge.Toward(point, inset, out Vector2 edge, out Vector2 direction))
            {
                continue;
            }
            Draw.Chevron(sb, edge, direction, 10f * s, color, width * 1.6f);
            Vector2 text = edge - direction * (22f * s);
            Draw.Text(sb, GUIStyle.SmallFont, name, text, color, new Vector2(0.5f, 1f), nameSize);
            Draw.Text(sb, GUIStyle.SmallFont, distance, text, Theme.Ink * 0.8f, new Vector2(0.5f, 0f), distanceSize);
        }
    }

    private void Enter()
    {
        menu.Reset();
        Camera cam = GameMain.GameScreen.Cam;
        position = cam.Position;
        zoom = cam.Zoom;
        savedLos = GameMain.LightManager.LosEnabled;
        active = true;
        closeSonar = Character.Controlled?.SelectedItem is { } selected && Tactical.SonarBinding.SonarOf(selected) is not null;
        context.FreeCameraActive = true;
        context.FreeCameraPosition = position;
    }

    private void Exit()
    {
        if (!active)
        {
            return;
        }
        active = false;
        context.FreeCameraActive = false;
        context.ZoomLimit.Release(Name);
        // Only with a living character: a death or a new round set line of sight the game's own way meanwhile.
        if (Character.Controlled is { IsDead: false, Removed: false })
        {
            GameMain.LightManager.LosEnabled = savedLos;
        }
    }
}
