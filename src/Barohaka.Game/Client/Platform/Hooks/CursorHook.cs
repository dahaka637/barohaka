using System.Reflection;
using Barotrauma;
using HarmonyLib;

namespace Barohaka.Client.Platform.Hooks;

/// <summary>Character.UpdateLocalCursor postfix: the aim's command replaces the player's while the lock steers (ADR-0003).</summary>
internal static class CursorHook
{
    internal static IEnumerable<(string Name, MethodBase? Target)> Targets()
    {
        yield return ("Character.UpdateLocalCursor(Camera)", AccessTools.Method(typeof(Character), nameof(Character.UpdateLocalCursor), [typeof(Camera)]));
    }

    internal static void Install(Harmony harmony)
    {
        foreach (var (name, target) in Targets())
        {
            harmony.Patch(target ?? throw new MissingMethodException(name), postfix: new HarmonyMethod(typeof(CursorHook), nameof(Postfix)));
        }
    }

    private static void Postfix(Character __instance) => ClientRuntime.Current?.Cursor.AfterCursor(__instance);
}
