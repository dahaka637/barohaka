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

    /// <summary>
    /// Whether an explosion does anything to what it reaches: afflictions, stun, damage to structures, items or the level's
    /// walls, an EMP, damage to ballast flora. A turret's shot fires one that only shakes the camera and flashes.
    /// </summary>
    private static bool Harms(Explosion explosion)
    {
        if (explosion.Attack is not { } attack)
        {
            return explosion.EmpStrength > 0f || explosion.BallastFloraDamage > 0f;
        }
        foreach (Affliction affliction in attack.Afflictions.Keys)
        {
            if (affliction.Strength > 0f)
            {
                return true;
            }
        }
        return attack.Stun > 0f || attack.StructureDamage > 0f || attack.ItemDamage > 0f || attack.LevelWallDamage > 0f
            || explosion.EmpStrength > 0f || explosion.BallastFloraDamage > 0f;
    }

    private static void Exploded(Explosion __instance, Vector2 worldPosition, Entity damageSource, Character attacker)
    {
        try
        {
            if (ClientRuntime.Current?.Context.Rounds is not { } rounds)
            {
                return;
            }
            // A sonar's explosion is a ping carrying a mod's afflictions (Real Sonar), not a blast.
            if (damageSource is Item item && World.SonarPings.IsPing(__instance) && Bindings.SonarBindings.SonarOf(item) is { } sonar)
            {
                rounds.Pings.Add(sonar, worldPosition, __instance.Attack?.Range ?? 0f, Timing.TotalTime);
            }
            else
            {
                rounds.Exploded(worldPosition, __instance.Attack?.Range ?? 0f, Harms(__instance), attacker, Timing.TotalTime);
            }
        }
        catch (Exception e)
        {
            ClientRuntime.Current?.Report("rounds", e);
        }
    }
}
