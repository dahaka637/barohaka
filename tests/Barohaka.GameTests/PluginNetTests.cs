using System.Reflection;
using Barohaka.Tests.Fixtures;
using Barohaka.Tests.Runner;

namespace Barohaka.GameTests;

/// <summary>The mod's messages over the game's plugin networking (docs/adr/0016), through the game's own serializer.</summary>
public static class PluginNetTests
{
    private static readonly Lazy<GameContext> ServerSide = new(() => new GameContext("server-net", Repo.Path(".baseline")));

    [Test]
    public static void SightMessage_TravelsFromTheClientsBuildToTheServers()
    {
        Assembly clientGame = GameContext.Baseline.Load("Barotrauma.dll");
        Assembly client = GameContext.Baseline.Load("Barohaka.Client.dll");
        Assembly serverGame = ServerSide.Value.Load("DedicatedServer.dll");
        Assembly server = ServerSide.Value.Load("Barohaka.Server.dll");
        foreach (bool on in new[] { true, false })
        {
            (byte[] bytes, int bits) = Write(clientGame, client, on);
            Check.Equal(on, Read(serverGame, server, bytes, bits), $"the special vision {(on ? "on" : "off")} arrives as sent");
        }
    }

    [Test]
    public static void Headers_AreTheSameOnBothSides()
    {
        // The game sends a header as its place within the registered enum's range: both builds must hold the same one.
        Type clientHeader = GameContext.Baseline.Load("Barohaka.Client.dll").GetType("Barohaka.Runtime.PluginNet+Header", throwOnError: true)!;
        ServerSide.Value.Load("DedicatedServer.dll");
        Type serverHeader = ServerSide.Value.Load("Barohaka.Server.dll").GetType("Barohaka.Runtime.PluginNet+Header", throwOnError: true)!;
        string Names(Type header) => string.Join(",", Enum.GetValues(header).Cast<object>().Select(v => $"{v}={Convert.ToInt32(v)}"));
        Check.Equal(Names(clientHeader), Names(serverHeader));
    }

    /// <summary>The message written as the game sends it (<c>INetSerializableStruct.Write</c>), with the client's build.</summary>
    private static (byte[] Bytes, int Bits) Write(Assembly game, Assembly mod, bool on)
    {
        Type message = mod.GetType("Barohaka.Runtime.SightMessage", throwOnError: true)!;
        object sight = Activator.CreateInstance(message)!;
        message.GetProperty("On")!.SetValue(sight, on);
        Type buffer = game.GetType("Barotrauma.Networking.ReadWriteMessage", throwOnError: true)!;
        object outgoing = Activator.CreateInstance(buffer)!;
        Type serializable = game.GetType("Barotrauma.INetSerializableStruct", throwOnError: true)!;
        Type writeMessage = game.GetType("Barotrauma.Networking.IWriteMessage", throwOnError: true)!;
        serializable.GetMethod("Write", [writeMessage])!.Invoke(sight, [outgoing]);
        return ((byte[])buffer.GetProperty("Buffer")!.GetValue(outgoing)!, (int)buffer.GetProperty("LengthBits")!.GetValue(outgoing)!);
    }

    /// <summary>The message read as the game reads it (<c>INetSerializableStruct.Read</c>), with the server's build.</summary>
    private static bool Read(Assembly game, Assembly mod, byte[] bytes, int bits)
    {
        Type message = mod.GetType("Barohaka.Runtime.SightMessage", throwOnError: true)!;
        Type buffer = game.GetType("Barotrauma.Networking.ReadWriteMessage", throwOnError: true)!;
        object incoming = Activator.CreateInstance(buffer, bytes, 0, bits, true)!;
        MethodInfo read = game.GetType("Barotrauma.INetSerializableStruct", throwOnError: true)!.GetMethods()
            .Single(m => m.Name == "Read" && m.IsGenericMethodDefinition).MakeGenericMethod(message);
        object sight = read.Invoke(null, [incoming])!;
        return (bool)message.GetProperty("On")!.GetValue(sight)!;
    }
}
