using Barotrauma;
using Barotrauma.Plugins;

namespace Barohaka.Platform;

/// <summary>
/// The mod's message kinds over the game's plugin networking. A header travels as its place in this enum, so the client's
/// and the server's builds hold the same one (a game test compares them). Registered once per load of the assembly.
/// </summary>
internal enum BarohakaNet : byte
{
    /// <summary>A player's smart vision, on or off (<see cref="SightMessage"/>), client to server.</summary>
    Sight = 0,

    /// <summary>A player's relations snapshot (<see cref="RelationsMessage"/>), server to client.</summary>
    Relations = 1,

    /// <summary>A player forgives everyone they hold a grudge against (<see cref="ForgiveMessage"/>), client to server.</summary>
    Forgive = 2,

    /// <summary>A player's game asks for its whole snapshot again (<see cref="ResyncMessage"/>): its round started after the server sent it.</summary>
    Resync = 3,
}

/// <summary>A player's smart vision, on or off: what only the player's own game knows and the server needs for enhanced vision.</summary>
internal struct SightMessage : INetSerializableStruct
{
    /// <summary>True while smart vision is on.</summary>
    [NetworkSerialize]
    public bool On { get; set; }
}

/// <summary>A player's whole relations snapshot: every character the game sends them and every submarine (Core RelationEntry, field by field).</summary>
internal struct RelationsMessage : INetSerializableStruct
{
    [NetworkSerialize]
    public System.Collections.Immutable.ImmutableArray<RelationEntryMessage> Entries { get; set; }
}

/// <summary>One entry of <see cref="RelationsMessage"/>.</summary>
internal struct RelationEntryMessage : INetSerializableStruct
{
    [NetworkSerialize]
    public ushort Id { get; set; }

    [NetworkSerialize]
    public byte Relation { get; set; }

    [NetworkSerialize]
    public byte Reasons { get; set; }

    [NetworkSerialize]
    public byte State { get; set; }

    [NetworkSerialize]
    public byte Target { get; set; }

    [NetworkSerialize]
    public bool IsSubmarine { get; set; }
}

/// <summary>A player's game, its round just started, asks for its whole relations snapshot.</summary>
internal struct ResyncMessage : INetSerializableStruct
{
    [NetworkSerialize]
    public bool Whole { get; set; }
}

/// <summary>A player's own reset of their grudges.</summary>
internal struct ForgiveMessage : INetSerializableStruct
{
    [NetworkSerialize]
    public bool All { get; set; }
}

/// <summary>Registers the mod's headers with the game's plugin networking.</summary>
internal static class Net
{
    /// <summary>A snapshot as the network carries it.</summary>
    public static RelationsMessage ToMessage(List<Core.Relations.RelationEntry> entries)
    {
        var builder = System.Collections.Immutable.ImmutableArray.CreateBuilder<RelationEntryMessage>(entries.Count);
        foreach (Core.Relations.RelationEntry e in entries)
        {
            builder.Add(new RelationEntryMessage
            {
                Id = e.Id, Relation = (byte)e.Relation, Reasons = (byte)e.Reasons, State = e.State, Target = e.Target, IsSubmarine = e.IsSubmarine,
            });
        }
        return new RelationsMessage { Entries = builder.MoveToImmutable() };
    }

    /// <summary>A snapshot from the network, into <paramref name="entries"/> (cleared first).</summary>
    public static void Read(RelationsMessage message, List<Core.Relations.RelationEntry> entries)
    {
        entries.Clear();
        foreach (RelationEntryMessage e in message.Entries.IsDefault ? [] : message.Entries)
        {
            entries.Add(new Core.Relations.RelationEntry(e.Id, (Core.Relations.Relation)e.Relation, (Core.Relations.RelationReason)e.Reasons, e.State, e.Target, e.IsSubmarine));
        }
    }

    /// <summary>The networking service with the headers registered, or null (said in the log) when there is none.</summary>
    public static IGameNetwork? Register(ModLog log)
    {
        IGameNetwork? network = Services.Get<IGameNetwork>(out string? why);
        if (network is null)
        {
            log.Warn("network", $"the game's plugin networking is not available ({why})");
            return null;
        }
        network.RegisterNetworkHeaders<BarohakaNet>();
        return network;
    }
}
