using System.Reflection;
using Barotrauma;
using HarmonyLib;

namespace Barohaka.Client.Platform.Hooks;

/// <summary>Camera.MoveCamera: the zoom limit raises the cursor offset before the camera moves and gives the game's back after.</summary>
internal static class CameraHook
{
    internal static IEnumerable<(string Name, MethodBase? Target)> Targets()
    {
        yield return ("Camera.MoveCamera(float, bool, bool, bool, bool?)",
            AccessTools.Method(typeof(Camera), nameof(Camera.MoveCamera), [typeof(float), typeof(bool), typeof(bool), typeof(bool), typeof(bool?)]));
    }

    internal static void Install(Harmony harmony)
    {
        foreach (var (name, target) in Targets())
        {
            harmony.Patch(target ?? throw new MissingMethodException(name),
                prefix: new HarmonyMethod(typeof(CameraHook), nameof(Prefix)), postfix: new HarmonyMethod(typeof(CameraHook), nameof(Postfix)));
        }
    }

    private static void Prefix(Camera __instance) => ClientRuntime.Current?.MoveCamera(__instance, moved: false);

    private static void Postfix(Camera __instance) => ClientRuntime.Current?.MoveCamera(__instance, moved: true);
}
