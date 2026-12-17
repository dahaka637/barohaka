using System.Reflection;
using Barohaka.Core.Runtime;
using Barotrauma;
using Barotrauma.Plugins;

namespace Barohaka.Platform;

/// <summary>What both sides do before composing anything: check that every game member the mod references still exists.</summary>
internal static class Startup
{
    /// <summary>True when the mod may run; false (with every missing member in the log) when the game changed under it.</summary>
    public static bool Compatible(Assembly self, ModLog log)
    {
        string builtFor = self.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "GameVersion")?.Value ?? "?";
        List<string> missing = LinkCheck.Run(self, out int resolved, out int skipped);
        if (missing.Count > 0)
        {
            log.Error("compat", Compatibility.Report(missing, builtFor, GameMain.Version.ToString()));
            return false;
        }
        log.Info("compat", $"built for Barotrauma {builtFor}, running on {GameMain.Version}: {resolved} references resolved, {skipped} generic ones left to the game tests");
        return true;
    }

    /// <summary>
    /// Runs one side's start: it runs in the game's queue of actions after loading, where an exception would skip the
    /// rest of the queue, so one is reported by the game (the mod's own log may not exist yet) and the mod stays off.
    /// </summary>
    public static T? Contained<T>(Func<T?> start) where T : class
    {
        try
        {
            return start();
        }
        catch (Exception e)
        {
            Services.Get<IDebugConsole>(out _)?.ThrowError("Barohaka could not start", e);
            return null;
        }
    }

    /// <summary>The mod's own version (the assembly's informational version).</summary>
    public static string Version(Assembly self) => self.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";
}
