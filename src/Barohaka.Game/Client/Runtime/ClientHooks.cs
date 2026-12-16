using System.Reflection;
using Barohaka.Diagnostics;
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Runtime;

/// <summary>
/// The only places the game calls into Barohaka on the client. Each target is patched once here and dispatched to the
/// modules by <see cref="ClientRuntime"/>; every method catches everything, because an exception escaping a Harmony patch
/// would surface inside the game's own update or draw.
/// </summary>
internal static class ClientHooks
{
    /// <summary>Every game method patched here, with the postfix it receives. Also enumerated by the game tests.</summary>
    internal static IEnumerable<(string Name, MethodBase? Target, string Postfix)> Targets()
    {
        yield return ("GameScreen.Update", AccessTools.Method(typeof(GameScreen), nameof(GameScreen.Update), [typeof(double)]), nameof(UpdatePostfix));
        yield return ("Character.UpdateLocalCursor", AccessTools.Method(typeof(Character), nameof(Character.UpdateLocalCursor), [typeof(Camera)]), nameof(LocalCursorPostfix));
        yield return ("Character.DrawHUD", AccessTools.Method(typeof(Character), nameof(Character.DrawHUD), [typeof(SpriteBatch), typeof(Camera), typeof(bool)]), nameof(DrawHudPostfix));
        yield return ("Sonar.DrawSonar", Tactical.SonarBinding.DrawMethod, nameof(DrawSonarPostfix));
        yield return ("Steering.DrawHUD", AccessTools.Method(typeof(Barotrauma.Items.Components.Steering), "DrawHUD", [typeof(SpriteBatch), typeof(Microsoft.Xna.Framework.Rectangle)]), nameof(SteeringDrawPostfix));
        yield return ("Level.DrawBack", AccessTools.Method(typeof(Level), nameof(Level.DrawBack)), nameof(LevelBackPostfix));
        yield return ("LightManager.GetVisibleHulls", AccessTools.Method(typeof(Barotrauma.Lights.LightManager), "GetVisibleHulls"), nameof(VisibleHullsPostfix));
        yield return ("LightManager.RenderLightMap", AccessTools.Method(typeof(Barotrauma.Lights.LightManager), nameof(Barotrauma.Lights.LightManager.RenderLightMap)),
            nameof(LightMapPostfix));
        yield return ("LightManager.UpdateObstructVision", AccessTools.Method(typeof(Barotrauma.Lights.LightManager), nameof(Barotrauma.Lights.LightManager.UpdateObstructVision)),
            nameof(ObstructVisionPostfix));
        yield return ("Explosion.Explode", AccessTools.Method(typeof(Explosion), nameof(Explosion.Explode), [typeof(Microsoft.Xna.Framework.Vector2), typeof(Entity), typeof(Character)]), nameof(ExplodedPostfix));
        yield return ("Steering.UpdateHUDComponentSpecific", AccessTools.Method(typeof(Barotrauma.Items.Components.Steering), "UpdateHUDComponentSpecific"), nameof(SteeringInputPostfix));
        // DoLaunch, not Launch: turrets fire through Projectile.Use, which never calls Launch (only handheld weapons do).
        yield return ("Projectile.DoLaunch", AccessTools.Method(typeof(Barotrauma.Items.Components.Projectile), "DoLaunch",
            [typeof(Microsoft.Xna.Framework.Vector2)]), nameof(RoundLaunchedPostfix));
        yield return ("Projectile.LaunchProjSpecific", AccessTools.Method(typeof(Barotrauma.Items.Components.Projectile), "LaunchProjSpecific",
            [typeof(Microsoft.Xna.Framework.Vector2), typeof(Microsoft.Xna.Framework.Vector2)]), nameof(RayTracedPostfix));
        yield return ("GameScreen.AddToGUIUpdateList", AccessTools.Method(typeof(GameScreen), nameof(GameScreen.AddToGUIUpdateList)), nameof(GuiListPostfix));
        yield return ("Camera.MoveCamera", AccessTools.Method(typeof(Camera), nameof(Camera.MoveCamera), [typeof(float), typeof(bool), typeof(bool), typeof(bool), typeof(bool?)]), nameof(MoveCameraPostfix));
#if SPECIAL
        // The free camera's position for a Barohaka server (special edition, docs/adr/0015).
        yield return ("Camera.ClientWrite", AccessTools.Method(typeof(Camera), nameof(Camera.ClientWrite)), nameof(CameraWritePostfix));
        // The server's replies for traitor intel and the spawn menu (special edition, docs/adr/0015).
        yield return ("DebugConsole.NewMessage", AccessTools.Method(AccessTools.TypeByName("Barotrauma.DebugConsole"), "NewMessage",
            [typeof(string), typeof(Microsoft.Xna.Framework.Color?), typeof(bool)]), nameof(ConsoleMessagePostfix));
#endif
        yield return ("Character.AddAttacker", AccessTools.Method(typeof(Character), nameof(Character.AddAttacker), [typeof(Character), typeof(float)]), nameof(BlowPostfix));
        yield return ("SubmarineEncounterMission.SonarLabels", AccessTools.PropertyGetter(typeof(SubmarineEncounterMission), nameof(SubmarineEncounterMission.SonarLabels)),
            nameof(EncounterSonarPostfix));
    }

    /// <summary>Hooks that run before the game method (those returning bool may skip it).</summary>
    internal static IEnumerable<(string Name, MethodBase? Target, string Prefix)> Prefixes()
    {
        // Before the character HUD: the overlay marks belong to the world, so the game's hotbar, health and item HUDs
        // stay readable on top of them (edge cues and cursor hints come after it, in the postfix).
        yield return ("Character.DrawHUD", AccessTools.Method(typeof(Character), nameof(Character.DrawHUD), [typeof(SpriteBatch), typeof(Camera), typeof(bool)]), nameof(DrawHudPrefix));
        yield return ("DebugConsole.Toggle", AccessTools.Method(AccessTools.TypeByName("Barotrauma.DebugConsole"), "Toggle"), nameof(ConsoleTogglePrefix));
        yield return ("GUI.TogglePauseMenu", AccessTools.Method(typeof(GUI), nameof(GUI.TogglePauseMenu), Type.EmptyTypes), nameof(PauseMenuPrefix));
        yield return ("Sonar.DrawSonar", Tactical.SonarBinding.DrawMethod, nameof(DrawSonarPrefix));
        yield return ("Steering.DrawHUD", AccessTools.Method(typeof(Barotrauma.Items.Components.Steering), "DrawHUD", [typeof(SpriteBatch), typeof(Microsoft.Xna.Framework.Rectangle)]), nameof(SteeringDrawPrefix));
        yield return ("Steering.UpdateHUDComponentSpecific", AccessTools.Method(typeof(Barotrauma.Items.Components.Steering), "UpdateHUDComponentSpecific"), nameof(SteeringInputPrefix));
        yield return ("Camera.MoveCamera", AccessTools.Method(typeof(Camera), nameof(Camera.MoveCamera), [typeof(float), typeof(bool), typeof(bool), typeof(bool), typeof(bool?)]), nameof(MoveCameraPrefix));
        yield return ("LightManager.RenderLightMap", AccessTools.Method(typeof(Barotrauma.Lights.LightManager), nameof(Barotrauma.Lights.LightManager.RenderLightMap)),
            nameof(LightMapPrefix));
        // A local function of RenderLightMap (compiled as <RenderLightMap>g__DrawCharacters|n_m).
        yield return ("LightManager.RenderLightMap.DrawCharacters", AccessTools.FirstMethod(typeof(Barotrauma.Lights.LightManager),
            m => m.Name.StartsWith("<RenderLightMap>g__DrawCharacters", StringComparison.Ordinal)), nameof(PaintCharactersPrefix));
    }

    /// <summary>Hooks placed inside a game method, where no call of its own falls. Also checked by the game tests.</summary>
    internal static IEnumerable<(string Name, MethodBase? Target, string Transpiler)> Transpilers()
    {
        yield return ("GameScreen.DrawMap", AccessTools.Method(typeof(GameScreen), nameof(GameScreen.DrawMap)), nameof(FrameDoneTranspiler));
    }

    public static void Install(Harmony harmony)
    {
        foreach (var (name, target, postfix) in Targets())
        {
            harmony.Patch(target ?? throw new MissingMethodException(name), postfix: new HarmonyMethod(typeof(ClientHooks), postfix));
        }
        foreach (var (name, target, prefix) in Prefixes())
        {
            harmony.Patch(target ?? throw new MissingMethodException(name), prefix: new HarmonyMethod(typeof(ClientHooks), prefix));
        }
        foreach (var (name, target, transpiler) in Transpilers())
        {
            harmony.Patch(target ?? throw new MissingMethodException(name), transpiler: new HarmonyMethod(typeof(ClientHooks), transpiler));
        }
        // Shared with the server: tells care (surgery, injections) from blows.
        Intel.Blows.Install(harmony);
    }

    /// <summary>
    /// GameScreen.DrawMap: a call to <see cref="FrameDone"/> where the world's frame is finished (lit, veiled, grained)
    /// and about to be shown through the game's own screen effects. Left as it is, with an error logged, if the place is
    /// not found.
    /// </summary>
    private static IEnumerable<CodeInstruction> FrameDoneTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> code = [.. instructions];
        int at = FrameDoneAt(code);
        if (at < 0)
        {
            Log.Error("draw", "GameScreen.DrawMap: the end of the frame was not found, smart vision keeps the game's colours");
            return code;
        }
        var first = new CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_1);
        code[at].MoveLabelsTo(first);
        code.InsertRange(at, [first, new CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_2),
            new CodeInstruction(System.Reflection.Emit.OpCodes.Call, AccessTools.Method(typeof(ClientHooks), nameof(FrameDone)))]);
        return code;
    }

    /// <summary>The first <c>graphics.SetRenderTarget(null)</c> after the frame's grain, or -1.</summary>
    private static int FrameDoneAt(List<CodeInstruction> code)
    {
        MethodInfo grain = AccessTools.PropertyGetter(typeof(GameScreen), nameof(GameScreen.GrainEffect));
        MethodInfo setTarget = AccessTools.Method(typeof(GraphicsDevice), nameof(GraphicsDevice.SetRenderTarget), [typeof(RenderTarget2D)]);
        for (int i = code.FindLastIndex(c => c.Calls(grain)) + 1; i > 0 && i + 2 < code.Count; i++)
        {
            if (code[i].IsLdarg(1) && code[i + 1].opcode == System.Reflection.Emit.OpCodes.Ldnull && code[i + 2].Calls(setTarget))
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>For the game tests: where the frame hook goes in the game's own DrawMap (-1 if nowhere).</summary>
    public static int FrameDoneInGame() =>
        FrameDoneAt(PatchProcessor.GetOriginalInstructions(Transpilers().First().Target ?? throw new MissingMethodException("GameScreen.DrawMap")));

    private static void FrameDone(GraphicsDevice graphics, SpriteBatch spriteBatch)
    {
        try
        {
            ClientRuntime.Instance?.OnFrameDone(graphics, spriteBatch);
        }
        catch (Exception e)
        {
            Log.Error("draw", e);
        }
    }

#if SPECIAL
    /// <summary>
    /// While the free camera is on, sends the camera position in the game's own spectating segment (the game sends it only
    /// for dead players). A Barohaka server streams the camera's surroundings to entitled clients; a vanilla one ignores it.
    /// </summary>
    private static void CameraWritePostfix(Camera __instance, in Barotrauma.Networking.SegmentTableWriter<Barotrauma.Networking.ClientNetSegment> segmentTableWriter,
        Barotrauma.Networking.IWriteMessage msg)
    {
        try
        {
            if (ClientRuntime.Instance?.Context.FreeCameraActive == true && Character.Controlled is { IsDead: false })
            {
                segmentTableWriter.StartNewSegment(Barotrauma.Networking.ClientNetSegment.SpectatingPos);
                msg.WriteSingle(__instance.Position.X);
                msg.WriteSingle(__instance.Position.Y);
            }
        }
        catch (Exception e)
        {
            Log.Error("camera", e);
        }
    }
#endif

#if SPECIAL
    // May run on any thread (the game queues console lines from anywhere): only a thread-safe hand-over.
    private static void ConsoleMessagePostfix(string msg)
    {
        try
        {
            Intel.IntelModule.Heard(msg);
            Spawn.SpawnModule.Heard(msg);
        }
        catch (Exception e)
        {
            Log.Error("intel", e);
        }
    }
#endif

    private static void BlowPostfix(Character __instance, Character character, float damage)
    {
        try
        {
            ClientRuntime.Instance?.OnBlow(__instance, character, damage);
        }
        catch (Exception e)
        {
            Log.Error("hostility", e);
        }
    }

    private static void EncounterSonarPostfix(SubmarineEncounterMission __instance, ref IEnumerable<(LocalizedString Label, Microsoft.Xna.Framework.Vector2 Position)> __result)
    {
        try
        {
            // Only while the vision may run (the Barohaka headset, docs/adr/0014) and the sonar overlay, which shows the
            // submarine where it is, does: paused or off, the game's sonar keeps its own guesses.
            if (ClientRuntime.Instance is { SonarOverlayLive: true, Context: { VisionAllowed: true } context })
            {
                Intel.IntelModule.ReplaceGuesses(__instance, ref __result, context.Settings.Current);
            }
        }
        catch (Exception e)
        {
            Log.Error("intel", e);
        }
    }

    private static void GuiListPostfix()
    {
        try
        {
            ClientRuntime.Instance?.OnGuiUpdateList();
        }
        catch (Exception e)
        {
            Log.Error("gui", e);
        }
    }

    /// <summary>Returning false skips the game's console toggle (a module took F3).</summary>
    private static bool ConsoleTogglePrefix()
    {
        try
        {
            return ClientRuntime.Instance?.OnConsoleToggle() != true;
        }
        catch (Exception e)
        {
            Log.Error("console", e);
            return true;
        }
    }

    /// <summary>
    /// Returning false keeps the pause menu shut: Escape with the F3 window open (no text box holding the keyboard, else the
    /// game would only have left it) belongs to the window, which closes its pop-up or itself in its own update.
    /// </summary>
    private static bool PauseMenuPrefix()
    {
        try
        {
            return GUI.PauseMenuOpen || !PlayerInput.KeyHit(Microsoft.Xna.Framework.Input.Keys.Escape) || ClientRuntime.Instance?.WindowTakesEscape != true;
        }
        catch (Exception e)
        {
            Log.Error("gui", e);
            return true;
        }
    }

    private static void UpdatePostfix(double deltaTime)
    {
        try
        {
            ClientRuntime.Instance?.OnUpdate((float)deltaTime);
        }
        catch (Exception e)
        {
            Log.Error("update", e);
        }
    }

    private static void MoveCameraPrefix(Camera __instance)
    {
        try
        {
            ClientRuntime.Instance?.OnMoveCamera(__instance);
        }
        catch (Exception e)
        {
            Log.Error("camera", e);
        }
    }

    private static void MoveCameraPostfix(Camera __instance)
    {
        try
        {
            ClientRuntime.Instance?.OnMovedCamera(__instance);
        }
        catch (Exception e)
        {
            Log.Error("camera", e);
        }
    }

    private static void LocalCursorPostfix(Character __instance)
    {
        try
        {
            ClientRuntime.Instance?.OnLocalCursor(__instance);
        }
        catch (Exception e)
        {
            Log.Error("cursor", e);
        }
    }

    private static readonly Dictionary<Hull, Microsoft.Xna.Framework.Rectangle> NoHulls = new();

    /// <summary>The sprite batch RenderLightMap draws with, while it runs (the room fill below is drawn into it).</summary>
    private static SpriteBatch? lightMapBatch;

    private static void LightMapPrefix(SpriteBatch spriteBatch) => lightMapBatch = spriteBatch;

    private static void LightMapPostfix() => lightMapBatch = null;

    /// <summary>
    /// The light map first draws the level's own light (background lights, glowing creatures, particles in the water),
    /// then paints every visible room over it with the room's ambient light, black unless the map maker set one, so that
    /// light never shows inside the submarine and rooms are lit by their lamps alone. Under smart vision the rooms are
    /// painted with the vision's light instead, in the same opaque fill the game had just begun (this runs inside it):
    /// rooms are lit like the water outside, lamps add on top, and the level's light stays hidden behind the hull (left
    /// unpainted, the water's glow showed over the walls). A room's own ambient light is kept where brighter. No room's
    /// data is touched (it is saved with the submarine).
    /// </summary>
    private static void VisibleHullsPostfix(ref Dictionary<Hull, Microsoft.Xna.Framework.Rectangle> __result)
    {
        try
        {
            if (ClientRuntime.Instance?.VisionLive != true || Rendering.VisionModule.AmbientOverride is not { } light)
            {
                return; // the vision paused or off: its paired passes are skipped too, the game draws its own way
            }
            if (lightMapBatch is { } batch)
            {
                foreach (var (hull, rect) in __result)
                {
                    Microsoft.Xna.Framework.Color own = hull.AmbientLight == Microsoft.Xna.Framework.Color.TransparentBlack
                        ? Microsoft.Xna.Framework.Color.Black
                        : hull.AmbientLight * (hull.AmbientLight.A / 255f);
                    var fill = new Microsoft.Xna.Framework.Color(Math.Max(own.R, light.R), Math.Max(own.G, light.G), Math.Max(own.B, light.B));
                    GUI.DrawRectangle(batch, new Microsoft.Xna.Framework.Vector2(rect.X, -rect.Y), new Microsoft.Xna.Framework.Vector2(rect.Width, rect.Height), fill, isFilled: true);
                }
            }
            NoHulls.Clear();
            __result = NoHulls;
        }
        catch (Exception e)
        {
            Log.Error("draw", e);
        }
    }

    /// <summary>The light map's character pass: under smart vision it is painted by the vision (VisionModule.PaintCharacters).</summary>
    private static bool PaintCharactersPrefix(SpriteBatch __0, Camera __1, bool __2)
    {
        try
        {
            return ClientRuntime.Instance?.OnPaintCharacters(__0, __1, __2) != true;
        }
        catch (Exception e)
        {
            Log.Error("draw", e);
            return true;
        }
    }

    private static void ObstructVisionPostfix(GraphicsDevice graphics, SpriteBatch spriteBatch, Camera cam)
    {
        try
        {
            ClientRuntime.Instance?.OnObstructVision(graphics, spriteBatch, cam);
        }
        catch (Exception e)
        {
            Log.Error("draw", e);
        }
    }

    private static void LevelBackPostfix()
    {
        try
        {
            ClientRuntime.Instance?.OnLevelBack();
        }
        catch (Exception e)
        {
            Log.Error("draw", e);
        }
    }

    private static void ExplodedPostfix(Explosion __instance, Microsoft.Xna.Framework.Vector2 worldPosition, Character attacker)
    {
        try
        {
            ClientRuntime.Instance?.OnExploded(worldPosition, __instance.Attack?.Range ?? 0f, attacker);
        }
        catch (Exception e)
        {
            Log.Error("rounds", e);
        }
    }

    private static void RoundLaunchedPostfix(Barotrauma.Items.Components.Projectile __instance)
    {
        try
        {
            ClientRuntime.Instance?.OnRoundLaunched(__instance, __instance.User);
        }
        catch (Exception e)
        {
            Log.Error("rounds", e);
        }
    }

    private static void RayTracedPostfix(Barotrauma.Items.Components.Projectile __instance, Microsoft.Xna.Framework.Vector2 startLocation, Microsoft.Xna.Framework.Vector2 endLocation)
    {
        try
        {
            ClientRuntime.Instance?.OnRayTraced(__instance, startLocation, endLocation);
        }
        catch (Exception e)
        {
            Log.Error("rounds", e);
        }
    }

    private static void SteeringDrawPrefix(Barotrauma.Items.Components.Steering __instance) => Steering(__instance, drawing: true, before: true);

    private static void SteeringDrawPostfix(Barotrauma.Items.Components.Steering __instance) => Steering(__instance, drawing: true, before: false);

    private static void SteeringInputPrefix(Barotrauma.Items.Components.Steering __instance) => Steering(__instance, drawing: false, before: true);

    private static void SteeringInputPostfix(Barotrauma.Items.Components.Steering __instance) => Steering(__instance, drawing: false, before: false);

    private static void Steering(Barotrauma.Items.Components.Steering steering, bool drawing, bool before)
    {
        try
        {
            ClientRuntime.Instance?.OnSteering(steering, drawing, before);
        }
        catch (Exception e)
        {
            Log.Error("sonar", e);
        }
    }

    private static void DrawSonarPrefix(object __instance)
    {
        try
        {
            ClientRuntime.Instance?.OnBeforeDrawSonar(__instance);
        }
        catch (Exception e)
        {
            Log.Error("draw", e);
        }
    }

    private static void DrawSonarPostfix(object __instance, SpriteBatch spriteBatch, Microsoft.Xna.Framework.Rectangle rect)
    {
        try
        {
            ClientRuntime.Instance?.OnDrawSonar(spriteBatch, __instance, rect);
        }
        catch (Exception e)
        {
            Log.Error("draw", e);
        }
    }

    private static void DrawHudPostfix(Character __instance, SpriteBatch spriteBatch, Camera cam)
    {
        try
        {
            if (__instance == Character.Controlled)
            {
                ClientRuntime.Instance?.OnDrawHudOverlay(spriteBatch, cam);
            }
        }
        catch (Exception e)
        {
            Log.Error("draw", e);
        }
    }

    private static void DrawHudPrefix(Character __instance, SpriteBatch spriteBatch, Camera cam)
    {
        try
        {
            if (__instance == Character.Controlled)
            {
                ClientRuntime.Instance?.OnDrawHud(spriteBatch, cam);
            }
        }
        catch (Exception e)
        {
            Log.Error("draw", e);
        }
    }
}
