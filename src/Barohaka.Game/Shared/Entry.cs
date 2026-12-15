using System.Reflection;
using System.Runtime.CompilerServices;
using Barohaka.Compatibility;
using Barohaka.Diagnostics;
using Barotrauma;

namespace Barohaka;

/// <summary>
/// Called once by the loader the installer adds to the game (Barotrauma.BarohakaLoader). On the client it runs at the end of
/// GameMain.Load on the loading thread; on the server at the end of GameMain.Init. It checks that every game member
/// Barohaka references still exists before installing anything; if not, Barohaka stays off and says why.
/// </summary>
public static class Entry
{
    private static int started;

    /// <summary>Starts Barohaka. Safe to call more than once; never throws into the game.</summary>
    public static void Start()
    {
        if (Interlocked.Exchange(ref started, 1) == 1)
        {
            return;
        }
        try
        {
            Log.Bind();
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
            Compose();
        }
        catch (Exception e)
        {
            Log.Error("start", e);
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

    // Separate method so the JIT compiles the composition (and resolves its game references) only after the check passed.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Compose()
    {
#if CLIENT
        Runtime.ClientRuntime.Start();
#elif SERVER
        Runtime.ServerRuntime.Start();
#endif
    }
}
