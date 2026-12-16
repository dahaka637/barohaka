using System.Text;
using System.Text.Json;
using Barohaka.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.Core.Mathematics;
using Barohaka.Core.Targeting;
using Barohaka.Runtime;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace Barohaka.Scenarios;

/// <summary>
/// Scripted in-game scenario for the aim module (docs/06 §3): quick-starts a singleplayer sandbox in a fixed sub, seats the
/// player at a turret's periscope, spawns creatures in front of the turret, locks, measures how closely the barrel follows
/// the solution, fires through the player's own shoot input, and writes a JSON report, then quits the game.
/// Every stage has a timeout; a stage that cannot complete is reported with its reason rather than hanging.
/// </summary>
public static class Harness
{
    /// <summary>The submarine and, optionally, the turret to sit at (profiles: e.g. Barsuk with its pulse laser).</summary>
    private static readonly string Sub = Environment.GetEnvironmentVariable("BAROHAKA_SCENARIO_SUB") is { Length: > 0 } sub ? sub : "Humpback";
    private static readonly string? TurretFilter = Environment.GetEnvironmentVariable("BAROHAKA_SCENARIO_TURRET") is { Length: > 0 } wanted ? wanted : null;
    private const string Creature = "crawler";
    private const double StageTimeout = 40;
    private const double TrackSeconds = 8;
    private const double MaxTrackSeconds = 25;
    private const int MinTrackingSamples = 400;
    private const double FireSeconds = 12;

    private static readonly Harmony Harmony = new("barohaka.scenarios");
    private static readonly Dictionary<string, object?> Report = new();
    private static readonly List<string> Log = [];
    private static readonly List<double> TrackingErrors = [];
    private static readonly List<string> Samples = [];
    private static double nextSample;
    private static readonly AccessTools.FieldRef<Turret, float> TargetRotation = AccessTools.FieldRefAccess<Turret, float>("targetRotation");
    private static readonly List<Character> Spawned = [];
    private static ClientRuntime runtime = null!;
    private static Stage stage = Stage.WaitMenu;
    private static double stageStarted;
    private static Item? periscope;
    private static Turret? turret;
    private static bool shoot;
    private static int shotsRequested;
    private static double lockedAt;
    private static double trackingSince = double.NaN;
    private static bool trackingConverged;
    private static float startVitality;

    /// <summary>Gunner profile: the weapons skill to give the player (unset keeps the character's own).</summary>
    private static readonly float? Skill = float.TryParse(Environment.GetEnvironmentVariable("BAROHAKA_SCENARIO_SKILL"),
        System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float skill) ? skill : null;

    /// <summary>Cruise profile: the submarine's speed (m/s, along +X) from the spawn to the end of firing, so the rounds
    /// inherit its motion; stopped before the harpoon stage.</summary>
    private static readonly float? Cruise = float.TryParse(Environment.GetEnvironmentVariable("BAROHAKA_SCENARIO_CRUISE"),
        System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float cruise) ? cruise : null;

    /// <summary>Turret profile: widens the turret's arc to this many degrees around its centre (unset keeps the sub's).</summary>
    private static readonly float? Arc = float.TryParse(Environment.GetEnvironmentVariable("BAROHAKA_SCENARIO_ARC"),
        System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float arc) ? arc : null;

    /// <summary>Multiplayer mode: the client joins a server whose own harness seats it and spawns the creatures.</summary>
    private static readonly bool Multiplayer = Environment.GetEnvironmentVariable("BAROHAKA_SCENARIO_MODE") == "mp";

    private enum Stage { WaitMenu, WaitRound, Templates, Seat, Spawn, Lock, Track, Fire, Harpoon, Armor, Camera, Catalog, Settings, Sonar, Handheld, RemoteCamera, Done }

    public static void Start(object clientRuntime)
    {
        runtime = (ClientRuntime)clientRuntime;
        // The game window runs unattended: a singleplayer round must not pause when it loses focus (not saved to disk).
        GameSettings.Config config = GameSettings.CurrentConfig;
        config.PauseOnFocusLost = false;
        GameSettings.SetCurrentConfig(in config);
        Harmony.Patch(AccessTools.Method(typeof(GameMain), "Update"), postfix: new HarmonyMethod(typeof(Harness), nameof(Tick)));
        Harmony.Patch(AccessTools.Method(typeof(Character), nameof(Character.UpdateLocalCursor)), postfix: new HarmonyMethod(typeof(Harness), nameof(AfterCursor)));
        Harmony.Patch(AccessTools.Method(typeof(GameScreen), nameof(GameScreen.Update)), postfix: new HarmonyMethod(typeof(Harness), nameof(CountScreenUpdate)));
        Harmony.Patch(AccessTools.Method(typeof(GameMain), "Draw"), postfix: new HarmonyMethod(typeof(Harness), nameof(AfterDraw)));
        Harmony.Patch(AccessTools.Method(typeof(GameScreen), nameof(GameScreen.AddToGUIUpdateList)), postfix: new HarmonyMethod(typeof(Harness), nameof(AddMenuToGui)));
        Note("harness started");
    }

    private static void Note(string text) => Log.Add($"{Timing.TotalTime:0.00} {text}");

    private static readonly Queue<string> PendingShots = new();
    private static readonly List<string> Shots = [];

    /// <summary>Asks for a screenshot of the next fully drawn frame (saved next to the report).</summary>
    private static void Screenshot(string name) => PendingShots.Enqueue(name);

    private static void AfterDraw()
    {
        if (PendingShots.Count == 0)
        {
            return;
        }
        string name = PendingShots.Dequeue();
        try
        {
            var device = GameMain.Instance.GraphicsDevice;
            int width = device.PresentationParameters.BackBufferWidth, height = device.PresentationParameters.BackBufferHeight;
            var pixels = new Color[width * height];
            device.GetBackBufferData(pixels);
            using var texture = new Microsoft.Xna.Framework.Graphics.Texture2D(device, width, height);
            texture.SetData(pixels);
            string folder = Path.GetDirectoryName(Environment.GetEnvironmentVariable("BAROHAKA_SCENARIO_REPORT") ?? Path.GetTempPath())!;
            string path = Path.Combine(folder, $"{Shots.Count + 1:00}-{name}.png");
            using FileStream stream = File.Create(path);
            texture.SaveAsPng(stream, width, height);
            Shots.Add(path);
        }
        catch (Exception e)
        {
            Note($"screenshot {name} failed: {e.Message}");
        }
    }

    private static void Advance(Stage next)
    {
        Note($"stage {stage} -> {next}");
        stage = next;
        stageStarted = Timing.TotalTime;
    }

    private static long harnessScreenUpdates, harnessCursorCalls;

    private static void CountScreenUpdate() => harnessScreenUpdates++;

    private static void AfterCursor(Character __instance)
    {
        harnessCursorCalls++;
        if (__instance == Character.Controlled && shoot)
        {
            __instance.SetInput(InputType.Shoot, hit: true, held: true);
        }
        if (__instance == Character.Controlled && aimHeld)
        {
            __instance.SetInput(InputType.Aim, hit: false, held: true);
        }
        if (__instance == Character.Controlled && aimAtWorld is { } world)
        {
            // The player's aim set directly, independent of the OS pointer and the screen's geometry or scaling.
            __instance.CursorPosition = __instance.Submarine is null ? world : world - __instance.Submarine.Position;
        }
    }

    /// <summary>Where the harness points the player's own aim (world display units), or null to leave the cursor alone.</summary>
    private static Vector2? aimAtWorld;

    private static void Tick()
    {
        try
        {
            Step();
        }
        catch (Exception e)
        {
            Fail($"harness exception: {e}");
        }
    }

    private static void Step()
    {
        double now = Timing.TotalTime;
        if (stage != Stage.WaitMenu && stage != Stage.Done && !(Multiplayer && stage == Stage.WaitRound) && now - stageStarted > StageTimeout)
        {
            Fail($"timeout in stage {stage}");
            return;
        }
        AimModule? aim = runtime.Host.Modules.OfType<AimModule>().FirstOrDefault();
        if (Cruise is { } speed && !Multiplayer && Submarine.MainSub is { } own)
        {
            if (stage is Stage.Spawn or Stage.Lock or Stage.Track or Stage.Fire)
            {
                own.Velocity = new Vector2(speed, 0f);
                Report["cruise"] = speed;
            }
            else if (stage == Stage.Harpoon && own.Velocity.LengthSquared() > 0.01f && !HarpoonReport.ContainsKey("loaded"))
            {
                own.Velocity = Vector2.Zero;
            }
        }
        if (stage != Stage.WaitMenu)
        {
            DismissLoadingScreen();
            Unpause();
        }
        switch (stage)
        {
            case Stage.WaitMenu:
                if (Multiplayer && GameMain.Instance.HasLoaded)
                {
                    runtime.Settings.Update(s => { s.Map.Visible = true; s.Hud.Diagnostics = true; s.General.FreeCamera = true; });
                    Report["mode"] = "multiplayer";
                    Advance(Stage.WaitRound);
                }
                else if (Screen.Selected == GameMain.MainMenuScreen && GameMain.Instance.HasLoaded)
                {
                    CheckSettingsTab();
                    runtime.Settings.Update(s => { s.Map.Visible = true; s.Hud.Diagnostics = true; s.Aim.WeaponZoom = 4f; s.General.FreeCamera = true; });
                    GameMain.MainMenuScreen.QuickStart(fixedSeed: true, sub: Sub.ToIdentifier());
                    Advance(Stage.WaitRound);
                }
                break;

            case Stage.WaitRound when Multiplayer:
                if (stage == Stage.WaitRound && now - stageStarted > 170)
                {
                    Fail("never got into a round on the server");
                }
                else if (GameMain.Client is not null && GameMain.GameSession?.IsRunning == true && Character.Controlled is not null && aim?.HasWeapon == true)
                {
                    Report["ping"] = GameMain.Client.Ping.TryUnwrap(out int ping) ? ping : -1;
                    Report["turret"] = aim.Weapon.Item.Prefab.Identifier.Value;
                    Report["skillDynamics"] = aim.Weapon.Dynamics.ToString();
                    Advance(Stage.Spawn);
                }
                break;

            case Stage.WaitRound:
                if (GameMain.GameSession?.IsRunning == true && Character.Controlled is not null && Level.Loaded is not null && now - stageStarted > 3)
                {
                    Report["patches"] = DescribePatches();
                    Report["sub"] = Submarine.MainSub?.Info.Name;
                    // The sandbox starts with the reactor off; the sonar overlay only draws on a powered display.
                    foreach (Item item in Item.ItemList.Where(i => i.Submarine == Submarine.MainSub))
                    {
                        if (item.GetComponent<Reactor>() is { } reactor)
                        {
                            reactor.PowerOn = true;
                            reactor.AutoTemp = true;
                        }
                    }
                    Report["level"] = Level.Loaded.Seed;
                    FindTurret(requireAmmo: true);
                    if (turret is null && TurretFilter is not null)
                    {
                        // A profile's turret may start the round unloaded (the Barsuk's pulse laser): load it.
                        FindTurret(requireAmmo: false);
                        if (turret is not null)
                        {
                            Report["ammoLoaded"] = ReplaceAmmo(turret, AmmoFor(turret.Item.Prefab.Identifier.Value));
                        }
                    }
                    if (turret is null)
                    {
                        Fail("no periscope-operated turret with ammunition found");
                        return;
                    }
                    Character.Controlled.TeleportTo(periscope!.WorldPosition);
                    Advance(Stage.Templates);
                }
                break;

            case Stage.Templates:
                TemplatesStep(now);
                break;

            case Stage.Seat:
                if (Skill is { } weaponsSkill && Character.Controlled!.Info is { } info && !Report.ContainsKey("weaponsSkill"))
                {
                    info.SetSkillLevel("weapons".ToIdentifier(), weaponsSkill);
                    Report["weaponsSkill"] = weaponsSkill;
                }
                if (Arc is { } span && !Report.ContainsKey("arc"))
                {
                    Vector2 limits = turret!.RotationLimits;
                    float center = (limits.X + limits.Y) / 2f;
                    turret.RotationLimits = new Vector2(center - span / 2f, center + span / 2f);
                    Report["arc"] = $"{limits} -> {turret.RotationLimits}";
                }
                if (Character.Controlled!.SelectedItem != periscope)
                {
                    periscope!.TryInteract(Character.Controlled, ignoreRequiredItems: true, forceSelectKey: true);
                }
                else if (aim?.HasWeapon == true)
                {
                    Report["turret"] = turret!.Item.Prefab.Identifier.Value;
                    Report["readiness"] = aim.Weapon.Readiness.ToString();
                    Report["shot"] = aim.Weapon.ShotKnown ? aim.Weapon.Shot.ToString() : null;
                    Report["skillDynamics"] = aim.Weapon.Dynamics.ToString();
                    SpawnCreatures(aim);
                    Advance(Stage.Spawn);
                }
                break;

            case Stage.Spawn:
                if (aim is not null && Report.ContainsKey("lockedTarget"))
                {
                    Reinforce(aim, now); // back here after a dropped lock: the first creatures may be out of reach
                }
                if (aim is not null && now - stageStarted > 5 && !Report.ContainsKey("targetsAtSpawn"))
                {
                    Report["targetsAtSpawn"] = aim.Scanner.Targets.Select(t => $"{t.Kind} {t.Id} d={t.Distance:0.0}m {t.Solution.Status} blocked={t.Blocked} t={t.Solution.FlightTime:0.00}s").ToList();
                }
                if (aim is not null && aim.Scanner.Targets.Any(t => t.Shootable && t.Kind == TargetKind.Creature))
                {
                    Report["targetsSeen"] = aim.Scanner.Targets.Count;
                    Advance(Stage.Lock);
                }
                break;

            case Stage.Lock:
                Reinforce(aim!, now);
                if (now - stageStarted > 2 && !Report.ContainsKey("lockDiagnosis"))
                {
                    Report["lockDiagnosis"] = new Dictionary<string, object?>
                    {
                        ["phase"] = aim!.Assist.Phase.ToString(),
                        ["targetId"] = aim.Assist.TargetId,
                        ["inputBlocked"] = Barohaka.Input.InputGuard.Blocked,
                        ["inputBlockingMenu"] = GUI.InputBlockingMenuOpen,
                        ["keyboardSubscriber"] = GUI.KeyboardDispatcher.Subscriber?.GetType().Name,
                        ["lockAlwaysOn"] = runtime.Settings.Current.Aim.LockAlwaysOn,
                        ["targets"] = aim.Scanner.Targets.Select(t => $"{t.Id} {t.Kind} d={t.Distance:0.0} {t.Solution.Status} blocked={t.Blocked}").ToList(),
                    };
                }
                if (aim!.Assist.Phase == AssistPhase.Following)
                {
                    lockedAt = now;
                    Report["lockedTarget"] = aim.Assist.TargetId;
                    Advance(Stage.Track);
                }
                else if (aim.Assist.Phase == AssistPhase.Waiting && now - stageStarted > 2)
                {
                    aim.Assist.TurnOff(); // locked onto something no round reaches: let go and pick again
                    stageStarted = now;
                }
                else if (aim.Assist.TargetId < 0 && now - stageStarted > 0.5)
                {
                    LockNearestShootable(aim); // retried each tick until the stage times out
                }
                break;

            case Stage.Track:
                if (aim!.Assist.TargetId < 0)
                {
                    Note("lock dropped during tracking");
                    Report["lockDropped"] = true;
                    Advance(Stage.Spawn);
                    break;
                }
                // Steady tracking only: after 0.5 s of uninterrupted tracking, not while the barrel catches up after the target
                // re-entered the arc (that manoeuvre is bounded by the turret's speed, not by the controller).
                if (aim.Assist.Phase != AssistPhase.Following)
                {
                    trackingSince = double.NaN;
                    trackingConverged = false;
                }
                else if (double.IsNaN(trackingSince))
                {
                    trackingSince = now;
                }
                // Steady tracking: once the barrel has caught up with the lead in this stretch of tracking (catching up after
                // a reacquisition is bounded by the turret's top speed, not by the controller), and 0.5 s into it.
                if (aim.Scanner.TryGet(aim.Assist.TargetId, out Target target) && target.Solution.IsHit && now - lockedAt > 1.0 && now - trackingSince > 0.5)
                {
                    float error = Math.Abs(Angle.Delta(aim.Weapon.BarrelAngle, target.Solution.Angle));
                    trackingConverged |= error < 0.05f;
                    if (trackingConverged)
                    {
                        TrackingErrors.Add(error);
                    }
                }
                if (now >= nextSample && target is not null)
                {
                    nextSample = now + 0.25;
                    Character me = Character.Controlled!;
                    Vector2 cursor = me.CursorWorldPosition - aim.Weapon.PivotDisplay;
                    Samples.Add($"t={now - lockedAt:0.00} {aim.Assist.Phase} sol={target.Solution.Angle:0.000} barrel={aim.Weapon.BarrelAngle:0.000} " +
                        $"turretTarget={-TargetRotation(aim.Weapon.Turret):0.000} command={-aim.LastCommand:0.000} cursor={MathF.Atan2(cursor.Y, cursor.X):0.000} " +
                        $"rate={target.Lead.Rate:0.000} ω={aim.Weapon.Barrel.AngularVelocity:0.000} status={target.Solution.Status}");
                }
                if (Multiplayer && now - lockedAt > 1.0 && !Report.ContainsKey("pingWhileTracking"))
                {
                    Report["pingWhileTracking"] = GameMain.Client!.Ping.TryUnwrap(out int ping) ? ping : -1;
                }
                if (now - lockedAt > 2.5 && Shots.Count == 0 && PendingShots.Count == 0)
                {
                    Screenshot("lock-tracking");
                    var scene = runtime.Context.Scene;
                    Report["scene"] = new Dictionary<string, object?>
                    {
                        ["focus"] = scene.Focus.ToString(),
                        ["outlines"] = scene.Outlines.Select(o => $"{o.Relation} own={o.IsOwn} n={o.Count} center={o.Center} first={scene.OutlinePoints[o.Start]} second={scene.OutlinePoints[o.Start + 1]}").ToList(),
                        ["rooms"] = scene.Rooms.Take(3).Select(r => $"{r.Min}..{r.Max}").ToList(),
                        ["subWorld"] = Submarine.MainSub?.WorldPosition.ToString(),
                        ["subDraw"] = Submarine.MainSub?.DrawPosition.ToString(),
                        ["subBorders"] = Submarine.MainSub?.Borders.ToString(),
                    };
                }
                // The first evaluation once the lock is steady (a target outside the arc has none to report).
                if (now - lockedAt > 1 && !Report.ContainsKey("weakPoint") && target?.Character is { } aimedAt
                    && (target.WeakPoint.Current.Expected > 0 || now - lockedAt > TrackSeconds))
                {
                    Limb[] limbs = aimedAt.AnimController.Limbs;
                    Report["weakPoint"] = new Dictionary<string, object?>
                    {
                        ["species"] = aimedAt.SpeciesName.Value,
                        ["limb"] = target.WeakLimb >= 0 ? limbs[target.WeakLimb].Params.Name : "main:" + aimedAt.AnimController.MainLimb?.Params.Name,
                        ["expected"] = target.WeakPoint.Current.Expected,
                        ["hitChance"] = target.WeakPoint.Current.HitChance,
                        ["offset"] = target.WeakPoint.Current.Offset,
                        ["distance"] = target.Distance,
                    };
                }
                if (now - lockedAt > 3 && !Report.ContainsKey("minZoomAtTurret"))
                {
                    Report["minZoomAtTurret"] = GameMain.GameScreen.Cam.MinZoom;
                }
                // A target that stays where no round reaches is swapped, as a player would (both modes: this is not the
                // firing stage, so a released lock cannot be mistaken for a kill).
                if (aim.Assist.Phase == AssistPhase.Waiting)
                {
                    if (double.IsNaN(holdingSince))
                    {
                        holdingSince = now;
                    }
                    else if (now - holdingSince > 2)
                    {
                        Note("locked target unreachable for 2 s while tracking: locking another");
                        holdingSince = double.NaN;
                        aim.Assist.TurnOff();
                        Advance(Stage.Lock);
                        break;
                    }
                }
                else
                {
                    holdingSince = double.NaN;
                }
                // Enough steady samples, or the longest wait for them (across relocks).
                if (double.IsNaN(trackingStarted))
                {
                    trackingStarted = now;
                }
                if (now - lockedAt > TrackSeconds && TrackingErrors.Count >= MinTrackingSamples || now - trackingStarted > MaxTrackSeconds)
                {
                    holdingSince = double.NaN;
                    SummarizeTracking();
                    if (aim.Scanner.TryGet(aim.Assist.TargetId, out Target locked) && locked.Character is { } creature)
                    {
                        startVitality = creature.Vitality;
                    }
                    lastShootable = now;
                    Advance(Stage.Fire);
                }
                break;

            case Stage.Fire:
                FireStep(aim!, now);
                break;

            case Stage.Harpoon:
                HarpoonStep(aim!, now);
                break;

            case Stage.Armor:
                ArmorStep(aim!, now);
                break;

            case Stage.Camera:
                CameraStep(now);
                break;

            case Stage.Catalog:
                CatalogStep(now);
                break;

            case Stage.RemoteCamera:
                RemoteCameraStep(now);
                break;

            case Stage.Settings:
                SettingsStep(now);
                break;

            case Stage.Sonar:
                SonarStep(now);
                break;

            case Stage.Handheld:
                HandheldStep(now, aim!);
                break;
        }
    }

    private static Dictionary<string, string> DescribePatches()
    {
        var result = new Dictionary<string, string>();
        foreach (System.Reflection.MethodBase method in Harmony.GetAllPatchedMethods())
        {
            Patches info = Harmony.GetPatchInfo(method);
            result[$"{method.DeclaringType?.Name}.{method.Name}"] = string.Join(", ", info.Owners) + $" (pre {info.Prefixes.Count}, post {info.Postfixes.Count})";
        }
        return result;
    }

    private static readonly System.Reflection.PropertyInfo? ConsoleOpen =
        AccessTools.TypeByName("Barotrauma.DebugConsole")?.GetProperty("IsOpen", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
    private static readonly HashSet<string> PauseReasons = [];

    private static readonly AccessTools.FieldRef<GameMain, bool> LoadingScreenOpen = AccessTools.FieldRefAccess<GameMain, bool>("loadingScreenOpen");

    /// <summary>After loading a round the game waits for "press any key"; nobody presses one in an unattended run.</summary>
    private static void DismissLoadingScreen()
    {
        if (LoadingScreenOpen(GameMain.Instance) && GameMain.TitleScreen.LoadState >= 100f)
        {
            LoadingScreenOpen(GameMain.Instance) = false;
            PauseReasons.Add("loading screen waiting for a key");
        }
    }

    /// <summary>Unattended runs: anything that pauses a singleplayer round (pause menu, an auto-opened console) is closed.</summary>
    private static void Unpause()
    {
        if (GUI.PauseMenuOpen)
        {
            PauseReasons.Add("pause menu");
            GUI.TogglePauseMenu();
        }
        if (ConsoleOpen?.GetValue(null) is true)
        {
            PauseReasons.Add("debug console");
            ConsoleOpen.SetValue(null, false);
        }
        Report["pauseReasons"] = PauseReasons.ToList();
        Report["state"] = $"screen={Screen.Selected?.GetType().Name} paused={GameMain.Instance.Paused} windowActive={GameMain.WindowActive} updates={runtime.UpdateCount} harnessScreenUpdates={harnessScreenUpdates} harnessCursor={harnessCursorCalls} sameRuntime={ReferenceEquals(ClientRuntime.Instance, runtime)} cursor={runtime.CursorCount} hud={runtime.HudCount} controlled={Character.Controlled?.Name} selected={Character.Controlled?.SelectedItem?.Name}";
    }

    /// <summary>Opens the game's settings menu, selects Barohaka's tab and closes it again, reporting what it found.</summary>
    private static void CheckSettingsTab()
    {
        Type menuType = AccessTools.TypeByName("Barotrauma.SettingsMenu");
        var host = new GUIFrame(new RectTransform(Vector2.One, GUI.Canvas), style: null);
        object menu = AccessTools.Method(menuType, "Create").Invoke(null, [host.RectTransform])!;
        var contents = (System.Collections.IDictionary)AccessTools.Field(menuType, "tabContents").GetValue(menu)!;
        object tab = Enum.ToObject(AccessTools.Inner(menuType, "Tab"), 0xB0);
        bool present = contents.Contains(tab);
        if (present)
        {
            AccessTools.Method(menuType, "SelectTab").Invoke(menu, [tab]);
        }
        bool unsaved = (bool)AccessTools.Method(menuType, "HasUnsavedChanges").Invoke(menu, null)!;
        try
        {
            AccessTools.Method(menuType, "Close").Invoke(menu, null);
        }
        catch (System.Reflection.TargetInvocationException e) when (e.InnerException is NullReferenceException)
        {
            // Started without Steam, vanilla Close unsubscribes a Steam event that was never subscribed and throws. Close by hand.
            AccessTools.Property(menuType, "Instance").SetValue(null, null);
            GUI.SettingsMenuOpen = false;
        }
        host.RectTransform.Parent = null;
        Report["settingsTab"] = new Dictionary<string, object> { ["present"] = present, ["tabs"] = contents.Count, ["unsavedAfterOpen"] = unsaved };
    }

    private static void FindTurret(bool requireAmmo)
    {
        foreach (Item item in Item.ItemList)
        {
            if (item.Submarine != Submarine.MainSub || item.GetComponent<Controller>() is null)
            {
                continue;
            }
            Connection? output = item.Connections?.Find(c => c.Name == "position_out");
            if (output is null)
            {
                continue;
            }
            foreach (Connection recipient in output.Recipients)
            {
                if (recipient.Item.GetComponent<Turret>() is { } candidate && (!requireAmmo || candidate.GetLoadedProjectiles().Any())
                    && (TurretFilter is null || candidate.Item.Prefab.Identifier == TurretFilter))
                {
                    periscope = item;
                    turret = candidate;
                    return;
                }
            }
        }
    }

    private static void SpawnCreatures(AimModule aim)
    {
        float arcCenter = aim.Weapon.Launcher.Arc.IsFull ? 0f : aim.Weapon.Launcher.Arc.Center;
        Vector2 pivot = aim.Weapon.PivotDisplay;
        for (int i = 0; i < 3; i++)
        {
            float angle = arcCenter + (i - 1) * 0.35f;
            Vector2 position = pivot + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (2800f + i * 600f);
            Entity.Spawner.AddCharacterToSpawnQueue(Creature.ToIdentifier(), position, character =>
            {
                Spawned.Add(character);
                Note($"spawned {character.SpeciesName} at {character.WorldPosition}");
            });
        }
    }

    private static void SummarizeTracking()
    {
        if (TrackingErrors.Count == 0)
        {
            Report["tracking"] = "no samples";
            return;
        }
        TrackingErrors.Sort();
        Report["tracking"] = new Dictionary<string, object>
        {
            ["samples"] = TrackingErrors.Count,
            ["medianRad"] = TrackingErrors[TrackingErrors.Count / 2],
            ["p90Rad"] = TrackingErrors[(int)(TrackingErrors.Count * 0.9)],
            ["maxRad"] = TrackingErrors[^1],
        };
    }

    /// <summary>Unattended: puts the OS cursor on the nearest shootable target's lead mark and presses the lock, as a player would.</summary>
    private static void LockNearestShootable(AimModule aim)
    {
        // Creatures only: a level can hold a hostile submarine (living hostile crew), which has no weak point to measure.
        // On screen first: the lock picks what is near the cursor, and the cursor cannot leave the screen.
        Rectangle screen = new(0, 0, GameMain.GraphicsWidth, GameMain.GraphicsHeight);
        Target? nearest = aim.Scanner.Targets.Where(t => t.Shootable && t.Kind == TargetKind.Creature)
            .OrderBy(t => screen.Contains(GameMain.GameScreen.Cam.WorldToScreen(new Vector2(t.Solution.Impact.X * 100f, t.Solution.Impact.Y * 100f)).ToPoint()) ? 0 : 1)
            .ThenBy(t => t.Distance).FirstOrDefault();
        if (nearest is not null)
        {
            Vector2 mark = GameMain.GameScreen.Cam.WorldToScreen(new Vector2(nearest.Solution.Impact.X * 100f, nearest.Solution.Impact.Y * 100f));
            Microsoft.Xna.Framework.Input.Mouse.SetPosition((int)mark.X, (int)mark.Y);
        }
        // The aimlock works only with smart vision on (a round start turns it off).
        if (runtime.Settings.Current.Camera.Sight != Barohaka.Core.Settings.SightMode.NightVision)
        {
            runtime.Settings.Update(s => s.Camera.Sight = Barohaka.Core.Settings.SightMode.NightVision);
        }
        // The aimlock is a mode: switched on once, it takes the target the cursor is brought to.
        if (!aim.Assist.Active)
        {
            aim.LockBinding?.Simulate();
        }
    }

    private static double holdingSince = double.NaN;
    private static bool hitSeen;
    private static readonly HashSet<Item> FiredRounds = [];
    private static readonly Dictionary<int, double> LastHitAt = new();
    private static int hitsCounted;

    /// <summary>
    /// Accuracy, for information: rounds the turret launched during the stage, and hits (each drop in a contact's vitality
    /// the HUD noted; rounds landing in the same tick count once).
    /// </summary>
    private static void CountShotsAndHits(AimModule aim)
    {
        foreach (Item item in Item.ItemList)
        {
            if (item.GetComponent<Projectile>() is { } round && round.Launcher == aim.Weapon.Item && item.body is { } body
                && body.LinearVelocity.LengthSquared() > 10f * 10f)
            {
                FiredRounds.Add(item);
            }
        }
        foreach (Target target in aim.Scanner.Targets)
        {
            if (target.HitAt >= stageStarted && LastHitAt.GetValueOrDefault(target.Id, double.NegativeInfinity) != target.HitAt)
            {
                LastHitAt[target.Id] = target.HitAt;
                hitsCounted++;
            }
        }
    }
    private static int reinforcements;
    private static double lastShootable, lastReinforcement = double.NegativeInfinity;

    /// <summary>
    /// Singleplayer: when no creature has been shootable for 2 s (crowding the hull outside the arc, or left behind by a
    /// cruising submarine), send in a fresh one ahead of the turret, at most four times a run.
    /// </summary>
    private static void Reinforce(AimModule aim, double now)
    {
        if (aim.Scanner.Targets.Any(t => t.Shootable && t.Kind == TargetKind.Creature))
        {
            lastShootable = now;
        }
        else if (!Multiplayer && reinforcements < 4 && now - lastShootable > 2 && now - lastReinforcement > 4)
        {
            reinforcements++;
            lastReinforcement = now;
            Note("no shootable creature for 2 s: spawning a fresh crawler ahead of the turret");
            SpawnAhead(aim, 3200f);
        }
    }

    private static void SpawnAhead(AimModule aim, float distance)
    {
        float arcCenter = aim.Weapon.Launcher.Arc.IsFull ? 0f : aim.Weapon.Launcher.Arc.Center;
        Vector2 position = aim.Weapon.PivotDisplay + new Vector2(MathF.Cos(arcCenter), MathF.Sin(arcCenter)) * distance;
        Entity.Spawner.AddCharacterToSpawnQueue(Creature.ToIdentifier(), position, Spawned.Add);
    }
    private static double trackingStarted = double.NaN;

    private static void FireStep(AimModule aim, double now)
    {
        // A player whose target sits where no round can reach it (against the hull, outside the arc) picks another one.
        // Singleplayer only: in multiplayer the lock going idle is how a kill shows, and the harness spawns nothing there.
        if (!Multiplayer && aim.Assist.Phase == AssistPhase.Waiting)
        {
            if (double.IsNaN(holdingSince))
            {
                holdingSince = now;
            }
            else if (now - holdingSince > 2)
            {
                Note("locked target unreachable for 2 s: locking another");
                aim.Assist.TurnOff();
                holdingSince = double.NaN;
            }
        }
        else
        {
            holdingSince = double.NaN;
        }
        if (aim.Assist.TargetId < 0 && Spawned.Any(c => !c.IsDead && !c.Removed) && now - stageStarted < FireSeconds - 1)
        {
            LockNearestShootable(aim);
        }
        Reinforce(aim, now);
        bool aligned = aim.Scanner.TryGet(aim.Assist.TargetId, out Target target) && target.Solution.IsHit
            && Math.Abs(Angle.Delta(aim.Weapon.BarrelAngle, target.Solution.Angle)) * target.Distance < target.HitRadius * 0.8f;
        bool ready = aim.Weapon.Readiness == WeaponReadiness.Ready;
        // As a player fires: a spinning gun (charge time, not single shot: the chaingun) is held while the lock tracks, since
        // every release spins it down; a single charged shot (pulse laser) is held 1.5 s in every 1.8 s; anything else
        // fires when the barrel is on the lead.
        // The operated turret (in multiplayer the server seated us, so the harness never looked one up itself).
        Turret gun = aim.Weapon.Turret;
        bool tracking = aim.Assist.Phase == AssistPhase.Following && target?.Solution.IsHit == true;
        shoot = ready && (gun.MaxChargeTime > 0f && !gun.SingleChargedShot ? tracking
            : gun.SingleChargedShot ? aligned && (now - stageStarted) % 1.8 < 1.5
            : aligned);
        if (shoot)
        {
            shotsRequested++;
        }
        hitSeen |= aim.Scanner.Targets.Any(t => t.HitAt >= stageStarted); // the killed target leaves the lock but stays a contact a moment
        CountShotsAndHits(aim);
        // Singleplayer knows its creatures (and may release a lock itself); in multiplayer the lock ends when its target dies.
        bool targetDead = target?.Character is { IsDead: true }
            || (Multiplayer ? aim.Assist.TargetId < 0 : shotsRequested > 0 && Spawned.Any(c => c.IsDead));
        if (now - stageStarted > FireSeconds || targetDead)
        {
            shoot = false;
            Report["fire"] = new Dictionary<string, object?>
            {
                ["ticksShooting"] = shotsRequested,
                ["hitSeen"] = hitSeen,
                ["roundsFired"] = FiredRounds.Count,
                ["hits"] = hitsCounted,
                ["readinessAtEnd"] = aim.Weapon.Readiness.ToString(),
                ["targetKilled"] = targetDead,
                ["vitalityStart"] = startVitality,
                ["vitalityEnd"] = target?.Character?.Vitality,
                ["spawnedAlive"] = Spawned.Count(c => !c.IsDead && !c.Removed),
            };
            Advance(Multiplayer ? Stage.RemoteCamera : Stage.Harpoon);
        }
    }

    private static readonly Dictionary<string, object?> HarpoonReport = new();
    private static Item? flyingHarpoon;
    private static string harpoonRound = "";
    private static readonly List<string> HarpoonTrace = [];

    /// <summary>
    /// The physics body's world position in sim units, whatever physics space it is in (the item's own position is only
    /// refreshed at its next update, a tick behind the body).
    /// </summary>
    private static System.Numerics.Vector2 WorldSim(Item item)
    {
        Vector2 position = item.body.SimPosition + (item.Submarine?.SimPosition ?? Vector2.Zero);
        return new System.Numerics.Vector2(position.X, position.Y);
    }
    private static FlightState withRope, withoutRope;
    private static ShotModel harpoonModel;
    private static int harpoonTicks;
    private static bool harpoonImpact;
    private static double harpoonClock;
    private static float harpoonError, harpoonErrorWithoutRope;

    /// <summary>
    /// Loads the turret's harpoons and fires one into open water at the centre of the turret's arc, then follows the real
    /// harpoon tick by tick against the flight model with and without the rope's pull (docs/03 §3), through the rope's
    /// snap: the model must track the round, and the rope must be what makes it do so.
    /// </summary>
    private static void HarpoonStep(AimModule aim, double now)
    {
        if (!HarpoonReport.ContainsKey("loaded"))
        {
            if (turret!.Item.Prefab.Identifier != "railgun" && turret.Item.Prefab.Identifier != "coilgun")
            {
                HarpoonReport["skipped"] = $"{turret.Item.Prefab.Identifier} has no harpoons";
                Report["harpoon"] = HarpoonReport;
                Advance(Stage.Armor);
                return;
            }
            HarpoonReport["loaded"] = LoadHarpoons();
            Report["harpoon"] = HarpoonReport; // partial results survive a timeout
            // Clear the water: creatures left from the firing stage would catch the harpoon at the hull.
            foreach (Character creature in Spawned.Where(c => !c.Removed))
            {
                Entity.Spawner.AddEntityToRemoveQueue(creature);
            }
            if (aim.Assist.TargetId >= 0)
            {
                aim.Assist.TurnOff();
            }
            return;
        }
        if (flyingHarpoon is null)
        {
            // The player's own aim: the cursor far out along the arc's centre, the barrel follows it.
            float arcCenter = aim.Weapon.Launcher.Arc.IsFull ? 0f : aim.Weapon.Launcher.Arc.Center;
            Vector2 aimAt = aim.Weapon.PivotDisplay + new Vector2(MathF.Cos(arcCenter), MathF.Sin(arcCenter)) * 3000f;
            aimAtWorld = aimAt;
            bool loaded = aim.Weapon.ShotKnown && aim.Weapon.Shot.HasRope;
            bool aligned = Math.Abs(Angle.Delta(aim.Weapon.BarrelAngle, arcCenter)) < 0.05f;
            shoot = loaded && aligned;
            HarpoonReport["shot"] = loaded ? aim.Weapon.Shot.ToString() : null;
            HarpoonReport["readiness"] = aim.Weapon.Readiness.ToString();
            HarpoonReport["barrelError"] = Angle.Delta(aim.Weapon.BarrelAngle, arcCenter);
            if (loaded)
            {
                harpoonModel = aim.Weapon.Shot; // kept from the last tick it was loaded: the loader empties on firing
            }
            flyingHarpoon = !harpoonModel.HasRope ? null : Item.ItemList.FirstOrDefault(i => i.Prefab.Identifier == harpoonRound && i.body is { Enabled: true } b
                && b.LinearVelocity.LengthSquared() > 20f * 20f);
            if (flyingHarpoon is not null)
            {
                shoot = false;
                // Start both models from the first observed state; the rope pulls toward the turret's pivot.
                var start = new FlightState(WorldSim(flyingHarpoon),
                    new System.Numerics.Vector2(flyingHarpoon.body.LinearVelocity.X, flyingHarpoon.body.LinearVelocity.Y))
                {
                    Origin = new System.Numerics.Vector2(aim.Weapon.PivotDisplay.X, aim.Weapon.PivotDisplay.Y) / 100f,
                };
                withRope = start;
                withoutRope = start;
                harpoonClock = now;
                HarpoonReport["launchSpeed"] = flyingHarpoon.body.LinearVelocity.Length();
            }
            return;
        }
        if (flyingHarpoon.Removed || flyingHarpoon.GetComponent<Projectile>() is not { } projectile || projectile.StickTarget is not null
            || flyingHarpoon.body.LinearVelocity.LengthSquared() < 10f * 10f || harpoonTicks >= 120 || harpoonImpact)
        {
            HarpoonReport["ticks"] = harpoonTicks;
            HarpoonReport["distanceM"] = System.Numerics.Vector2.Distance(withRope.Position, withRope.Origin);
            HarpoonReport["ropeSnappedInModel"] = withRope.RopeSnapped;
            HarpoonReport["trace"] = HarpoonTrace;
            HarpoonReport["maxErrorM"] = harpoonError;
            HarpoonReport["maxErrorWithoutRopeM"] = harpoonErrorWithoutRope;
            HarpoonReport["stuckIn"] = flyingHarpoon.GetComponent<Projectile>()?.StickTarget?.UserData?.GetType().Name;
            Report["harpoon"] = HarpoonReport;
            aimAtWorld = null;
            Advance(Stage.Armor);
            return;
        }
        // The harness runs every frame; physics advances one fixed step per Timing.Step of game time.
        int steps = (int)Math.Round((now - harpoonClock) / Timing.Step);
        if (steps <= 0)
        {
            return;
        }
        harpoonClock += steps * Timing.Step;
        for (int i = 0; i < steps; i++)
        {
            FlightIntegrator.Step(ref withRope, harpoonModel, 1f);
            FlightIntegrator.Step(ref withoutRope, harpoonModel with { RopePull = 0f }, 1f);
            harpoonTicks++;
        }
        System.Numerics.Vector2 actual = WorldSim(flyingHarpoon);
        float actualSpeed = flyingHarpoon.body.LinearVelocity.Length();
        if (MathF.Abs(actualSpeed - withRope.Velocity.Length()) > 2f)
        {
            // An impact (rock, a creature it did not stick in): free flight is over, and the collision is no model error.
            HarpoonReport["endedBy"] = $"impact at tick {harpoonTicks}: speed {actualSpeed:0.0} vs model {withRope.Velocity.Length():0.0}";
            harpoonImpact = true; // ends the stage on its next pass, with the free-flight ticks counted so far
            return;
        }
        if (harpoonTicks < 4 || harpoonTicks % 10 < steps)
        {
            HarpoonTrace.Add($"t{harpoonTicks} actual={actual} v={flyingHarpoon.body.LinearVelocity} sub={flyingHarpoon.Submarine?.Info.Name} model={withRope.Position} free={withoutRope.Position}");
        }
        harpoonError = MathF.Max(harpoonError, System.Numerics.Vector2.Distance(actual, withRope.Position));
        harpoonErrorWithoutRope = MathF.Max(harpoonErrorWithoutRope, System.Numerics.Vector2.Distance(actual, withoutRope.Position));
    }

    private static readonly string[] RoundsToCompare =
        ["coilgunbolt", "coilgunboltexplosive", "coilgunharpoon", "railgunshell", "railgunharpoon", "pulselaserbolt", "spear", "handcannonround",
         "alienturretammo", "deepdiverduck"]; // the last two: a circle and a capsule body
    private static readonly List<Item> TemplateItems = [];

    /// <summary>
    /// The round definitions against the game's own objects: spawns one of each round, then compares the template read
    /// from the definition (used while an ammunition box has not made its round yet) with the one read from the item.
    /// </summary>
    private static void TemplatesStep(double now)
    {
        if (!Report.ContainsKey("roundTemplates"))
        {
            Report["roundTemplates"] = "requested";
            Vector2 at = Character.Controlled!.WorldPosition;
            foreach (string id in RoundsToCompare)
            {
                if (ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out ItemPrefab? prefab) && prefab is not null)
                {
                    Entity.Spawner.AddItemToSpawnQueue(prefab, at, onSpawned: TemplateItems.Add);
                }
            }
            return;
        }
        if (now - stageStarted < 1.0)
        {
            return;
        }
        var compared = new List<string>();
        var mismatches = new List<string>();
        foreach (Item item in TemplateItems)
        {
            if (item.GetComponent<Projectile>() is not { } projectile || RoundTemplate.Of(projectile, RoundTemplate.FuseOf(item.Prefab)) is not { } live)
            {
                continue;
            }
            RoundTemplate? read = RoundTemplate.Read(item.Prefab);
            compared.Add(item.Prefab.Identifier.Value);
            foreach (string difference in Differences(live, read))
            {
                mismatches.Add($"{item.Prefab.Identifier}: {difference}");
            }
            Entity.Spawner.AddEntityToRemoveQueue(item);
        }
        Report["roundTemplates"] = new Dictionary<string, object?>
        {
            ["compared"] = compared,
            ["missing"] = RoundsToCompare.Where(id => !compared.Contains(id)).ToList(),
            ["mismatches"] = mismatches,
        };
        Advance(Stage.Seat);
    }

    private static IEnumerable<string> Differences(RoundTemplate live, RoundTemplate? definition)
    {
        if (definition is not { } read)
        {
            yield return "no template from the definition";
            yield break;
        }
        static bool Near(float a, float b) => MathF.Abs(a - b) <= 1e-3f * MathF.Max(1f, MathF.Abs(a));
        (string Name, float Live, float Read)[] numbers =
        [
            ("launchImpulse", live.LaunchImpulse, read.LaunchImpulse), ("density", live.Density, read.Density),
            ("gravityScale", live.GravityScale, read.GravityScale), ("linearDamping", live.LinearDamping, read.LinearDamping),
            ("hitscanRange", live.HitscanRangeDisplay, read.HitscanRangeDisplay), ("spread", live.SpreadDegrees, read.SpreadDegrees),
            ("deactivationTime", live.DeactivationTime, read.DeactivationTime), ("ropePull", live.RopePullForce, read.RopePullForce),
            ("ropeLength", live.RopeLengthDisplay, read.RopeLengthDisplay), ("mass", live.Mass, read.Mass),
        ];
        foreach (var (name, a, b) in numbers)
        {
            if (!Near(a, b))
            {
                yield return $"{name} live {a} definition {b}";
            }
        }
        if (live.Hitscan != read.Hitscan || live.Dynamic != read.Dynamic)
        {
            yield return $"hitscan/dynamic live {live.Hitscan}/{live.Dynamic} definition {read.Hitscan}/{read.Dynamic}";
        }
        string Afflictions(Attack? attack) => attack is null ? "none"
            : string.Join(",", attack.Afflictions.Keys.Select(a => $"{a.Prefab.Identifier}:{a.Strength:0.###}").Order());
        if (Afflictions(live.Attack) != Afflictions(read.Attack))
        {
            yield return $"attack live {Afflictions(live.Attack)} definition {Afflictions(read.Attack)}";
        }
    }

    private static Character? armored;

    /// <summary>
    /// The weak-point probe against the game itself: spawns a hammerhead (its head is armored over half a turn only), then
    /// for every limb and four shot directions compares the probe's armor factor with what the game's own
    /// <c>Character.DamageLimb</c> does to a gunshot wound arriving that way. A mirrored sector convention fails here.
    /// </summary>
    private static void ArmorStep(AimModule aim, double now)
    {
        double elapsed = now - stageStarted;
        if (armored is null && !ArmorReport.ContainsKey("requested"))
        {
            ArmorReport["requested"] = true;
            Report["armor"] = ArmorReport;
            Vector2 position = aim.Weapon.PivotDisplay + new Vector2(0f, -6000f);
            Entity.Spawner.AddCharacterToSpawnQueue("hammerhead".ToIdentifier(), position, c => armored = c);
            return;
        }
        if (armored is null || elapsed < 1.5)
        {
            return;
        }
        AfflictionPrefab wound = AfflictionPrefab.Prefabs["gunshotwound".ToIdentifier()];
        var mismatches = new List<string>();
        int compared = 0, directional = 0;
        Vector2[] directions = [new(1f, 0f), new(-1f, 0f), new(0f, 1f), new(0f, -1f)];
        foreach (Limb limb in armored.AnimController.Limbs)
        {
            if (limb.IsSevered || limb.Removed || limb.body is null || limb.DamageModifiers.Count == 0)
            {
                continue;
            }
            var factors = new List<float>();
            foreach (Vector2 shot in directions)
            {
                float predicted = WeakPointProbe.Armor(limb, wound.Instantiate(10f), shot, 0.5f, 0f, out _);
                AttackResult result = armored.DamageLimb(limb.WorldPosition - shot * 50f, limb, [wound.Instantiate(10f)], 0f, false, Vector2.Zero);
                float actual = (result.Afflictions?.FirstOrDefault(a => a.Prefab == wound)?.Strength ?? 0f) / 10f;
                compared++;
                factors.Add(actual);
                if (MathF.Abs(predicted - actual) > 1e-3f)
                {
                    mismatches.Add($"{limb.Params.Name} shot {shot}: probe {predicted:0.###} game {actual:0.###}");
                }
            }
            if (factors.Max() - factors.Min() > 0.05f)
            {
                directional++;
            }
        }
        ArmorReport["species"] = armored.SpeciesName.Value;
        ArmorReport["compared"] = compared;
        ArmorReport["directionalLimbs"] = directional;
        ArmorReport["mismatches"] = mismatches;
        Entity.Spawner.AddEntityToRemoveQueue(armored);
        Advance(Stage.Camera);
    }

    private static readonly Dictionary<string, object?> ArmorReport = new();

    /// <summary>Replaces the ammunition in the turret's linked loaders with the turret's harpoons.</summary>
    private static string LoadHarpoons()
    {
        // Railgun harpoons load directly; coilgun harpoons come in a box.
        (string load, harpoonRound) = turret!.Item.Prefab.Identifier == "railgun" ? ("railgunharpoon", "railgunharpoon") : ("coilgunharpoonbox", "coilgunharpoon");
        return ReplaceAmmo(turret, load);
    }

    /// <summary>The standard ammunition of a vanilla turret (the double coilgun shares the coilgun's boxes).</summary>
    private static string AmmoFor(string turretIdentifier) => turretIdentifier switch
    {
        "pulselaser" => "pulselaserammobox",
        "chaingun" => "chaingunammobox",
        "flakcannon" => "flakcannonammobox",
        "railgun" => "railgunshell",
        _ => "coilgunammobox",
    };

    /// <summary>Empties the turret's linked loaders and puts one <paramref name="ammo"/> in each.</summary>
    private static string ReplaceAmmo(Turret target, string ammo)
    {
        ItemPrefab? prefab = ItemPrefab.Find(null, ammo.ToIdentifier());
        if (prefab is null)
        {
            return $"no {ammo} prefab";
        }
        int loaders = 0;
        foreach (Item loader in target.Item.linkedTo.OfType<Item>())
        {
            if (loader.GetComponent<ItemContainer>() is not { } container)
            {
                continue;
            }
            foreach (Item old in container.Inventory.AllItemsMod)
            {
                container.Inventory.RemoveItem(old);
                Entity.Spawner.AddEntityToRemoveQueue(old);
            }
            Entity.Spawner.AddItemToSpawnQueue(prefab, container.Inventory);
            loaders++;
        }
        return $"{ammo} in {loaders} loader(s)";
    }

    private static readonly Dictionary<string, object?> CameraReport = new();
    private static Vector2 cameraStart;

    private static void CameraStep(double now)
    {
        var camera = runtime.Host.Modules.OfType<Barohaka.FreeCamera.FreeCameraModule>().First();
        double elapsed = now - stageStarted;
        if (!CameraReport.ContainsKey("toggledOn"))
        {
            cameraStart = GameMain.GameScreen.Cam.Position;
            camera.ToggleBinding?.Simulate();
            CameraReport["toggledOn"] = true;
        }
        else if (elapsed > 0.8 && !CameraReport.ContainsKey("shot"))
        {
            Screenshot("free-camera");
            CameraReport["shot"] = true;
        }
        else if (elapsed > 1.0 && !CameraReport.ContainsKey("active"))
        {
            CameraReport["active"] = camera.Active;
            CameraReport["losDisabled"] = !GameMain.LightManager.LosEnabled;
            CameraReport["characterInputsCleared"] = !Character.Controlled!.IsKeyDown(InputType.Left);
            camera.ToggleBinding?.Simulate();
        }
        else if (elapsed > 2.0)
        {
            CameraReport["inactiveAfter"] = !camera.Active;
            CameraReport["losRestored"] = GameMain.LightManager.LosEnabled;
            CameraReport["cameraReturned"] = Vector2.Distance(GameMain.GameScreen.Cam.Position, Character.Controlled!.WorldPosition) < 2000f;
            Report["camera"] = CameraReport;
            runtime.Settings.Update(s => s.General.Spawn = true);
            Advance(Stage.Catalog);
        }
    }

    private static readonly Dictionary<string, object?> RemoteCameraReport = new();
    private static Character? farCrawler;
    private static Vector2 farFirstSeen;

    /// <summary>
    /// Multiplayer: a crawler waits far beyond the streaming distance from the character. Before the free camera it is
    /// frozen here; with the camera there, a Barohaka server streams it (the owner is entitled).
    /// </summary>
    private static void RemoteCameraStep(double now)
    {
        double elapsed = now - stageStarted;
        Character me = Character.Controlled!;
        var camera = runtime.Host.Modules.OfType<Barohaka.FreeCamera.FreeCameraModule>().First();
        if (farCrawler is null)
        {
            farCrawler = Character.CharacterList.Where(c => !c.IsHuman && !c.IsDead && Vector2.Distance(c.WorldPosition, me.WorldPosition) > 30000f)
                .OrderByDescending(c => Vector2.Distance(c.WorldPosition, me.WorldPosition)).FirstOrDefault();
            if (farCrawler is null)
            {
                if (elapsed > 10)
                {
                    RemoteCameraReport["failure"] = "the far crawler never reached the client";
                    Report["remoteCamera"] = RemoteCameraReport;
                    Finish();
                }
                return;
            }
            RemoteCameraReport["enabledBefore"] = farCrawler.Enabled;
            RemoteCameraReport["distance"] = Vector2.Distance(farCrawler.WorldPosition, me.WorldPosition) / 100f;
            camera.ToggleBinding?.Simulate();
            stageStarted = now;
        }
        else if (elapsed > 0.5 && !RemoteCameraReport.ContainsKey("moved"))
        {
            AccessTools.Field(typeof(Barohaka.FreeCamera.FreeCameraModule), "position").SetValue(camera, farCrawler.WorldPosition);
            RemoteCameraReport["moved"] = camera.Active;
            farFirstSeen = farCrawler.WorldPosition;
        }
        else if (elapsed > 6 && !RemoteCameraReport.ContainsKey("enabledAfter"))
        {
            RemoteCameraReport["enabledAfter"] = farCrawler.Enabled;
            RemoteCameraReport["movedMetres"] = Vector2.Distance(farFirstSeen, farCrawler.WorldPosition) / 100f;
            Screenshot("remote-camera");
            camera.ToggleBinding?.Simulate();
        }
        else if (elapsed > 7)
        {
            Report["remoteCamera"] = RemoteCameraReport;
            Finish();
        }
    }

    private static readonly Dictionary<string, object?> CatalogReport = new();
    private static int bandagesBefore;

    private static int CountInInventory(string identifier) =>
        Character.Controlled!.Inventory.AllItems.Count(i => i.Prefab.Identifier == identifier);

    /// <summary>Opens the F3 catalogue, searches, selects and spawns into the inventory (singleplayer path).</summary>
    private static void CatalogStep(double now)
    {
        var spawn = runtime.Host.Modules.OfType<Barohaka.Spawn.SpawnModule>().First();
        Type type = spawn.GetType();
        double elapsed = now - stageStarted;
        if (!spawn.Enabled)
        {
            return;
        }
        if (!CatalogReport.ContainsKey("opened"))
        {
            AccessTools.Method(type, "Open").Invoke(spawn, null);
            var window = (Barohaka.Spawn.SpawnWindow)AccessTools.Field(type, "window").GetValue(spawn)!;
            Type catalogType = typeof(Barohaka.Spawn.CatalogPage);
            object catalog = AccessTools.Field(typeof(Barohaka.Spawn.SpawnWindow), "catalog").GetValue(window)!;
            int Listed() => ((ItemPrefab[])AccessTools.Field(catalogType, "filtered").GetValue(catalog)!).Length;
            CatalogReport["opened"] = spawn.IsOpen;
            CatalogReport["rows"] = Listed();
            var search = (Barohaka.Interface.TextField)AccessTools.Field(catalogType, "search").GetValue(catalog)!;
            search.Text = "antibleeding1";
            AccessTools.Method(catalogType, "Filter").Invoke(catalog, null); // the menu filters after a pause in typing; at once here
            CatalogReport["rowsForBandage"] = Listed();
            ItemPrefab bandage = ItemPrefab.Prefabs["antibleeding1".ToIdentifier()];
            AccessTools.Method(catalogType, "Choose").Invoke(catalog, [bandage]);
            bandagesBefore = CountInInventory("antibleeding1");
            int amount = (int)AccessTools.Property(catalogType, "Amount").GetValue(catalog)!;
            AccessTools.Method(type, "Spawn").Invoke(spawn, [bandage, amount, false]);
            CatalogReport["status"] = (string)AccessTools.Field(typeof(Barohaka.Spawn.SpawnWindow), "status").GetValue(window)!;
        }
        else if (elapsed > 0.6 && !CatalogReport.ContainsKey("shot"))
        {
            CatalogReport["shot"] = true;
            Screenshot("catalog");
        }
        else if (elapsed > 1.5)
        {
            CatalogReport["bandagesAdded"] = CountInInventory("antibleeding1") - bandagesBefore;
            AccessTools.Method(type, "Close").Invoke(spawn, null);
            CatalogReport["closed"] = !spawn.IsOpen;
            Report["catalog"] = CatalogReport;
            Advance(Stage.Settings);
        }
    }

    private static GUIFrame? menuHost;
    private static object? openMenu;

    private static void AddMenuToGui() => menuHost?.AddToGUIUpdateList();

    /// <summary>Opens the settings menu in the round, shows Barohaka's tab long enough to be drawn, screenshots it, closes it.</summary>
    private static void SettingsStep(double now)
    {
        Type menuType = AccessTools.TypeByName("Barotrauma.SettingsMenu");
        double elapsed = now - stageStarted;
        if (openMenu is null)
        {
            menuHost = new GUIFrame(new RectTransform(new Vector2(0.8f, 0.8f), GUI.Canvas, Anchor.Center), style: null);
            openMenu = AccessTools.Method(menuType, "Create").Invoke(null, [menuHost.RectTransform])!;
            AccessTools.Method(menuType, "SelectTab").Invoke(openMenu, [Enum.ToObject(AccessTools.Inner(menuType, "Tab"), 0xB0)]);
        }
        else if (elapsed > 0.8 && !Report.ContainsKey("settingsShot"))
        {
            Report["settingsShot"] = true;
            Screenshot("settings-tab");
        }
        else if (elapsed > 1.6)
        {
            try
            {
                AccessTools.Method(menuType, "Close").Invoke(openMenu, null);
            }
            catch (System.Reflection.TargetInvocationException e) when (e.InnerException is NullReferenceException)
            {
                AccessTools.Property(menuType, "Instance").SetValue(null, null);
                GUI.SettingsMenuOpen = false;
            }
            menuHost!.RectTransform.Parent = null;
            menuHost = null;
            Advance(Stage.Sonar);
        }
    }

    private static Item? sonarItem;

    /// <summary>Sits at the navigation terminal so the sonar display (and the overlay) is drawn, then screenshots it.</summary>
    private static void SonarStep(double now)
    {
        double elapsed = now - stageStarted;
        Character me = Character.Controlled!;
        if (sonarItem is null)
        {
            sonarItem = Item.ItemList.FirstOrDefault(i => i.Submarine == Submarine.MainSub && i.Components.Any(c => c.GetType().Name == "Sonar") && i.GetComponent<Steering>() is not null)
                ?? Item.ItemList.FirstOrDefault(i => i.Submarine == Submarine.MainSub && i.Components.Any(c => c.GetType().Name == "Sonar"));
            if (sonarItem is null)
            {
                Report["sonar"] = "no sonar in the sub";
                Finish();
                return;
            }
            me.SelectedItem = null;
            me.TeleportTo(sonarItem.WorldPosition);
        }
        else if (me.SelectedItem != sonarItem && elapsed < 6)
        {
            sonarItem.TryInteract(me, ignoreRequiredItems: true, forceSelectKey: true);
        }
        else if (elapsed > 3 && !Report.ContainsKey("sonar"))
        {
            Report["minZoomAwayFromTurret"] = GameMain.GameScreen.Cam.MinZoom;
            Report["sonar"] = new Dictionary<string, object?> { ["selected"] = me.SelectedItem == sonarItem, ["sonarDraws"] = runtime.SonarCount };
            Screenshot("sonar");
        }
        else if (elapsed > 4)
        {
            Character.Controlled!.SelectedItem = null;
            Advance(Stage.Handheld);
        }
    }

    private static readonly Dictionary<string, object?> HandheldReport = new();
    private static Item? harpoon;
    private static Item? cannon;
    private static bool aimHeld;

    /// <summary>Equips a harpoon gun, puts a crawler in the same room and aims: prediction for handheld weapons, in air.</summary>
    private static void HandheldStep(double now, AimModule aim)
    {
        double elapsed = now - stageStarted;
        Character me = Character.Controlled!;
        if (!HandheldReport.ContainsKey("requested"))
        {
            HandheldReport["requested"] = true;
            Entity.Spawner.AddItemToSpawnQueue(ItemPrefab.Prefabs["harpoongun".ToIdentifier()], me.Inventory, onSpawned: gun =>
            {
                harpoon = gun;
                for (int i = 0; i < 4; i++)
                {
                    Entity.Spawner.AddItemToSpawnQueue(ItemPrefab.Prefabs["spear".ToIdentifier()], gun.OwnInventory);
                }
            });
            // Stunned, so it stays across the room instead of closing to bite range (where no shot is solvable), and
            // unkillable, so the crew's security officer cannot end the stage by shooting it.
            Entity.Spawner.AddCharacterToSpawnQueue(Creature.ToIdentifier(), me.Position + new Vector2(-380f, 20f), me.Submarine, c =>
            {
                Spawned.Add(c);
                c.SetStun(60f);
                c.CharacterHealth.Unkillable = true;
            });
        }
        else if (harpoon is not null && cannon is null && elapsed > 1 && !me.HeldItems.Contains(harpoon))
        {
            me.Inventory.TryPutItem(harpoon, me, [InvSlotType.RightHand, InvSlotType.LeftHand]);
        }
        else if (harpoon is not null && me.HeldItems.Contains(harpoon))
        {
            aimHeld = true;
            if (elapsed > 3.5 && !HandheldReport.ContainsKey("kind"))
            {
                HandheldReport["kind"] = aim.HasWeapon ? aim.Weapon.Kind.ToString() : "none";
                HandheldReport["shot"] = aim.Weapon.ShotKnown ? aim.Weapon.Shot.ToString() : null;
                HandheldReport["submerged"] = aim.Weapon.SubmergedFraction;
                HandheldReport["targets"] = aim.Scanner.Targets.Select(t => $"{t.Kind} d={t.Distance:0.0} {t.Solution.Status} blocked={t.Blocked} t={t.Solution.FlightTime:0.00}").ToList();
                HandheldReport["myFrame"] = me.Submarine?.Info.Name;
                HandheldReport["weakPoint"] = aim.Scanner.Targets.Select(t => new Dictionary<string, object>
                {
                    ["limb"] = t.WeakLimb >= 0 && t.Character is { } c ? c.AnimController.Limbs[t.WeakLimb].Params.Name : "main",
                    ["expected"] = t.WeakPoint.Current.Expected,
                    ["hitChance"] = t.WeakPoint.Current.HitChance,
                    ["offset"] = t.WeakPoint.Current.Offset,
                }).ToList();
                HandheldReport["creatures"] = Spawned.Select(c => $"{c.SpeciesName} dead={c.IsDead} enabled={c.Enabled} sub={c.Submarine?.Info.Name} hull={c.CurrentHull?.DisplayName} d={Vector2.Distance(c.WorldPosition, me.WorldPosition) / 100f:0.0} friendly={HumanAIController.IsFriendly(me, c)}").ToList();
                Screenshot("handheld");
            }
            else if (elapsed > 4.5 && elapsed < 7.5)
            {
                // Then the same shot in a flooded room: rounds no longer fall, they fly the underwater model.
                foreach (Hull hull in new[] { me.CurrentHull, Spawned.LastOrDefault()?.CurrentHull }.OfType<Hull>().Distinct())
                {
                    hull.WaterVolume = hull.Volume;
                }
                if (elapsed > 6.5 && !HandheldReport.ContainsKey("flooded"))
                {
                    HandheldReport["flooded"] = new Dictionary<string, object?>
                    {
                        ["submerged"] = aim.Weapon.SubmergedFraction,
                        ["characterInWater"] = me.AnimController.InWater,
                        ["targets"] = aim.Scanner.Targets.Select(t => $"{t.Kind} d={t.Distance:0.0} {t.Solution.Status} blocked={t.Blocked} t={t.Solution.FlightTime:0.00}").ToList(),
                        ["creature"] = Spawned.LastOrDefault() is { } c
                            ? $"{c.SpeciesName} dead={c.IsDead} cause={c.CauseOfDeath?.Type} removed={c.Removed} enabled={c.Enabled} sub={c.Submarine?.Info.Name} d={Vector2.Distance(c.WorldPosition, me.WorldPosition) / 100f:0.0} hostile={runtime.Context.Hostility.Of(me, c)}"
                            : null,
                    };
                    Screenshot("handheld-flooded");
                }
            }
            else if (elapsed >= 7.5 && !HandheldReport.ContainsKey("cannonRequested"))
            {
                // Last, a hitscan weapon: the round is an instant ray, solved by the same path a hitscan turret uses.
                HandheldReport["cannonRequested"] = true;
                Entity.Spawner.AddItemToSpawnQueue(ItemPrefab.Prefabs["handcannon".ToIdentifier()], me.Inventory, onSpawned: gun =>
                {
                    cannon = gun;
                    for (int i = 0; i < 6; i++)
                    {
                        Entity.Spawner.AddItemToSpawnQueue(ItemPrefab.Prefabs["handcannonround".ToIdentifier()], gun.OwnInventory);
                    }
                });
            }
        }
        if (cannon is not null && elapsed > 8.5 && !HandheldReport.ContainsKey("hitscan"))
        {
            if (!me.HeldItems.Contains(cannon))
            {
                if (harpoon is not null && me.HeldItems.Contains(harpoon))
                {
                    me.Inventory.TryPutItem(harpoon, me, [InvSlotType.Any]);
                }
                me.Inventory.TryPutItem(cannon, me, [InvSlotType.RightHand, InvSlotType.LeftHand]);
            }
            else if (elapsed > 10.5)
            {
                aimHeld = true;
                HandheldReport["hitscan"] = new Dictionary<string, object?>
                {
                    ["shot"] = aim.Weapon.ShotKnown ? aim.Weapon.Shot.ToString() : null,
                    ["hitscan"] = aim.Weapon.ShotKnown && aim.Weapon.Shot.Hitscan,
                    ["obstruction"] = DescribeObstruction(aim),
                    ["targets"] = aim.Scanner.Targets.Select(t => $"{t.Kind} d={t.Distance:0.0} {t.Solution.Status} blocked={t.Blocked} t={t.Solution.FlightTime:0.00}").ToList(),
                };
                aimHeld = false;
                Report["handheld"] = HandheldReport;
                Finish();
            }
            else
            {
                aimHeld = true;
            }
        }
        if (elapsed > 16)
        {
            HandheldReport.TryAdd("failure", $"hitscan phase: cannon={(cannon is null ? "not spawned" : "spawned")} held={cannon is not null && me.HeldItems.Contains(cannon)}");
            Report["handheld"] = HandheldReport;
            Finish();
        }
        if (elapsed > 12 && !HandheldReport.ContainsKey("kind"))
        {
            HandheldReport["failure"] = $"harpoon={(harpoon is null ? "not spawned" : "spawned")} held={harpoon is not null && me.HeldItems.Contains(harpoon)}";
            Report["handheld"] = HandheldReport;
            Finish();
        }
    }

    /// <summary>What the handheld obstruction ray meets, in the weapon's frame (diagnostics for a blocked solution).</summary>
    private static List<string> DescribeObstruction(AimModule aim)
    {
        var result = new List<string>();
        Vector2 offset = aim.Weapon.Frame?.SimPosition ?? Vector2.Zero;
        foreach (Target t in aim.Scanner.Targets)
        {
            Vector2 start = new Vector2(t.Solution.Muzzle.X, t.Solution.Muzzle.Y) - offset;
            Vector2 end = new Vector2(t.Solution.Impact.X, t.Solution.Impact.Y) - offset;
            FarseerPhysics.Dynamics.Body? body = Submarine.PickBody(start, end, null, Physics.CollisionLevel | Physics.CollisionWall);
            string hit = body is null ? "none" : $"{body.UserData?.GetType().Name ?? "no-userdata"}:{(body.UserData as MapEntity)?.Name}:{body.FixtureList.FirstOrDefault()?.CollisionCategories}";
            result.Add($"muzzle={t.Solution.Muzzle} impact={t.Solution.Impact} hit={hit} at={Submarine.LastPickedPosition + offset} fraction={Submarine.LastPickedFraction:0.00}");
        }
        return result;
    }

    private static void Fail(string reason)
    {
        Report["failure"] = reason;
        Note(reason);
        Finish();
    }

    private static void Finish()
    {
        if (stage == Stage.Done)
        {
            return;
        }
        stage = Stage.Done;
        shoot = false;
        var modules = new Dictionary<string, object?>();
        foreach (Module module in runtime.Host.Modules)
        {
            var (mean, p95, max) = module.Stats?.Summarize() ?? default;
            modules[module.Name] = new Dictionary<string, object?>
            {
                ["enabled"] = module.Enabled,
                ["disabledReason"] = module.DisabledReason,
                ["breaker"] = module.Breaker.State.ToString(),
                ["lastFailure"] = module.Breaker.LastFailure,
                ["meanMs"] = mean,
                ["p95Ms"] = p95,
                ["maxMs"] = max,
            };
        }
        Report["modules"] = modules;
        Report["log"] = Log;
        Report["screenshots"] = Shots;
        Report["samples"] = Samples;
        string path = Environment.GetEnvironmentVariable("BAROHAKA_SCENARIO_REPORT") ?? Path.Combine(Path.GetTempPath(), "barohaka-scenario.json");
        File.WriteAllText(path, JsonSerializer.Serialize(Report, new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);
        Console.WriteLine($"[Barohaka] [harness] report written to {path}");
        GameMain.Instance.Exit();
    }
}
