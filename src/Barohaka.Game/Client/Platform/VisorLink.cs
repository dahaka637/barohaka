using Barohaka.Authority;
using Barohaka.Core.Diagnostics;
using Barohaka.Gunnery;
using Barohaka.Platform;
using Barohaka.Platform.Hooks;
using Barohaka.World;
using Barotrauma;
using Barotrauma.Plugins;

namespace Barohaka.Client.Platform;

/// <summary>
/// The visor's server side, from the player's game. Enhanced vision (docs/adr/0016): alone, the game decides every hit
/// here, so the authority runs in this process; in multiplayer the server decides and its health updates bring the buff.
/// The bots' gunnery (docs/adr/0025) runs where the AI runs: here alone, idle in a multiplayer client.
/// </summary>
internal sealed class VisorLink(WorldFrame frame, Journal journal, Action<string, Exception> error)
{
    private readonly EnhancedVisionAuthority authority = new(frame);

    /// <summary>The bots' gunnery, which the runtime puts into the game's turret AI.</summary>
    public BotGunnery Gunnery { get; } = new(frame, journal, error);
    /// <summary>One tick.</summary>
    public void Update()
    {
        Gunnery.Prune(Timing.TotalTime);
        if (GameMain.NetworkMember is null)
        {
            authority.Update();
        }
    }

    public void RoundChanged() => Gunnery.Reset();

    /// <summary>Alone, takes the buff it gave. The gunnery leaves the turret AI.</summary>
    public void Stop()
    {
        GunneryHooks.Stop(Gunnery);
        if (GameMain.NetworkMember is null)
        {
            authority.Stop();
        }
    }
}
