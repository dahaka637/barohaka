using System.Reflection;
using Barotrauma;
using HarmonyLib;

namespace Barohaka.Client.Platform.Hooks;

/// <summary>GameScreen.AddToGUIUpdateList postfix: the features' widgets after the game's own (the map's frame that takes the click over it).</summary>
internal static class GuiHook
{
    internal static IEnumerable<(string Name, MethodBase? Target)> Targets()
    {
        yield return ("GameScreen.AddToGUIUpdateList", AccessTools.Method(typeof(GameScreen), nameof(GameScreen.AddToGUIUpdateList)));
    }

    internal static void Install(Harmony harmony)
    {
        foreach (var (name, target) in Targets())
        {
            harmony.Patch(target ?? throw new MissingMethodException(name), postfix: new HarmonyMethod(typeof(GuiHook), nameof(Postfix)));
        }
    }

    private static void Postfix()
    {
        try
        {
            ClientRuntime.Current?.Gui.Update();
        }
        catch (Exception e)
        {
            ClientRuntime.Current?.Report("gui", e);
        }
    }
}
