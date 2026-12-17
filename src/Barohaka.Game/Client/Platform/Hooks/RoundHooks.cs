using System.Reflection;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.Platform.Hooks;

/// <summary>
/// Rounds as the game fires them, for the shared tracks (<see cref="World.RoundTracks"/>): Projectile.DoLaunch (not
/// Launch: turrets fire through Projectile.Use, which never calls Launch), Projectile.LaunchProjSpecific (an instant
/// ray traced) and Explosion.Explode. Postfixes; a failure is logged and the game goes on.
/// </summary>
internal static class RoundHooks
{
    internal static IEnumerable<(string Name, MethodBase? Target)> Targets()
    {
        yield return ("Projectile.DoLaunch", AccessTools.Method(typeof(Projectile), "DoLaunch", [typeof(Vector2)]));
        yield return ("Projectile.LaunchProjSpecific", AccessTools.Method(typeof(Projectile), "LaunchProjSpecific", [typeof(Vector2), typeof(Vector2)]));
        yield return ("Explosion.Explode", AccessTools.Method(typeof(Explosion), nameof(Explosion.Explode), [typeof(Vector2), typeof(Entity), typeof(Character)]));
    }

    internal static void Install(Harmony harmony)
    {
        MethodBase[] t = Targets().Select(x => x.Target ?? throw new MissingMethodException(x.Name)).ToArray();
        harmony.Patch(t[0], postfix: new HarmonyMethod(typeof(RoundHooks), nameof(Launched)));
        harmony.Patch(t[1], postfix: new HarmonyMethod(typeof(RoundHooks), nameof(Traced)));
        harmony.Patch(t[2], postfix: new HarmonyMethod(typeof(RoundHooks), nameof(Exploded)));
    }

    private static void Launched(Projectile __instance)
    {
        try
        {
            ClientRuntime.Current?.Context.Rounds.Launched(__instance, Timing.TotalTime);
        }
        catch (Exception e)
        {
            ClientRuntime.Current?.Report("rounds", e);
        }
    }

    private static void Traced(Projectile __instance, Vector2 startLocation, Vector2 endLocation)
    {
        try
        {
            ClientRuntime.Current?.Context.Rounds.Traced(__instance, startLocation, endLocation, Timing.TotalTime);
        }
        catch (Exception e)
        {
            ClientRuntime.Current?.Report("rounds", e);
        }
    }

    private static void Exploded(Explosion __instance, Vector2 worldPosition, Character attacker)
    {
        try
        {
            ClientRuntime.Current?.Context.Rounds.Exploded(worldPosition, __instance.Attack?.Range ?? 0f, attacker, Timing.TotalTime);
        }
        catch (Exception e)
        {
            ClientRuntime.Current?.Report("rounds", e);
        }
    }
}
