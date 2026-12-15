using Barohaka.Diagnostics;
using Barotrauma;
using Barotrauma.Plugins;

namespace Barohaka;

/// <summary>
/// Barohaka as a mod in the game's mod list (docs/adr/0013): the game's own plugin loader creates this when the package
/// is enabled and disposes of it when it is disabled. It starts the same composition as the installed loader
/// (<see cref="Entry"/>): the client once the game has finished loading, where the installed loader starts it (plugins load
/// with the content, before the game has built its console, screens and lights); the server at once, since all it does is
/// patch methods and add a console command, whose list the game's console builds on first use and never rebuilds. A game
/// that carries the installed loader runs that copy, and this one stays off.
/// </summary>
public sealed class Plugin : IBarotraumaPlugin
{
#if CLIENT
    private bool disposed;
#endif

    public void Init()
    {
        if (typeof(GameMain).Assembly.GetType(Entry.InstalledLoader) is not null)
        {
            Log.Info("start", "Barohaka is installed into the game (./barohaka install), and that copy runs; the one in the mod list stays off");
            return;
        }
#if CLIENT
        GameMain.ExecuteAfterContentFinishedLoading(() =>
        {
            if (!disposed)
            {
                Entry.Begin("from the mod list");
            }
        });
#else
        Entry.Begin("from the mod list");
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
    }
}
