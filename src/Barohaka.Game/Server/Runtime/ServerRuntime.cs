using Barohaka.Diagnostics;
using HarmonyLib;

namespace Barohaka.Runtime;

/// <summary>
/// Server composition root. In both editions: the visor's enhanced vision, where the game decides every hit (docs/adr/0016). In the
/// special edition also the free camera's relevance extension for entitled clients (docs/02-architecture.md §7,
/// ADR-0010), the F3 catalogue's spawn command (not a cheat, unlike the game's spawnitem) and the visor's traitor intel.
/// </summary>
internal sealed class ServerRuntime
{
    public const string HarmonyId = "barohaka.server";

    private readonly Harmony harmony = new(HarmonyId);
    private Visor.EnhancedVisionAuthority? enhancedVision;

    public static ServerRuntime? Instance { get; private set; }

    public static void Start()
    {
        Instance = new ServerRuntime();
        try
        {
            Instance.enhancedVision = Visor.EnhancedVisionAuthority.Start();
        }
        catch (Exception e)
        {
            Log.Error("enhancedvision", $"the visor's enhanced vision is off: {e.Message}");
        }
#if SPECIAL
        // The rest is the special edition's (docs/adr/0015).
        try
        {
            Camera.CameraRelevance.Install(Instance.harmony);
        }
        catch (Exception e)
        {
            // A partial install must not stay half-patched.
            Instance.harmony.UnpatchSelf();
            Log.Error("camera", $"free camera relevance is off: {e.Message}");
        }
        try
        {
            Spawn.SpawnCommand.Register();
        }
        catch (Exception e)
        {
            Log.Error("spawn", $"the F3 spawn command is off: {e.Message}");
        }
        try
        {
            Intel.TraitorIntel.Install(Instance.harmony);
        }
        catch (Exception e)
        {
            Log.Error("intel", $"the visor's traitor intel is off: {e.Message}");
        }
#endif
        Log.Info("server", "ready");
#if SPECIAL
        TestHarness.LoadIfRequested(Instance);
#endif
    }

    public static void Stop()
    {
        ServerRuntime? runtime = Instance;
        Instance = null;
        // Each step on its own: one failing (the buff's removal walks every character) must not leave the others' patches
        // and commands bound to a stopped runtime.
        try
        {
            runtime?.enhancedVision?.Stop();
        }
        catch (Exception e)
        {
            Log.Error("visor", e);
        }
#if SPECIAL
        try
        {
            Spawn.SpawnCommand.Unregister();
        }
        catch (Exception e)
        {
            Log.Error("spawn", e);
        }
#endif
        runtime?.harmony.UnpatchSelf();
    }
}
