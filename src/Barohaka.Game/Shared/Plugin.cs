using System.Collections.Immutable;
using System.Reflection;
using Barohaka.Core.Resilience;
using Barohaka.Diagnostics;
using Barotrauma;
using Barotrauma.Plugins;

namespace Barohaka;

/// <summary>
/// Barohaka as a mod in the game's mod list (docs/adr/0013, 0014): the game's own plugin loader creates this when the
/// package is enabled and disposes of it when it is disabled. It starts the same composition as the installed loader
/// (<see cref="Entry"/>): the client once the game has finished loading, where the installed loader starts it (plugins load
/// with the content, before the game has built its console, screens and lights); the server at once, since all it does is
/// patch methods and add a console command, whose list the game's console builds on first use and never rebuilds. The mod
/// list decides which copy runs: this one marks itself as soon as it loads, so the installed copy, which the game starts
/// first, stays off, and takes over if the installed copy runs; when it goes, the installed copy comes back unless the
/// player's own list still holds Barohaka.
/// </summary>
public sealed class Plugin : IBarotraumaPlugin
{
#if CLIENT
    private bool disposed;
#endif

    public void Init()
    {
        // shortcut: one mark for every list copy (two Barohaka packages enabled at once share it), fine while one is.
        AppDomain.CurrentDomain.SetData(Entry.ModListKey, true);
#if CLIENT
        GameMain.ExecuteAfterContentFinishedLoading(() =>
        {
            if (!disposed && !Entry.Begin("from the mod list", fromModList: true))
            {
                // It could not start (a package built for another game version): the installed copy, kept off for it, runs.
                AppDomain.CurrentDomain.SetData(Entry.ModListKey, null);
                HandBack();
            }
        });
#else
        // The server's installed copy starts after the plugins (GameMain.Init): with the mark cleared it runs when this one
        // cannot (a package built for another game version), as on the client. A copy already running keeps it off anyway.
        if (!Entry.Begin("from the mod list", fromModList: true))
        {
            AppDomain.CurrentDomain.SetData(Entry.ModListKey, null);
        }
#endif
    }

    public void OnContentLoaded()
    {
    }

    public void Dispose()
    {
#if CLIENT
        disposed = true;
#endif
        Entry.Stop();
        AppDomain.CurrentDomain.SetData(Entry.ModListKey, null);
#if CLIENT
        HandBack();
#endif
    }

#if CLIENT
    /// <summary>
    /// Where the game keeps the player's own list while a server's is in place (private, read by reflection; a game test
    /// checks it is still there).
    /// </summary>
    internal static readonly FieldInfo? BackupList = typeof(ContentPackageManager.EnabledPackages)
        .GetNestedType("BackupPackages", BindingFlags.NonPublic)?.GetField("Regular", BindingFlags.Public | BindingFlags.Static);

    /// <summary>Starts the installed copy when the player's own list no longer holds Barohaka (Handover).</summary>
    private static void HandBack()
    {
        try
        {
            // The game unloads a package before it updates its list, so only the backup can answer; none: the player's change.
            bool? listed = BackupList?.GetValue(null) is ImmutableArray<RegularPackage> own ? own.Any(p => p.Name == "Barohaka") : null;
            MethodInfo? start = typeof(GameMain).Assembly.GetType(Entry.InstalledLoader)?.GetMethod("Start", BindingFlags.Public | BindingFlags.Static);
            if (start is null || !Handover.HandsBack(GameMain.IsExiting, listed))
            {
                return;
            }
            Log.Info("start", "the mod list's copy is off; the copy installed into the game takes over");
            start.Invoke(null, ["Barohaka.Client.dll"]);
        }
        catch (Exception e)
        {
            Log.Error("start", e);
        }
    }
#endif
}
