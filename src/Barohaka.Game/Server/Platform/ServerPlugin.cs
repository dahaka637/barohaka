using Barotrauma.Plugins;

namespace Barohaka.Server.Platform;

/// <summary>The server's entry: the game's plugin loader creates it when the package is enabled and disposes of it when disabled.</summary>
public sealed class ServerPlugin : IBarotraumaPlugin
{
    private ServerRuntime? runtime;

    public void Init() => runtime = ServerRuntime.Start(typeof(ServerPlugin).Assembly);

    public void OnContentLoaded()
    {
    }

    public void Dispose()
    {
        runtime?.Stop();
        runtime = null;
    }
}
