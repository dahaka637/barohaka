using System.Reflection;
using Barotrauma;
using HarmonyLib;

namespace Barohaka.Client.Platform.Hooks;

/// <summary>
/// The mod's tick: after the game screen's update, which runs only while the game is not paused, before the network and
/// the interface update (docs/adr/0018: the official post-update hook runs after both, and also paused and in menus).
/// </summary>
internal static class TickHook
{
    /// <summary>The game members patched; the game tests check each one resolves.</summary>
    internal static IEnumerable<(string Name, MethodBase? Target)> Targets()
    {
        yield return ("GameScreen.Update(double)", AccessTools.Method(typeof(GameScreen), nameof(GameScreen.Update), [typeof(double)]));
    }

    internal static void Install(Harmony harmony)
    {
        foreach (var (name, target) in Targets())
        {
            harmony.Patch(target ?? throw new MissingMethodException(name), postfix: new HarmonyMethod(typeof(TickHook), nameof(Postfix)));
        }
    }

    private static void Postfix(double deltaTime) => ClientRuntime.Current?.Tick(deltaTime);
}
