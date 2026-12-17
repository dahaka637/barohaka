using Barohaka.Authority;
using Barohaka.Core.Diagnostics;
using Barohaka.Core.Relations;
using Barohaka.Platform;
using Barohaka.World;
using Barotrauma;
using Barotrauma.Plugins;

namespace Barohaka.Client.Platform;

/// <summary>
/// The client's end of relations. In multiplayer the server's snapshots arrive as messages; alone, the game decides here,
/// so the same authority runs in this process, for the controlled character. Either way each snapshot replaces the last.
/// </summary>
internal sealed class RelationsLink
{
    private readonly RelationTable table = new();
    private readonly List<RelationChange> changes = [];
    private readonly List<RelationEntry> received = [];
    private readonly Viewer[] alone = new Viewer[1];
    private readonly Blows blows;
    private readonly RelationsAuthority authority;
    private IGameNetwork? network;

    public RelationsLink(WorldFrame frame, Func<double> clock, Action<Exception> report)
    {
        blows = new Blows(clock, report);
        authority = new RelationsAuthority(frame, blows, (_, entries) => Apply(entries));
        View = new RelationsView(table);
    }

    /// <summary>What features ask.</summary>
    public RelationsView View { get; }

    /// <summary>Uses the game's network (null alone, or without the service).</summary>
    public void Attach(IGameNetwork? gameNetwork, WorldFrame frame)
    {
        network = gameNetwork;
        foreach (Character character in frame.Characters)
        {
            Watch(character);
        }
    }

    /// <summary>A character the game created: its blows count, alone only (in multiplayer the server keeps the books).</summary>
    public void Watch(Character character)
    {
        if (GameMain.NetworkMember is null)
        {
            blows.Watch(character);
        }
    }

    /// <summary>A snapshot from the server.</summary>
    public void Receive(RelationsMessage message)
    {
        Net.Read(message, received);
        Apply(received);
    }

    /// <summary>One tick: alone, the authority decides for the controlled character.</summary>
    public void Update(double now)
    {
        if (GameMain.NetworkMember is null && Character.Controlled is { } me)
        {
            alone[0] = new Viewer("local", me, null);
            authority.Update(now, alone);
        }
    }

    /// <summary>The player forgives everyone they hold a grudge against (the quick options' reset).</summary>
    public void Forgive()
    {
        if (GameMain.NetworkMember is null)
        {
            if (Character.Controlled is { } me)
            {
                blows.Forgive(me);
            }
        }
        else
        {
            network?.Send(BarohakaNet.Forgive, new ForgiveMessage { All = true });
        }
    }

    /// <summary>
    /// A round started or ended: nothing of the last one holds. The server may have sent this round's snapshot before this
    /// game finished loading it, so in multiplayer this asks for it again.
    /// </summary>
    public void RoundChanged(bool started)
    {
        table.Clear();
        authority.Reset();
        if (GameMain.NetworkMember is null)
        {
            blows.Prune();
            return;
        }
        blows.Stop(); // alone it kept books; in multiplayer the server does
        if (started)
        {
            network?.Send(BarohakaNet.Resync, new ResyncMessage { Whole = true });
        }
    }

    /// <summary>Stops listening to blows.</summary>
    public void Stop() => blows.Stop();

    private void Apply(List<RelationEntry> snapshot) => table.Replace(snapshot, changes);
}
