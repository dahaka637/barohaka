using System.Reflection;
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Platform.Hooks;

/// <summary>Character.DrawHUD prefix: the mod's HUD under the game's own item bar, in the game's HUD batch.</summary>
internal static class DrawHudHook
{
    internal static IEnumerable<(string Name, MethodBase? Target)> Targets()
    {
        yield return ("Character.DrawHUD(SpriteBatch, Camera, bool)",
            AccessTools.Method(typeof(Character), nameof(Character.DrawHUD), [typeof(SpriteBatch), typeof(Camera), typeof(bool)]));
    }

    internal static void Install(Harmony harmony)
    {
        foreach (var (name, target) in Targets())
        {
            harmony.Patch(target ?? throw new MissingMethodException(name), prefix: new HarmonyMethod(typeof(DrawHudHook), nameof(Prefix)));
        }
    }

    private static void Prefix(Character __instance, SpriteBatch spriteBatch, Camera cam) => ClientRuntime.Current?.DrawHud(__instance, spriteBatch, cam);
}
