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
/// here, so the authority runs in this process (the controlled character, and the bots); in multiplayer the server
/// decides, and this reports smart vision to it on every change and again for each new character or round, and the
/// server's health updates bring the buff back. The bots' gunnery (docs/adr/0025) runs where the AI runs: here alone,
/// idle in a multiplayer client.
/// </summary>
internal sealed class VisorLink(WorldFrame frame, Journal journal, Action<string, Exception> error)
{
    private readonly EnhancedVisionAuthority authority = new(frame);

    /// <summary>The bots' gunnery, which the runtime puts into the game's turret AI.</summary>
    public BotGunnery Gunnery { get; } = new(frame, journal, error);
    private readonly Viewer[] alone = new Viewer[1];
    private IGameNetwork? network;
    private bool? reported;
    private Character? reportedFor;

    public void Attach(IGameNetwork? gameNetwork) => network = gameNetwork;

    /// <summary>One tick with smart vision <paramref name="sightOn"/> (on and running).</summary>
    public void Update(bool sightOn)
    {
        Gunnery.Prune(Timing.TotalTime);
        if (GameMain.NetworkMember is null)
        {
            alone[0] = new Viewer("local", Character.Controlled, null);
            authority.Heard("local", sightOn);
            authority.Update(alone);
            return;
        }
        if (Character.Controlled != reportedFor)
        {
            reportedFor = Character.Controlled;
            reported = null;
        }
        if (reported != sightOn && network is not null && GameMain.Client is not null)
        {
            network.Send(BarohakaNet.Sight, new SightMessage { On = sightOn });
            reported = sightOn;
        }
    }

    public void RoundChanged()
    {
        reported = null;
        authority.RoundChanged();
        Gunnery.Reset();
    }

    /// <summary>Alone, takes the buff it gave; in multiplayer, tells the server the vision is off. The gunnery leaves the turret AI.</summary>
    public void Stop()
    {
        GunneryHooks.Stop(Gunnery);
        if (GameMain.NetworkMember is null)
        {
            authority.Stop();
        }
        else if (reported == true && GameMain.Client is not null)
        {
            network?.Send(BarohakaNet.Sight, new SightMessage { On = false });
        }
        reported = null;
    }
}
