using System.Reflection;
using System.Reflection.Emit;
using Barotrauma;
using Barotrauma.Lights;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Platform.Hooks;

/// <summary>
/// The world's drawing, for the painters (<see cref="IWorldPainter"/>): Level.DrawBack (the ambient light),
/// LightManager.RenderLightMap with its GetVisibleHulls (the rooms' fill) and its local DrawCharacters (the characters),
/// LightManager.UpdateObstructVision (images before the world), and a call placed in GameScreen.DrawMap where the frame is
/// finished. P3 failed (ADR 0023): the character pass cannot be had by raising the rooms' light, so it stays a prefix.
/// </summary>
internal static class VisionHooks
{
    private static readonly Dictionary<Hull, Rectangle> NoRooms = new();

    internal static IEnumerable<(string Name, MethodBase? Target)> Targets()
    {
        yield return ("Level.DrawBack", AccessTools.Method(typeof(Level), nameof(Level.DrawBack)));
        yield return ("LightManager.RenderLightMap", AccessTools.Method(typeof(LightManager), nameof(LightManager.RenderLightMap)));
        yield return ("LightManager.GetVisibleHulls", AccessTools.Method(typeof(LightManager), "GetVisibleHulls"));
        yield return ("LightManager.RenderLightMap.DrawCharacters",
            AccessTools.FirstMethod(typeof(LightManager), m => m.Name.StartsWith("<RenderLightMap>g__DrawCharacters", StringComparison.Ordinal)));
        yield return ("LightManager.UpdateObstructVision", AccessTools.Method(typeof(LightManager), nameof(LightManager.UpdateObstructVision)));
        yield return ("GameScreen.DrawMap", AccessTools.Method(typeof(GameScreen), nameof(GameScreen.DrawMap)));
    }

    internal static void Install(Harmony harmony)
    {
        MethodBase[] t = Targets().Select(x => x.Target ?? throw new MissingMethodException(x.Name)).ToArray();
        harmony.Patch(t[0], postfix: Hook(nameof(LevelBackPostfix)));
        harmony.Patch(t[1], prefix: Hook(nameof(LightMapPrefix)), postfix: Hook(nameof(LightMapPostfix)));
        harmony.Patch(t[2], postfix: Hook(nameof(RoomsPostfix)));
        harmony.Patch(t[3], prefix: Hook(nameof(CharactersPrefix)));
        harmony.Patch(t[4], postfix: Hook(nameof(ObstructVisionPostfix)));
        harmony.Patch(t[5], transpiler: Hook(nameof(FrameDoneTranspiler)));
    }

    private static HarmonyMethod Hook(string name) => new(typeof(VisionHooks), name);

    private static void LevelBackPostfix() => ClientRuntime.Current?.Painting.LevelBack();

    private static void LightMapPrefix(SpriteBatch spriteBatch) => ClientRuntime.Current?.Painting.LightMap(spriteBatch);

    private static void LightMapPostfix() => ClientRuntime.Current?.Painting.LightMap(null);

    /// <summary>The rooms' fill, painted by a painter into the light map's batch; the game's own then has no rooms to fill.</summary>
    private static void RoomsPostfix(ref Dictionary<Hull, Rectangle> __result)
    {
        if (ClientRuntime.Current?.Painting.PaintRooms(__result) == true)
        {
            NoRooms.Clear();
            __result = NoRooms;
        }
    }

    /// <summary>Returning false skips the game's own character pass (a painter drew it).</summary>
    private static bool CharactersPrefix(SpriteBatch __0, Camera __1, bool __2) => ClientRuntime.Current?.Painting.PaintCharacters(__0, __1, __2) != true;

    private static void ObstructVisionPostfix(GraphicsDevice graphics, SpriteBatch spriteBatch, Camera cam) =>
        ClientRuntime.Current?.Painting.BeforeWorld(graphics, spriteBatch, cam);

    private static void FrameDone(GraphicsDevice graphics, SpriteBatch spriteBatch) => ClientRuntime.Current?.Painting.FrameDone(graphics, spriteBatch);

    /// <summary>
    /// GameScreen.DrawMap: a call to <see cref="FrameDone"/> where the world's frame is finished and about to be shown
    /// through the game's screen effects. Left as it is, with an error logged, if the place is not found.
    /// </summary>
    private static IEnumerable<CodeInstruction> FrameDoneTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> code = [.. instructions];
        int at = FrameDoneAt(code);
        if (at < 0)
        {
            ClientRuntime.Current?.Painting.Warn("draw", "GameScreen.DrawMap: the end of the frame was not found, smart vision keeps the game's colours");
            return code;
        }
        var first = new CodeInstruction(OpCodes.Ldarg_1);
        code[at].MoveLabelsTo(first);
        code.InsertRange(at, [first, new CodeInstruction(OpCodes.Ldarg_2), new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(VisionHooks), nameof(FrameDone)))]);
        return code;
    }

    /// <summary>The first <c>graphics.SetRenderTarget(null)</c> after the frame's grain, or -1.</summary>
    private static int FrameDoneAt(List<CodeInstruction> code)
    {
        MethodInfo grain = AccessTools.PropertyGetter(typeof(GameScreen), nameof(GameScreen.GrainEffect));
        MethodInfo setTarget = AccessTools.Method(typeof(GraphicsDevice), nameof(GraphicsDevice.SetRenderTarget), [typeof(RenderTarget2D)]);
        for (int i = code.FindLastIndex(c => c.Calls(grain)) + 1; i > 0 && i + 2 < code.Count; i++)
        {
            if (code[i].IsLdarg(1) && code[i + 1].opcode == OpCodes.Ldnull && code[i + 2].Calls(setTarget))
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>For the game tests: where the frame call goes in the game's own DrawMap (-1 if nowhere).</summary>
    internal static int FrameDoneInGame() =>
        FrameDoneAt(PatchProcessor.GetOriginalInstructions(AccessTools.Method(typeof(GameScreen), nameof(GameScreen.DrawMap))));
}
