using Barohaka.Gunnery;
using Barohaka.Platform.Hooks;
using HarmonyLib;

namespace Barohaka.Client.Platform.Hooks;

/// <summary>
/// Every patch of the client, installed once the runtime is alive; Harmony's UnpatchSelf takes them all back. The bots'
/// gunnery goes in last and on its own: if it cannot, the rest runs.
/// </summary>
internal static class AllHooks
{
    public static void Install(Harmony harmony, BotGunnery gunnery, Action<string, Exception> error)
    {
        TickHook.Install(harmony);
        CursorHook.Install(harmony);
        CameraHook.Install(harmony);
        DrawHudHook.Install(harmony);
        VisionHooks.Install(harmony);
        RoundHooks.Install(harmony);
        GuiHook.Install(harmony);
        SonarHooks.Install(harmony);
        GunneryHooks.Start(harmony, gunnery, error);
    }
}
