using System.Reflection;
using System.Runtime.CompilerServices;
using Barohaka.Compatibility;
using Barohaka.Diagnostics;
using Barotrauma;

namespace Barohaka;

/// <summary>
/// Starts Barohaka, either way it reaches the game: called once by the loader the installer adds to the game
/// (<see cref="InstalledLoader"/>; on the client at the end of GameMain.Load on the loading thread, on the server at the end
/// of GameMain.Init), or by <see cref="Plugin"/> when the package is enabled in the mod list. It checks that every game
/// member Barohaka references still exists before installing anything; if not, Barohaka stays off and says why.
/// </summary>
public static class Entry
{
    /// <summary>The type the installer adds to the game's assembly (the installer's Patcher.LoaderType).</summary>
    public const string InstalledLoader = "Barotrauma.BarohakaLoader";

    /// <summary>Process-wide mark of the running copy: the installed one and the mod list's load apart and must not both run.</summary>
    private const string RunningKey = "Barohaka.Running";

    private static int started;
    private static bool composed, marked;

    /// <summary>
    /// Starts the installed copy. The installed loader finds this method by name alone: no other public method may be
    /// called Start. Safe to call more than once; never throws into the game.
    /// </summary>
    public static void Start() => Begin("installed into the game");

    /// <summary>Starts this copy of Barohaka, which reached the game as <paramref name="copy"/>, unless another copy runs.</summary>
    internal static void Begin(string copy)
    {
        if (Interlocked.Exchange(ref started, 1) == 1)
        {
            return;
        }
        try
        {
            Log.Bind();
            if (AppDomain.CurrentDomain.GetData(RunningKey) is string running)
            {
                Log.Warn("start", $"Barohaka {running} is already running; this copy ({copy}) stays off");
                return;
            }
            Assembly self = typeof(Entry).Assembly;
            string builtFor = self.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "GameVersion")?.Value ?? "?";
            List<string> missing = LinkCheck.Run(self, out int resolved, out int skipped);
            if (missing.Count > 0)
            {
                foreach (string member in missing)
                {
                    Log.Error("compat", $"missing: {member}");
                }
                Log.Error("compat", $"built for Barotrauma {builtFor}, running on {GameMain.Version}: {missing.Count} references do not resolve; Barohaka stays off");
                return;
            }
            Log.Info("compat", $"built for Barotrauma {builtFor}, running on {GameMain.Version}: {resolved} references resolved, {skipped} generic ones left to the game tests");
            AdoptFormerData();
            AppDomain.CurrentDomain.SetData(RunningKey, copy);
            marked = true;
            Compose();
        }
        catch (Exception e)
        {
            Log.Error("start", e);
            Unmark();
        }
    }

    /// <summary>Takes this copy down: every hook and command goes, and another copy may start. Never throws into the game.</summary>
    internal static void Stop()
    {
        if (Interlocked.Exchange(ref started, 0) == 0)
        {
            return;
        }
        try
        {
            if (composed)
            {
                composed = false;
                Decompose();
            }
        }
        catch (Exception e)
        {
            Log.Error("stop", e);
        }
        Unmark();
    }

    private static void Unmark()
    {
        if (marked)
        {
            marked = false;
            AppDomain.CurrentDomain.SetData(RunningKey, null);
        }
    }

    /// <summary>The mod's files kept under its former name (Baroraka) move to the current folder, before anything reads them.</summary>
    private static void AdoptFormerData()
    {
        try
        {
            switch (Core.Settings.DataFolder.AdoptFormer(Settings.ModFolder.ModData))
            {
                case Core.Settings.DataFolder.Adoption.Moved:
                    Log.Info("data", $"moved ModData/{Core.Settings.DataFolder.FormerName} (the mod's former name) to {Settings.ModFolder.Path}");
                    break;
                case Core.Settings.DataFolder.Adoption.BothKept:
                    Log.Info("data", $"ModData/{Core.Settings.DataFolder.FormerName} (the former name) is left as it is: {Settings.ModFolder.Path} is in use");
                    break;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("data", $"could not move the former ModData folder: {e.Message}; starting with a new one");
        }
    }

    // Separate methods so the JIT compiles the composition (and resolves its game references) only after the check passed.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Compose()
    {
        composed = true;
#if CLIENT
        Runtime.ClientRuntime.Start();
#elif SERVER
        Runtime.ServerRuntime.Start();
#endif
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Decompose()
    {
#if CLIENT
        Runtime.ClientRuntime.Stop();
#elif SERVER
        Runtime.ServerRuntime.Stop();
#endif
    }
}
