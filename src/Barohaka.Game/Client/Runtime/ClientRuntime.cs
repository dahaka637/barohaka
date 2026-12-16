using System.Text;
using Barohaka.Aim;
using Barohaka.Core.Diagnostics;
using Barohaka.Core.Settings;
using Barohaka.Diagnostics;
using Barohaka.Interface;
using Barohaka.Localization;
using Barohaka.Settings;
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Runtime;

/// <summary>
/// Composition root and owner of all client state (docs/02-architecture.md §4). Created once per process by
/// <see cref="Entry"/>; the game reaches it only through the static hook methods in <see cref="ClientHooks"/>, each of which
/// catches everything so a Barohaka failure can never propagate into the game.
/// </summary>
internal sealed class ClientRuntime
{
    public const string HarmonyId = "barohaka.client";

    private readonly Harmony harmony = new(HarmonyId);
    // Each edition keeps its own file: the public one holds values the special one would lose (docs/adr/0015). The first
    // time, the public one starts from the special one's file, so keys and options carry over.
    private readonly SettingsStore settings = Edition.Special ? new SettingsStore("settings.json")
        : new SettingsStore("public-settings.json", seedFrom: "settings.json", profile: PublicProfile.Apply);
    private readonly SectionProfiler profiler = new();
    private readonly ModuleHost host;
    private readonly ClientContext context;
#if SPECIAL
    private readonly SettingsTab tab;
#endif
    private readonly IUpdates[] updaters;
    private readonly ICursorHook[] cursorHooks;
    // Smart vision's passes inside the game's own drawing, run through the host like every other call into a module.
    private readonly Module? vision, sonarOverlay;
    private readonly IDrawsHud[] hudDrawers;
    private readonly IDrawsHudOverlay[] overlayDrawers;
    private readonly IDrawsSonar[] sonarDrawers;
    private readonly IGuiLayer[] guiLayers;
    private readonly IConsoleToggle[] consoleTogglers;
    private readonly Module[] updaterModules, cursorModules, hudModules, overlayModules, sonarModules, guiModules, consoleModules;
    private int syncedSettingsVersion = -1;
    private Level? lastLevel;
    private int cachedTextVersion = int.MinValue;
    private double nextLanguageCheck;

    private ClientRuntime()
    {
        host = new ModuleHost(profiler);
        context = new ClientContext(settings, profiler, host.ReportFailure);
#if SPECIAL
        tab = new SettingsTab(this);
#endif
        // The vision's modules are gated: with the headset required, on only while it is worn (docs/adr/0014).
        // First: its night vision is drawn under every other mark.
        host.Add(new Rendering.VisionModule(context), gated: true);
        // Tracers under the aim's marks; grenade warnings among the threats over the HUD.
        host.Add(new Combat.TracerModule(context), gated: true);
        host.Add(new AimModule(context), gated: true);
        host.Add(new Combat.GrenadeModule(context), gated: true);
        host.Add(new Tactical.MapModule(context), gated: true);
        host.Add(new Tactical.SonarOverlayModule(context), gated: true);
#if SPECIAL
        host.Add(new FreeCamera.FreeCameraModule(context), gated: true);
#endif
        host.Add(new QuickMenuModule(context), gated: true);
#if SPECIAL
        host.Add(new Spawn.SpawnModule(context));
#else
        host.Add(new Visor.VisorModule(context));
        // Not gated: taking the visor off must take its enhanced vision's buff away too (docs/adr/0016).
        host.Add(new Visor.EnhancedVisionModule(context, () => VisionLive));
#endif
        host.Add(new Threats.ThreatModule(context), gated: true);
        host.Add(new Intel.IntelModule(context), gated: true);
#if SPECIAL
        host.Add(new DiagnosticsModule(host));
#endif

        updaterModules = host.Modules.Where(m => m is IUpdates).ToArray();
        cursorModules = host.Modules.Where(m => m is ICursorHook).ToArray();
        vision = host.Modules.FirstOrDefault(m => m is Rendering.VisionModule);
        sonarOverlay = host.Modules.FirstOrDefault(m => m is Tactical.SonarOverlayModule);
        hudModules = host.Modules.Where(m => m is IDrawsHud).ToArray();
        overlayModules = host.Modules.Where(m => m is IDrawsHudOverlay).ToArray();
        sonarModules = host.Modules.Where(m => m is IDrawsSonar).ToArray();
        guiModules = host.Modules.Where(m => m is IGuiLayer).ToArray();
        consoleModules = host.Modules.Where(m => m is IConsoleToggle).ToArray();
        updaters = updaterModules.Cast<IUpdates>().ToArray();
        cursorHooks = cursorModules.Cast<ICursorHook>().ToArray();
        hudDrawers = hudModules.Cast<IDrawsHud>().ToArray();
        overlayDrawers = overlayModules.Cast<IDrawsHudOverlay>().ToArray();
        sonarDrawers = sonarModules.Cast<IDrawsSonar>().ToArray();
        guiLayers = guiModules.Cast<IGuiLayer>().ToArray();
        consoleTogglers = consoleModules.Cast<IConsoleToggle>().ToArray();
    }

    public static ClientRuntime? Instance { get; private set; }

    public SettingsStore Settings => settings;

    public ModuleHost Host => host;

#if SPECIAL
    /// <summary>The settings tab's edit state (one menu at a time).</summary>
    internal SettingsTab Tab => tab;
#endif

    internal ClientContext Context => context;

    /// <summary>Builds the runtime and installs the hooks. Runs on the game's loading thread, after content loaded.</summary>
    public static void Start()
    {
        var runtime = new ClientRuntime();
        runtime.settings.Load();
        Texts.Load();
        Texts.Select("auto");
        // Hooks and the console command go in on the main thread, which owns the game's lists and UI.
        Exception? failure = null;
        CrossThread.RequestExecutionOnMainThread(() =>
        {
            try
            {
                ClientHooks.Install(runtime.harmony);
#if SPECIAL
                SettingsTab.Install(runtime.harmony);
#endif
                ConsoleCommands.Register(runtime.harmony, Texts.Get("console.status.help"), runtime.Command);
#if !SPECIAL
                // Last: the game offers no way to take a settings page back, so it goes in once nothing else can fail.
                ModSettingsPanel.Register(runtime.settings);
#endif
            }
            catch (Exception e)
            {
                // Nothing of a runtime that never started may stay; undone here, on the thread that owns the game's lists.
                failure = e;
                runtime.harmony.UnpatchSelf();
                ConsoleCommands.Unregister();
            }
        });
        if (failure is not null)
        {
            runtime.context.Hostility.Close();
            throw new InvalidOperationException("installing the hooks failed", failure);
        }
        Instance = runtime;
        Log.Info("client", $"ready: {runtime.host.Modules.Count} modules, settings at {runtime.settings.Path}");
#if SPECIAL
        TestHarness.LoadIfRequested(runtime);
#endif
    }

    /// <summary>Removes every hook and command; the game continues as if Barohaka never ran.</summary>
    public static void Stop()
    {
        ClientRuntime? runtime = Instance;
        if (runtime is null)
        {
            return;
        }
        Instance = null;
        runtime.host.DisableAll();
        if (GameMain.GameScreen?.Cam is { } cam)
        {
            runtime.context.ZoomLimit.Restore(cam);
        }
        ConsoleCommands.Unregister();
        runtime.harmony.UnpatchSelf();
        runtime.context.Hostility.Close();
        Rendering.Draw.Reset();
    }

    /// <summary>Calls received from each hook (diagnostics, the watchdog and the scenario harness).</summary>
    internal long UpdateCount { get; private set; }
    internal long CursorCount { get; private set; }
    internal long HudCount { get; private set; }
    internal long SonarCount { get; private set; }

    internal void OnUpdate(float deltaTime)
    {
        UpdateCount++;
        host.EndTick(); // the previous tick's update, hooks and draws, as one sample per module
        double now = Timing.TotalTime;
#if SPECIAL
        const bool visionAllowed = true; // no headset in the special edition
#else
        bool visionAllowed = !Visor.VisorModule.Required || Visor.VisorModule.Worn(Character.Controlled);
#endif
        if (settings.Version != syncedSettingsVersion || visionAllowed != context.VisionAllowed)
        {
            syncedSettingsVersion = settings.Version;
            context.VisionAllowed = visionAllowed;
            Rendering.Draw.Opacity = settings.Current.Hud.Opacity;
            Input.Binding.InUse = Input.Binding.Chords(settings.Current);
            host.Sync(settings.Current, visionAllowed);
        }
        if (now >= nextLanguageCheck)
        {
            nextLanguageCheck = now + 1.0;
            Texts.Select("auto"); // the game's language, which may change while playing
        }
        Rendering.Draw.Scale = GUI.Scale * settings.Current.Hud.Scale;
        int textVersion = Rendering.TextCache.LayoutVersion(GUI.Scale);
        if (textVersion != cachedTextVersion)
        {
            // Every module measures with this cache; it must know the font before the first draw.
            cachedTextVersion = textVersion;
            context.TextCache.Reset(GUIStyle.SmallFont);
        }
        if (Level.Loaded != lastLevel)
        {
            lastLevel = Level.Loaded;
            context.Hostility.Clear();
            context.Scene.Reset();
            host.RoundChanged();
        }
        if (Character.Controlled is { } me)
        {
            context.SceneFocus = context.FreeCameraActive ? context.FreeCameraPosition
                : context.FireControl.Active ? context.FireControl.Pivot
                : me.WorldPosition;
            // Who turned on the player or the crew (aiming, firing, blows, the server's reports): watched before the
            // modules read it, whatever the player holds.
            try
            {
                context.Hostility.Watch(me, now);
            }
            catch (Exception e)
            {
                Log.Error("hostility", e);
            }
        }
        for (int i = 0; i < updaters.Length; i++)
        {
            host.Run(updaterModules[i], (updaters[i], deltaTime), static (_, state) => state.Item1.Update(state.deltaTime));
        }
        // While its breaker pauses the vision, its update does not run to hold the light it set: the game's own comes back.
        if (vision is Rendering.VisionModule { Enabled: true } paused && !VisionLive)
        {
            paused.Restore();
        }
        context.ZoomLimit.Apply(GameMain.GameScreen.Cam);
    }

    /// <summary>Camera.MoveCamera prefix: the zoom limit adjusts the game screen camera's offset just before it moves.</summary>
    internal void OnMoveCamera(Camera cam)
    {
        if (cam == GameMain.GameScreen?.Cam)
        {
            context.ZoomLimit.BeforeMove(cam);
        }
    }

    /// <summary>Camera.MoveCamera postfix: the game's own offset back (<see cref="ZoomLimit.AfterMove"/>).</summary>
    internal void OnMovedCamera(Camera cam)
    {
        if (cam == GameMain.GameScreen?.Cam)
        {
            context.ZoomLimit.AfterMove(cam);
        }
    }

    internal void OnLocalCursor(Character character)
    {
        CursorCount++;
        for (int i = 0; i < cursorHooks.Length; i++)
        {
            host.Run(cursorModules[i], (cursorHooks[i], character), static (_, state) => state.Item1.AfterLocalCursor(state.character));
        }
    }

    internal void OnDrawHud(SpriteBatch spriteBatch, Camera cam)
    {
        HudCount++;
        if (GUI.DisableHUD)
        {
            return;
        }
        context.Labels.Clear();
        for (int i = 0; i < hudDrawers.Length; i++)
        {
            host.Run(hudModules[i], (hudDrawers[i], spriteBatch, cam), static (_, state) => state.Item1.DrawHud(state.spriteBatch, state.cam));
        }
    }

    internal void OnDrawHudOverlay(SpriteBatch spriteBatch, Camera cam)
    {
        if (GUI.DisableHUD)
        {
            return;
        }
        for (int i = 0; i < overlayDrawers.Length; i++)
        {
            host.Run(overlayModules[i], (overlayDrawers[i], spriteBatch, cam), static (_, state) => state.Item1.DrawHudOverlay(state.spriteBatch, state.cam));
        }
    }

    /// <summary>An explosion went off (also on clients, from the server's event): the round tracks show its burst.</summary>
    internal void OnExploded(Microsoft.Xna.Framework.Vector2 at, float radius, Character? attacker) =>
        context.Scene.Tracks.Exploded(at, radius, attacker, Timing.TotalTime);

    internal void OnRoundLaunched(Barotrauma.Items.Components.Projectile projectile, Character? user)
    {
        // The hostility first: a submarine's first round at the players already gets the hostile trail.
        context.Hostility.NoteLaunch(projectile);
        context.Scene.Tracks.Launched(projectile, user, Timing.TotalTime);
    }

    /// <summary>
    /// Smart vision's passes inside the game's drawing (the tube on the finished frame, the outlines, the light map's
    /// characters, the ambient light), through the host: a failing pass trips the vision's breaker and shows in its
    /// timing, and while the vision is paused or off the game draws its own way.
    /// </summary>
    internal void OnFrameDone(Microsoft.Xna.Framework.Graphics.GraphicsDevice graphics, Microsoft.Xna.Framework.Graphics.SpriteBatch batch)
    {
        if (vision is not null)
        {
            host.Run(vision, (graphics, batch), static (_, state) => Rendering.VisionModule.Tube(state.graphics, state.batch));
        }
    }

    internal void OnObstructVision(Microsoft.Xna.Framework.Graphics.GraphicsDevice graphics, Microsoft.Xna.Framework.Graphics.SpriteBatch batch, Camera cam)
    {
        if (vision is not null)
        {
            host.Run(vision, (graphics, batch, cam), static (_, state) => Rendering.VisionModule.PrepareOutlines(state.graphics, state.batch, state.cam));
        }
    }

    /// <summary>True when the vision painted the light map's characters itself (the game's own pass is then skipped).</summary>
    internal bool OnPaintCharacters(Microsoft.Xna.Framework.Graphics.SpriteBatch batch, Camera cam, bool deformed) =>
        vision is not null && host.Ask(vision, (batch, cam, deformed), static (_, state) => Rendering.VisionModule.PaintCharacters(state.batch, state.cam, state.deformed));

    /// <summary>True while one of the mod's windows is open: Escape is then its own (to close a pop-up, then the window), never the pause menu's.</summary>
    internal bool WindowTakesEscape => Input.InputGuard.Window is not null;

    /// <summary>True while the sonar overlay runs (enabled and not paused by its breaker): it shows submarines as they are.</summary>
    internal bool SonarOverlayLive => sonarOverlay is { Enabled: true } && sonarOverlay.Breaker.Allows(Timing.TotalTime);

    /// <summary>True while the vision runs (enabled and not paused by its breaker): its hooks act only then.</summary>
    internal bool VisionLive => vision is { Enabled: true } && vision.Breaker.Allows(Timing.TotalTime);

    internal void OnLevelBack()
    {
        if (vision is not null)
        {
            host.Run(vision, 0, static (_, _) => Rendering.VisionModule.ApplyAmbient());
        }
    }

    /// <summary>Character.AddAttacker postfix: a blow that did damage (the hostility between allies).</summary>
    internal void OnBlow(Character victim, Character? attacker, float damage) => context.Hostility.NoteBlow(victim, attacker, damage);

    /// <summary>An instant ray was traced; its ends may be in a submarine's local space, as the game's tracer handles them.</summary>
    internal void OnRayTraced(Barotrauma.Items.Components.Projectile projectile, Microsoft.Xna.Framework.Vector2 start, Microsoft.Xna.Framework.Vector2 end)
    {
        context.Scene.Tracks.Traced(projectile, ToWorld(start), ToWorld(end), Timing.TotalTime);

        static Microsoft.Xna.Framework.Vector2 ToWorld(Microsoft.Xna.Framework.Vector2 position) =>
            Submarine.FindContainingInLocalCoordinates(position) is { } containing ? position + containing.Position : position;
    }

    internal void OnBeforeDrawSonar(object sonar)
    {
        for (int i = 0; i < sonarDrawers.Length; i++)
        {
            host.Run(sonarModules[i], (sonarDrawers[i], sonar), static (_, state) => state.Item1.BeforeDrawSonar(state.sonar));
        }
    }

    internal void OnSteering(Barotrauma.Items.Components.Steering steering, bool drawing, bool before)
    {
        for (int i = 0; i < sonarDrawers.Length; i++)
        {
            host.Run(sonarModules[i], (sonarDrawers[i], steering, drawing, before), static (_, state) =>
            {
                if (state.before)
                {
                    state.Item1.BeforeSteering(state.steering, state.drawing);
                }
                else
                {
                    state.Item1.AfterSteering();
                }
            });
        }
    }

    internal void OnDrawSonar(SpriteBatch spriteBatch, object sonar, Microsoft.Xna.Framework.Rectangle rect)
    {
        SonarCount++;
        for (int i = 0; i < sonarDrawers.Length; i++)
        {
            host.Run(sonarModules[i], (sonarDrawers[i], spriteBatch, sonar, rect), static (_, state) => state.Item1.DrawSonar(state.spriteBatch, state.sonar, state.rect));
        }
    }

    internal void OnGuiUpdateList()
    {
        for (int i = 0; i < guiLayers.Length; i++)
        {
            host.Run(guiModules[i], guiLayers[i], static (_, layer) => layer.AddToGuiUpdateList());
        }
    }

    /// <summary>True when a module took the console key.</summary>
    internal bool OnConsoleToggle()
    {
        for (int i = 0; i < consoleTogglers.Length; i++)
        {
            if (host.Ask(consoleModules[i], consoleTogglers[i], static (_, toggler) => toggler.ConsumeConsoleToggle()))
            {
                return true;
            }
        }
        return false;
    }

    private void Command(string[] args)
    {
        if (args.Length > 0 && args[0].Equals("reset", StringComparison.OrdinalIgnoreCase))
        {
            host.ResetFailures();
            syncedSettingsVersion = -1;
            Log.Info("console", "failures cleared; modules will restart");
            return;
        }
        var report = new StringBuilder("Barohaka ").Append(typeof(ClientRuntime).Assembly.GetName().Version);
        foreach (Module module in host.Modules)
        {
            var (mean, p95, max) = module.Stats?.Summarize() ?? default;
            report.Append('\n').Append(module.Name).Append(": ")
                .Append(module.Enabled ? "on" : module.DisabledReason is null ? "off" : $"off ({module.DisabledReason})")
                .Append($" · {mean:0.000}/{p95:0.000}/{max:0.000} ms (mean/p95/max)");
        }
        Log.Info("console", report.ToString());
    }
}
