using System.Reflection;
using Barohaka.Client.Platform.Bindings;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Platform.Hooks;

/// <summary>
/// The sonar (ADR 0024): Sonar.DrawSonar (prefix: the widened zoom; postfix: the overlay; finalizer: the real zoom back),
/// the navigation terminal's Steering.DrawHUD and UpdateHUDComponentSpecific (prefix and finalizer: what the player
/// sees, then the real values back), and SubmarineEncounterMission.SonarLabels (postfix). A failure is logged, the real
/// zoom always put back, and the game goes on.
/// </summary>
internal static class SonarHooks
{
    internal static IEnumerable<(string Name, MethodBase? Target)> Targets()
    {
        yield return ("Sonar.DrawSonar", SonarBindings.DrawSonar);
        yield return ("Steering.DrawHUD", AccessTools.Method(typeof(Steering), nameof(Steering.DrawHUD), [typeof(SpriteBatch), typeof(Rectangle)]));
        yield return ("Steering.UpdateHUDComponentSpecific", AccessTools.Method(typeof(Steering), nameof(Steering.UpdateHUDComponentSpecific)));
        yield return ("SubmarineEncounterMission.SonarLabels", AccessTools.PropertyGetter(typeof(SubmarineEncounterMission), nameof(SubmarineEncounterMission.SonarLabels)));
    }

    internal static void Install(Harmony harmony)
    {
        // Each optional: a renamed game method leaves its part of the sonar off (the widening, the terminal's reads, the
        // encounter's mark), the rest of the mod running; the game tests catch it on the next game version.
        MethodBase?[] t = Targets().Select(x => x.Target).ToArray();
        if (t[0] is { } draw)
        {
            harmony.Patch(draw, prefix: Hook(nameof(DrawPrefix)), postfix: Hook(nameof(DrawPostfix)), finalizer: Hook(nameof(PutBack)));
        }
        if (t[1] is { } steeringDraw)
        {
            harmony.Patch(steeringDraw, prefix: Hook(nameof(SteeringDrawPrefix)), finalizer: Hook(nameof(PutBack)));
        }
        if (t[2] is { } steeringInput)
        {
            harmony.Patch(steeringInput, prefix: Hook(nameof(SteeringInputPrefix)), finalizer: Hook(nameof(PutBack)));
        }
        if (t[3] is { } labels)
        {
            harmony.Patch(labels, postfix: Hook(nameof(LabelsPostfix)));
        }
    }

    private static HarmonyMethod Hook(string name) => new(typeof(SonarHooks), name);

    private static void DrawPrefix(object __instance)
    {
        try
        {
            ClientRuntime.Current?.Sonar.BeforeDraw(__instance);
        }
        catch (Exception e)
        {
            Report(e);
        }
    }

    private static void DrawPostfix(object __instance, SpriteBatch spriteBatch, Rectangle rect)
    {
        try
        {
            ClientRuntime.Current?.Sonar.AfterDraw(spriteBatch, __instance, rect);
        }
        catch (Exception e)
        {
            Report(e);
        }
    }

    private static void SteeringDrawPrefix(Steering __instance) => AtSteering(__instance, drawing: true);

    private static void SteeringInputPrefix(Steering __instance) => AtSteering(__instance, drawing: false);

    private static void AtSteering(Steering steering, bool drawing)
    {
        try
        {
            ClientRuntime.Current?.Sonar.BeforeSteering(steering, drawing);
        }
        catch (Exception e)
        {
            Report(e);
        }
    }

    /// <summary>Finalizer: runs whatever happened in the game's method; returning the exception leaves it as it was.</summary>
    private static Exception? PutBack(Exception? __exception)
    {
        try
        {
            ClientRuntime.Current?.Sonar.PutBack();
        }
        catch (Exception e)
        {
            Report(e);
        }
        return __exception;
    }

    private static void LabelsPostfix(SubmarineEncounterMission __instance, ref IEnumerable<(LocalizedString Label, Vector2 Position)> __result)
    {
        try
        {
            ClientRuntime.Current?.Sonar.SonarLabels(__instance, ref __result);
        }
        catch (Exception e)
        {
            ClientRuntime.Current?.Report("sonar", e);
        }
    }

    private static void Report(Exception e) => ClientRuntime.Current?.Report("sonar", e);
}
