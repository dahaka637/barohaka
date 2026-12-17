using Barohaka.Client.Platform;
using Barohaka.Core.Runtime;
using Barotrauma;
using Barotrauma.Plugins;

namespace Barohaka.Client;

/// <summary>
/// The client's entry and composition root: the game's plugin loader creates it when the package is enabled and disposes
/// of it when disabled; it gives the runtime the features (the runtime knows none by name).
/// The game loads the plugin before the package's other files (its texts, the visor) and calls
/// <see cref="OnContentLoaded"/> once they are in (<c>ContentPackage</c>'s FinalizePluginFileLoad); the runtime then
/// waits for the whole game to finish loading (the console, screens and lights), or starts at once when it already has,
/// as when the package is enabled mid-session.
/// </summary>
public sealed class ClientPlugin : IBarotraumaPlugin
{
    private ClientRuntime? runtime;
    private bool scheduled, disposed;

    public void Init()
    {
    }

    public void OnContentLoaded()
    {
        if (scheduled)
        {
            return;
        }
        scheduled = true;
        GameMain.ExecuteAfterContentFinishedLoading(() =>
        {
            if (!disposed)
            {
                runtime = ClientRuntime.Start(typeof(ClientPlugin).Assembly, Compose);
            }
        });
    }

    /// <summary>The features, each with whether it runs only with the visor on.</summary>
    private static IEnumerable<(Feature Feature, bool Gated)> Compose(ClientContext context) =>
    [
        (new Features.Visor.VisorFeature(), false),
        (new Features.Vision.VisionFeature(context), true),
        (new Features.Intel.IntelFeature(context), true),
        (new Features.Tracers.TracerFeature(context), true),
        (new Features.Grenades.GrenadeFeature(context), true),
        (new Features.Aim.AimFeature(context), true),
        (new Features.Map.MapFeature(context), true),
        (new Features.Sonar.SonarFeature(context), true),
        (new Features.Threats.ThreatFeature(context), true),
        (new Features.Interface.QuickWindowFeature(context), true),
    ];

    public void Dispose()
    {
        disposed = true;
        runtime?.Stop();
        runtime = null;
    }
}
