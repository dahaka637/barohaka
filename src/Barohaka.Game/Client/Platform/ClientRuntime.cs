using System.Reflection;
using Barohaka.Client.Platform.Hooks;
using Barohaka.Core.Diagnostics;
using Barohaka.Core.Runtime;
using Barohaka.Core.Settings;
using Barohaka.Platform;
using Barohaka.Visor;
using Barohaka.World;
using Barotrauma;
using Barotrauma.Plugins;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Platform;

/// <summary>
/// The client's runtime: the log, journal, settings, the world read each tick, relations, the features it is given and
/// every hook into the game. It is built and taken down on the game's main thread. The game cannot take an official hook
/// back (its DeregisterHook removes nothing), so each hook first checks that this runtime is alive; every hook body
/// catches what it throws, since the game does not. It knows no feature by name: the plugin composes them.
/// </summary>
internal sealed class ClientRuntime
{
    /// <summary>The running runtime, for the Harmony patches, which are static methods. Null while stopped.</summary>
    internal static ClientRuntime? Current;

    private readonly ModLog log = new(() => Timing.TotalTime);
    private readonly SectionProfiler profiler = new();
    private readonly FeatureHost host;
    private readonly SettingsStore settings;
    private readonly Journal journal;
    private readonly Texts texts = new();
    private readonly WorldFrame frame = new();
    private readonly Input.KeyReader keys = new();
    private readonly ZoomLimit zoom = new();
    private readonly RelationsLink relations;
    private readonly VisorLink visor;
    private readonly ClientContext context;
    private readonly List<Feature> ticked = [];
    private readonly HudDrawing hudDrawing;
    private readonly Settings.SettingsPanel panel;
    private Harmony? harmony;
    private IDebugConsole? console;
    private bool alive;
    private bool gateOpen = true;
    private int syncedSettings = -1;

    // What a hook hands its body, kept in a field so the body is a static lambda: no closure per call.
    private float tickDelta;
    private Camera? movingCamera;
    private SpriteBatch? drawBatch;
    private Camera? drawCamera;

    private ClientRuntime()
    {
        journal = new Journal(ModFolder.File("journal"), () => Timing.TotalTime);
        settings = new SettingsStore(ModFolder.File("public-settings.json"), () => Timing.TotalTime, m => log.Warn("settings", m));
        host = new FeatureHost(profiler, () => Timing.TotalTime, log.Error, log.Warn, (area, m) => journal.Write("feature", area, m));
        relations = new RelationsLink(frame, () => Timing.TotalTime, e => log.Error("blows", e));
        visor = new VisorLink(frame, journal, log.Error);
        context = new ClientContext(frame, relations.View, keys, () => settings.Current, journal, texts, zoom, settings.Update, relations.Forgive, host);
        hudDrawing = new HudDrawing(host);
        context.Hud = hudDrawing.Frame;
        Painting = new WorldPainting(host, () => alive, log.Warn);
        // Applied from the menu (the main menu too): written at once, as the game may quit before the next tick.
        panel = new Settings.SettingsPanel(() => settings.Current, change => { settings.Update(change); settings.Flush(); }, texts, e => log.Error("settings", e));
        Gui = new GuiLayers(host, () => alive);
        Cursor = new CursorDrivers(host, () => alive);
        Sonar = new SonarPainting(host, () => alive);
    }

    /// <summary>The world hooks' painters.</summary>
    internal WorldPainting Painting { get; }

    /// <summary>The features with widgets of the game's GUI, and those that steer the cursor.</summary>
    internal GuiLayers Gui { get; }

    internal CursorDrivers Cursor { get; }

    /// <summary>The sonar hooks' painter and the one place its zoom is written and put back.</summary>
    internal SonarPainting Sonar { get; }

    /// <summary>What every feature gets, for the hooks that feed the shared readers.</summary>
    internal ClientContext Context => context;

    /// <summary>Retries the features stopped after errors: their failures forgotten and the host synced on the next tick.</summary>
    private void RetryStopped()
    {
        host.ResetFailures();
        syncedSettings = -1;
    }

    /// <summary>A failure in a hook outside any feature: logged, the game goes on.</summary>
    internal void Report(string area, Exception e) => log.Error(area, e);

    /// <summary>
    /// Starts the client's part with the features <paramref name="compose"/> makes (gated ones run only with the visor
    /// on); null when the game changed under the mod or a hook could not go in (all undone).
    /// </summary>
    public static ClientRuntime? Start(Assembly self, Func<ClientContext, IEnumerable<(Feature Feature, bool Gated)>> compose)
    {
        ClientRuntime? started = null;
        CrossThread.RequestExecutionOnMainThread(() => started = Startup.Contained(() => new ClientRuntime().TryStart(self, compose)));
        return started;
    }

    private ClientRuntime? TryStart(Assembly self, Func<ClientContext, IEnumerable<(Feature Feature, bool Gated)>> compose)
    {
        console = Services.Get<IDebugConsole>(out _);
        log.Attach(console, journal);
        journal.Session(GameMain.Version.ToString(), Startup.Version(self));
        // First: without the headers a server's message is misread; the handler checks alive, so a failed start ignores it.
        IGameNetwork? network = Net.Register(log);
        network?.RegisterHandler<BarohakaNet, RelationsMessage>(BarohakaNet.Relations, message => Guard("relations", r => r.relations.Receive(message)));
        if (!Startup.Compatible(self, log))
        {
            journal.Flush();
            return null;
        }
        try
        {
            settings.Load();
            foreach (var (feature, gated) in compose(context))
            {
                host.Add(feature, gated);
                (feature is ITicked ? ticked : null)?.Add(feature);
                Cursor.Add(feature);
                hudDrawing.Add(feature);
                Painting.Add(feature);
                Gui.Add(feature);
                Sonar.Add(feature);
            }
            harmony = Services.Get<IHarmonyProvider>(out string? why)?.GetHarmony() ?? throw new InvalidOperationException($"no Harmony from the game: {why}");
            ISimpleHookService hooks = Services.Get<ISimpleHookService>(out why) ?? throw new InvalidOperationException($"no hook service from the game: {why}");
            hooks.RegisterHook<PluginOnCharacterCreated>(character => Guard("blows", r => r.relations.Watch(character)));
            frame.Refresh();
            relations.Attach(network, frame);
            hooks.RegisterHook<PluginRoundStartedDelegate>(_ => Guard("round", static r => r.RoundChanged(started: true)));
            hooks.RegisterHook<PluginRoundEndedDelegate>(_ => Guard("round", static r => r.RoundChanged(started: false)));
            hooks.RegisterHook<PluginOnPostUpdateDelegate>(_ => Guard("after", static r => r.AfterUpdate()));
            if (console is not null)
            {
                ConsoleCommand.Register(console, texts.Get("console.status.help"), host, RetryStopped);
            }
            alive = true;
            Current = this;
            AllHooks.Install(harmony, visor.Gunnery, log.Error);
            // Escape is the open window's (it closes it) or the key capture's, never the pause menu's.
            hooks.RegisterHook<PluginHandleEscapeKeyDelegate>(() => Guard("escape", static r => r.keys.WindowOpen || r.panel.Capturing));
            panel.Register(m => log.Warn("settings", m)); // last: a page left up after a failed start would apply into a store never written
        }
        catch (Exception e)
        {
            log.Error("start", e);
            Stop();
            return null;
        }
        log.Info("client", $"ready: {host.Features.Count} features, settings at {settings.Path}");
        return this;
    }

    /// <summary>Takes every hook, patch and command out, each step on its own; the game goes on as if Barohaka never ran.</summary>
    public void Stop() => CrossThread.RequestExecutionOnMainThread(() =>
    {
        alive = false;
        if (Current == this)
        {
            Current = null;
        }
        Shutdown.Run((step, e) => log.Error($"stop.{step}", e),
            ("features", host.DisableAll),
            ("zoom", () => { if (GameMain.GameScreen?.Cam is { } cam) { zoom.Restore(cam); } }),
            ("visor", visor.Stop),
            ("relations", relations.Stop),
            ("world", frame.Clear),
            ("hud", hudDrawing.Dispose),
            ("settings page", panel.Unregister),
            ("patches", () => harmony?.UnpatchSelf()),
            ("command", () => console?.DeregisterCommand(ConsoleCommand.Name)),
            ("settings", settings.Flush),
            ("journal", journal.Flush));
    });

    /// <summary>One game tick (<see cref="TickHook"/>).</summary>
    internal void Tick(double deltaTime)
    {
        tickDelta = (float)deltaTime;
        Guard("tick", static r => r.Update(r.tickDelta));
    }

    /// <summary>
    /// The mod's HUD this frame (<see cref="DrawHudHook"/>), on the game screen for the controlled character only (the sub editor draws a dummy's)
    /// and not while the game's HUD is hidden: every drawer plans, the layout resolves once, every drawer draws. Guarded:
    /// nothing outside the drawers' own breakers reaches the game's drawing.
    /// </summary>
    internal void DrawHud(Character character, SpriteBatch sb, Camera cam)
    {
        if (!alive || GUI.DisableHUD || character != Character.Controlled || Screen.Selected != GameMain.GameScreen)
        {
            return;
        }
        (drawBatch, drawCamera) = (sb, cam);
        Guard("hud", static r => r.hudDrawing.Draw(r.drawBatch!, r.drawCamera!, r.settings.Current));
        (drawBatch, drawCamera) = (null, null);
    }

    /// <summary>Before the game screen's camera moves, and <paramref name="moved"/> after (<see cref="CameraHook"/>).</summary>
    internal void MoveCamera(Camera cam, bool moved)
    {
        if (cam == GameMain.GameScreen?.Cam)
        {
            movingCamera = cam;
            Guard("zoom", moved ? static r => r.zoom.AfterMove(r.movingCamera!) : static r => r.zoom.BeforeMove(r.movingCamera!));
        }
    }

    private void Update(float deltaTime)
    {
        host.EndTick();
        keys.Update(settings.Current);
        frame.Refresh();
        relations.Update(Timing.TotalTime);
        context.Rounds.Update(Timing.TotalTime);
        foreach (Feature feature in ticked)
        {
            host.Run(feature, (context, deltaTime), static (f, s) => ((ITicked)f).Tick(s.context, s.deltaTime));
        }
        if (GameMain.GameScreen?.Cam is { } cam)
        {
            zoom.Apply(cam);
        }
        visor.Update();
    }

    /// <summary>
    /// After every update on every screen, paused too (the tick runs only on the game screen): the features synced, the
    /// gate shut off the game screen (quitting mid-round fires no round hook), and the deferred writes.
    /// </summary>
    private void AfterUpdate()
    {
        bool gate = VisorRules.GateOpen(Screen.Selected == GameMain.GameScreen, EnhancedVision.InGame, EnhancedVision.Worn(Character.Controlled));
        context.VisorOn = gate;
        if (settings.Version != syncedSettings || gate != gateOpen)
        {
            syncedSettings = settings.Version;
            gateOpen = gate;
            host.Sync(settings.Current, gateOpen);
        }
        settings.FlushIfDue();
        journal.FlushIfDue();
    }

    private void RoundChanged(bool started)
    {
        journal.Write("round", "client", started ? $"started, {(GameMain.IsMultiplayer ? "multiplayer" : "single player")}" : "ended");
        relations.RoundChanged(started);
        context.Hazards.Clear(); // the last level's triggers go, whoever reads them
        context.Rounds.Clear();
        context.Tactical.Reset();
        Sonar.Forget();
        visor.RoundChanged();
        host.RoundChanged();
        syncedSettings = -1; // a feature that could not start is tried again on the next tick, not only when the gate flips
        settings.Flush();
        journal.Flush();
    }

    /// <summary>Like <see cref="Guard(string, Action{ClientRuntime})"/> for a hook that answers: false when not alive or failing.</summary>
    private bool Guard(string area, Func<ClientRuntime, bool> body)
    {
        try
        {
            return alive && body(this);
        }
        catch (Exception e)
        {
            log.Error(area, e);
            return false;
        }
    }

    /// <summary>Runs a hook's body only while alive, catching what it throws (the game does not).</summary>
    private void Guard(string area, Action<ClientRuntime> body)
    {
        if (!alive)
        {
            return;
        }
        try
        {
            body(this);
        }
        catch (Exception e)
        {
            log.Error(area, e);
        }
    }
}
