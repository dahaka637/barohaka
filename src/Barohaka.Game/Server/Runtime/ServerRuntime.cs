using Barohaka.Diagnostics;
using HarmonyLib;

namespace Barohaka.Runtime;

/// <summary>
/// Server composition root. The server side is optional: every Vision feature works against a vanilla host. Here it adds
/// the free camera's relevance extension for entitled clients (docs/02-architecture.md §7, ADR-0010) and the F3
/// catalogue's spawn command (not a cheat, unlike the game's spawnitem), and the visor's traitor intel.
/// </summary>
internal sealed class ServerRuntime
{
    public const string HarmonyId = "barohaka.server";

    private readonly Harmony harmony = new(HarmonyId);

    public static ServerRuntime? Instance { get; private set; }

    public static void Start()
    {
        Instance = new ServerRuntime();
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
        Log.Info("server", "ready");
        TestHarness.LoadIfRequested(Instance);
    }

    public static void Stop()
    {
        Spawn.SpawnCommand.Unregister();
        Instance?.harmony.UnpatchSelf();
        Instance = null;
    }
}
