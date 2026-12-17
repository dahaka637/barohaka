using System.Globalization;
using Barohaka.Client.Features.Vision.Hud;
using Barohaka.Client.Platform;
using Barohaka.Client.World;
using Barohaka.Client.Presentation;
using Barohaka.Core.Runtime;
using Barohaka.Core.Settings;
using Barohaka.Core.Vision;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Vision;

/// <summary>
/// Smart vision, a modern image intensifier (design §6.7, docs/04): its key (F) turns it on and off with the tube's
/// whine or click; it starts off with every new life and nothing of it goes to disk. While on, the game's lighting stays
/// with its ambient raised to a dim grey (rooms included) and what lies out of sight veiled in faint black; the passes
/// (the tube, the outlines) and the visor's HUD build on that. It turns <see cref="ClientContext.SmartVisionOn"/> on,
/// which the aim's lock and the enhanced vision follow. Runs only with the visor on; taken off, the game's lighting comes
/// back in the same tick and the vision stays chosen for when it is put back.
/// </summary>
internal sealed class VisionFeature(ClientContext context) : Feature, ITicked, IWorldPainter, IHudDrawer
{
    /// <summary>How much of the out-of-sight veil is kept (the game's is 1), made black: always darker than what is in sight.</summary>
    private const float SmartLosAlpha = 0.2f;


    private readonly SwitchSound sound = new();
    private readonly Beings beings = new(context);
    private readonly LightMeter meter = new();
    private readonly Outlines outlines = new();
    private readonly Tube tube = new();
    private readonly PointReader points = new();
    private readonly VisionHud hud = new(context);

    private bool on, applied, savedLighting = true;
    private float savedLosAlpha = 1f;
    private LosMode savedLosMode;

    // The last living character: a new life is told by the one before it being gone (the visor's gate can close in between).
    private Character? lastLiving;

    public override string Name => "vision";

    public override bool IsWanted(ModSettings settings) => true;

    /// <summary>The ambient light the level's drawing gets this frame, or null for the game's own.</summary>
    public Color? Ambient { get; private set; }

    protected internal override void OnDisable()
    {
        Restore();
        sound.Dispose();
        outlines.Dispose();
        tube.Dispose();
        ForgetGone();
    }

    protected internal override void OnRoundChanged()
    {
        Restore(); // the next screen (an editor) draws its own way until the vision ticks again
        ForgetGone();
        beings.Clear();
        points.Clear();
        context.Hazards.Clear();
        hud.Inside = null;
    }

    /// <summary>Paused by its breaker: the game's lighting back until it runs again.</summary>
    protected internal override void OnPaused() => Restore();

    public void Tick(ClientContext context, float deltaTime)
    {
        double now = Timing.TotalTime;
        sound.Update(now);
        Character? controlled = Character.Controlled;
        bool living = controlled is { IsDead: false, Removed: false };
        if (VisionRules.NewLife(living, controlled == lastLiving, lastLiving is null || lastLiving.IsDead || lastLiving.Removed))
        {
            on = false; // quietly: on by choice only
        }
        if (living)
        {
            lastLiving = controlled;
        }
        bool inGame = Screen.Selected == GameMain.GameScreen && controlled is not null;
        if (inGame && context.Keys.Pressed(KeyBindings.Sight))
        {
            on = !on;
            sound.Play(on, now);
        }
        context.SmartVisionOn = on;
        if (!on || Screen.Selected != GameMain.GameScreen)
        {
            Restore();
            return;
        }
        Apply();
        Camera cam = GameMain.GameScreen.Cam;
        beings.Update(cam, now);
        points.Refresh(cam.WorldView, 200f, now);
        if (controlled is not null)
        {
            meter.Update(controlled, now, deltaTime);
            context.Hazards.Refresh(now);
            hud.Inside = context.Hazards.Inside(controlled.WorldPosition);
        }
    }

    public void AfterLevelBack()
    {
        if (Ambient is { } light)
        {
            GameMain.LightManager.AmbientLight = light;
        }
    }

    /// <summary>
    /// The light map's rooms in the vision's light instead of the black the game fills them with (a room's own ambient
    /// kept where brighter): rooms lit like the water outside, lamps adding on top, the level's light still hidden behind
    /// the hull. No room's data is written.
    /// </summary>
    public bool PaintRooms(SpriteBatch batch, Dictionary<Hull, Rectangle> rooms)
    {
        if (Ambient is not { } light)
        {
            return false;
        }
        foreach (var (hull, rect) in rooms)
        {
            Color own = hull.AmbientLight == Color.TransparentBlack ? Color.Black : hull.AmbientLight * (hull.AmbientLight.A / 255f);
            GUI.DrawRectangle(batch, new Vector2(rect.X, -rect.Y), new Vector2(rect.Width, rect.Height), ThemeBlends.Brightest(own, light), isFilled: true);
        }
        return true;
    }

    /// <summary>
    /// The light map's characters in the vision's light, held items too, where the game paints them in the room's light
    /// and their items black (a character would stand dark in a lit room); the outlines mark the beings over their look.
    /// The game's own filter: inside a room, shown, not the one under the cursor (it is highlighted).
    /// </summary>
    public bool PaintCharacters(SpriteBatch batch, Camera cam, bool deformed)
    {
        if (Ambient is not { } light)
        {
            return false;
        }
        Character? focused = Character.Controlled?.FocusedCharacter;
        foreach (Character character in context.Frame.Characters)
        {
            if (character.Removed || character.CurrentHull is null || !character.Enabled || !character.IsVisible || character.InvisibleTimer > 0f || character == focused)
            {
                continue;
            }
            foreach (Limb limb in character.AnimController.Limbs)
            {
                if (deformed != (limb.DeformSprite == null))
                {
                    limb.Draw(batch, cam, light);
                }
            }
            if (!deformed)
            {
                foreach (Item held in character.HeldItems)
                {
                    held.Draw(batch, editing: false, back: true, overrideColor: light);
                }
            }
        }
        return true;
    }

    public void BeforeWorld(GraphicsDevice graphics, SpriteBatch batch, Camera cam)
    {
        if (Ambient is null)
        {
            outlines.Forget();
            return;
        }
        outlines.Prepare(graphics, batch, cam, beings, Timing.TotalTime);
    }

    public void FrameDone(GraphicsDevice graphics, SpriteBatch batch)
    {
        if (Ambient is { } light)
        {
            tube.Draw(graphics, batch, light, meter.Shown);
        }
    }

    public void Plan(HudFrame frame)
    {
        if (Ambient is not null)
        {
            hud.Plan(frame, beings, points);
        }
    }

    public void Draw(SpriteBatch sb, HudFrame frame)
    {
        if (Ambient is not null)
        {
            hud.Draw(sb, frame, beings, points, outlines, tube, meter.Shown);
        }
    }

    /// <summary>The game sets these back by itself (level start, character changes, camera transitions): held every tick.</summary>
    private void Apply()
    {
        if (!applied)
        {
            savedLighting = GameMain.LightManager.LightingEnabled;
            savedLosAlpha = GameMain.LightManager.LosAlpha;
            savedLosMode = GameMain.LightManager.LosMode; // the server's in multiplayer, the player's alone
            applied = true;
        }
        GameMain.LightManager.LightingEnabled = true;
        GameMain.LightManager.LosAlpha = SmartLosAlpha;
        GameMain.LightManager.LosMode = LosMode.Opaque;
        Ambient = Theme.VisionAmbient;
    }

    /// <summary>The game's own lighting back (off, another screen, the visor taken off, or the breaker open).</summary>
    private void Restore()
    {
        Ambient = null;
        context.SmartVisionOn = false;
        if (!applied)
        {
            return;
        }
        GameMain.LightManager.LightingEnabled = savedLighting;
        GameMain.LightManager.LosAlpha = savedLosAlpha;
        GameMain.LightManager.LosMode = savedLosMode;
        applied = false;
    }

    /// <summary>Drops the last character once dead or removed (none counts as a new life just as a gone one does).</summary>
    private void ForgetGone()
    {
        if (lastLiving is { } character && (character.IsDead || character.Removed))
        {
            lastLiving = null;
        }
    }
}
