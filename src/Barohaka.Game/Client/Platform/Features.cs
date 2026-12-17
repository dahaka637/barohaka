using Barohaka.Client.Platform.Input;
using Barohaka.Client.Presentation;
using Barohaka.Core.Layout;
using Barohaka.Core.Diagnostics;
using Barohaka.Core.Settings;
using Barohaka.World;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Platform;

/// <summary>
/// What the runtime gives every feature: the world read this tick, who stands how to the player, the keys pressed this
/// tick, the settings, the journal, the texts and the camera's zoom limit. A feature reads the game only through this
/// and the world's readers.
/// </summary>
internal sealed class ClientContext(WorldFrame frame, RelationsView relations, KeyReader keys, Func<ModSettings> settings, Journal journal,
    Texts texts, ZoomLimit zoom, Action<Action<ModSettings>> changeSettings, Action forgive, Barohaka.Core.Runtime.FeatureHost host, Action retry)
{
    public WorldFrame Frame { get; } = frame;
    public RelationsView Relations { get; } = relations;
    public KeyReader Keys { get; } = keys;
    public ModSettings Settings => settings();

    /// <summary>How many features are stopped after repeated errors (the console's 'barohaka', for every player in the quick options).</summary>
    public int Stopped
    {
        get
        {
            int count = 0;
            foreach (Barohaka.Core.Runtime.Feature feature in host.Features)
            {
                count += feature.DisabledReason is not null ? 1 : 0; // tripped, or failed to start (paused ones come back by themselves)
            }
            return count;
        }
    }

    /// <summary>A failure in a feature outside its host's call (a widget's callback): counted against its breaker and logged.</summary>
    public void Report(Barohaka.Core.Runtime.Feature feature, Exception e) => host.ReportFailure(feature, e);

    /// <summary>Retries the features stopped after errors ('barohaka reset').</summary>
    public void RetryStopped() => retry();

    /// <summary>Forgives everyone the player holds a grudge with (alone at once; in multiplayer the server does).</summary>
    public void Forgive() => forgive();

    /// <summary>Changes the settings; they are written to disk a moment later, never on the key's tick.</summary>
    public void ChangeSettings(Action<ModSettings> change) => changeSettings(change);
    public Journal Journal { get; } = journal;
    public Texts Texts { get; } = texts;
    public ZoomLimit Zoom { get; } = zoom;

    /// <summary>Smart vision on and running (the vision feature sets it); the aim's lock and enhanced vision follow it.</summary>
    public bool SmartVisionOn { get; set; }

    /// <summary>The visor's gate is open this tick (worn, or a game without the visor): the gated features run.</summary>
    public bool VisorOn { get; internal set; }

    /// <summary>Rounds in flight, rays and explosions, fed by the round hooks; shared by the tracers, the map and the sonar.</summary>
    public World.RoundTracks Rounds { get; } = new(relations);

    /// <summary>What the intelligence knows beyond what is seen: the marked characters and items.</summary>
    public IntelFrame Intel { get; } = new();

    private World.Tactical.TacticalScene? tactical;

    /// <summary>What the maps and the sonar show, refreshed by whoever draws them (ten times a second at most).</summary>
    public World.Tactical.TacticalScene Tactical => tactical ??= new(this);

    /// <summary>The level's zones near the player, shared by the vision and the map.</summary>
    public World.Hazards.HazardReader Hazards { get; } = new();

    /// <summary>The HUD's pen, text cache and scale (set each HUD frame), for what draws inside the game's own passes.</summary>
    public HudFrame Hud { get; internal set; } = null!;

    /// <summary>What the aim shows, published at the end of its tick (the HUD and the map draw from it).</summary>
    public AimFrame Aim { get; } = new();
}

/// <summary>A feature that runs once per game tick.</summary>
internal interface ITicked
{
    /// <summary>One tick, after the world was read.</summary>
    void Tick(ClientContext context, float deltaTime);
}

/// <summary>A feature that steers the player's cursor (the game's Character.UpdateLocalCursor, twice a tick).</summary>
internal interface ICursorDriver
{
    /// <summary>After the game set the controlled character's cursor from the mouse.</summary>
    void AfterCursor(Character character);
}

/// <summary>
/// One frame of the HUD as features draw it: the pen and the text cache, the camera, the screen, the HUD's scale and the
/// layout every label goes through. Features first plan (reserve fixed boxes, request labels), the layout resolves once,
/// then they draw (design §6.8): no label covers another by construction.
/// </summary>
internal sealed class HudFrame(Pen pen, TextCache texts, HudLayout layout)
{
    public Pen Pen { get; } = pen;
    public TextCache Texts { get; } = texts;
    public HudLayout Layout { get; } = layout;
    public Camera Camera { get; internal set; } = null!;

    /// <summary>The screen, pixels.</summary>
    public Rectangle Screen { get; internal set; }

    /// <summary>The HUD's scale: the game's UI scale times the marks' size (Hud.Scale).</summary>
    public float Scale { get; internal set; } = 1f;

    /// <summary>The game time of this frame, seconds (the HUD's animations).</summary>
    public double Now { get; internal set; }
}

/// <summary>A feature that draws on the HUD, in two phases per frame.</summary>
internal interface IHudDrawer
{
    /// <summary>Reserves its fixed boxes and requests its labels.</summary>
    void Plan(HudFrame frame);

    /// <summary>Draws, with the labels where the layout put them.</summary>
    void Draw(SpriteBatch sb, HudFrame frame);
}

/// <summary>
/// A feature that paints inside the game's own drawing of the world (smart vision), through the runtime's world hooks
/// (<see cref="Hooks.VisionHooks"/>): the level's ambient light, the light map's rooms and characters, images made
/// before the world is drawn, and the finished frame. While it is off or paused the game draws its own way.
/// </summary>
internal interface IWorldPainter
{
    /// <summary>Right after the level set its ambient light (Level.DrawBack).</summary>
    void AfterLevelBack();

    /// <summary>The light map's room fill, into its open batch; true when painted (the game's own fill is then skipped).</summary>
    bool PaintRooms(SpriteBatch batch, Dictionary<Hull, Rectangle> rooms);

    /// <summary>The light map's character pass; true when painted (the game's own is then skipped).</summary>
    bool PaintCharacters(SpriteBatch batch, Camera cam, bool deformed);

    /// <summary>Before the world is drawn, when switching render targets is safe (after LightManager.UpdateObstructVision).</summary>
    void BeforeWorld(GraphicsDevice graphics, SpriteBatch batch, Camera cam);

    /// <summary>The world's frame finished (lit, veiled, grained), before the game shows it through its screen effects.</summary>
    void FrameDone(GraphicsDevice graphics, SpriteBatch batch);
}

/// <summary>A feature with widgets of the game's GUI this frame (GameScreen.AddToGUIUpdateList): a frame that takes a click.</summary>
internal interface IGuiLayer
{
    void AddToGuiUpdateList();
}

/// <summary>
/// A feature that draws on the sonar display (<see cref="SonarPainting"/>): it says how far the display is widened past
/// the instrument (1: not at all) and draws over it, inside the game's own sonar pass; and it may replace an encounter's
/// rough sonar marks with the submarine itself.
/// </summary>
internal interface ISonarPainter
{
    /// <summary>How far <paramref name="sonar"/>'s display is widened this pass (also what the navigation terminal reads).</summary>
    float WideningFor(object sonar);

    /// <summary>Over the sonar display, its view as the game just drew it.</summary>
    void DrawSonar(SpriteBatch sb, object sonar, Rectangle rect, Vector2 center, float scale, float radius);

    /// <summary>An encounter's sonar marks, as the game just made them; the painter may put others.</summary>
    void SonarLabels(SubmarineEncounterMission mission, ref IEnumerable<(LocalizedString Label, Vector2 Position)> labels);
}
