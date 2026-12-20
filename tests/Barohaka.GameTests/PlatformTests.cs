using System.Reflection;
using Barohaka.Tests.Runner;

namespace Barohaka.GameTests;

/// <summary>The platform against the game's own assemblies: what it patches, what it checks, what it sends.</summary>
public static class PlatformTests
{
    [Test]
    public static void HooksAndBindings_TargetsResolve()
    {
        // The client's own and the shared ones against the game; the shared ones again against the dedicated server.
        string[] clientSide = ["Barohaka.Client.Platform.Hooks", "Barohaka.Client.Platform.Bindings", "Barohaka.Platform.Hooks", "Barohaka.Platform.Bindings"];
        string[] serverSide = ["Barohaka.Platform.Hooks", "Barohaka.Platform.Bindings"];
        int client = CheckTargets(GameContext.Client, clientSide), server = CheckTargets(GameContext.Server, serverSide);
        Check.AtLeast(7, client, "every hook and binding of the client was found");
        Check.AtLeast(2, server, "every shared hook and binding of the server was found");
    }

    private static int CheckTargets(Assembly mod, string[] namespaces)
    {
        int checkedTargets = 0;
        foreach (Type owner in mod.GetTypes().Where(t => namespaces.Contains(t.Namespace)
            && t.GetMethod("Targets", BindingFlags.NonPublic | BindingFlags.Static) is not null))
        {
            foreach (object entry in (System.Collections.IEnumerable)owner.GetMethod("Targets", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null)!)
            {
                var tuple = (System.Runtime.CompilerServices.ITuple)entry;
                Check.True(tuple[1] is not null, $"{mod.GetName().Name} {owner.Name}: {tuple[0]} is not in the game");
                checkedTargets++;
            }
        }
        return checkedTargets;
    }

    [Test]
    public static void TheVisionsFrameHook_FindsTheEndOfTheGamesFrame()
    {
        Type hooks = GameContext.Client.GetType("Barohaka.Client.Platform.Hooks.VisionHooks", throwOnError: true)!;
        int at = (int)hooks.GetMethod("FrameDoneInGame", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null)!;
        Check.AtLeast(1, at, "the SetRenderTarget(null) after the grain, in GameScreen.DrawMap");
    }

    [Test]
    public static void TheGunnery_ReadsEveryAIRangeOfTheTurretAI()
    {
        foreach (Assembly mod in new[] { GameContext.Client, GameContext.Server })
        {
            Type hooks = mod.GetType("Barohaka.Platform.Hooks.GunneryHooks", throwOnError: true)!;
            var (before, after, effective) = ((int, int, int))hooks.GetMethod("RangeReadsInGame", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null)!;
            string side = mod.GetName().Name!;
            Check.AtLeast(1, before, $"{side}: Turret.CrewAIOperate reads AIRange");
            Check.Equal(0, after, $"{side}: no read of AIRange left");
            Check.Equal(before, effective, $"{side}: each read asks for the operator's range");
        }
    }

    [Test]
    public static void TheGunnery_GoesIntoTheTurretAI_AndComesOut()
    {
        // Harmony binds the patches by parameter name and compiles the transpiled method: a renamed parameter or bad IL
        // throws here, not in a player's game.
        foreach (var (context, mod) in new[] { (GameContext.Instance, GameContext.Client), (GameContext.ServerSide, GameContext.Server) })
        {
            Type harmonyType = context.Load("0Harmony.dll").GetType("HarmonyLib.Harmony", throwOnError: true)!;
            object harmony = Activator.CreateInstance(harmonyType, "barohaka.gametests.gunnery")!;
            Type hooks = mod.GetType("Barohaka.Platform.Hooks.GunneryHooks", throwOnError: true)!;
            try
            {
                hooks.GetMethod("Install", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [harmony]);
                int patched = ((IEnumerable<MethodBase>)harmonyType.GetMethod("GetPatchedMethods")!.Invoke(harmony, null)!).Count();
                Check.Equal(3, patched, $"{mod.GetName().Name}: the turret AI, its pointing check and the combat AI's attack");
            }
            finally
            {
                harmonyType.GetMethod("UnpatchSelf")!.Invoke(harmony, null);
            }
        }
    }

    [Test]
    public static void LinkCheck_FindsEveryReferenceInTheGame()
    {
        foreach (Assembly mod in new[] { GameContext.Client, GameContext.Server })
        {
            Type check = mod.GetType("Barohaka.Platform.LinkCheck", throwOnError: true)!;
            object?[] args = [mod, 0, 0];
            var missing = (List<string>)check.GetMethod("Run")!.Invoke(null, args)!;
            Check.True(missing.Count == 0, $"{mod.GetName().Name}: {string.Join(", ", missing)}");
            Check.AtLeast(1, (int)args[1]!, "references were checked");
        }
    }

    [Test]
    public static void ARelationEntry_TravelsFromTheServersBuildToTheClients()
    {
        Assembly clientGame = GameContext.Instance.Load("Barotrauma.dll");
        Assembly serverGame = GameContext.ServerSide.Load("DedicatedServer.dll");
        foreach (bool submarine in new[] { true, false })
        {
            (byte[] bytes, int bits) = Write(serverGame, GameContext.Server, id: 513, relation: 2, submarine);
            Check.Equal((513, 2, submarine), Read(clientGame, GameContext.Client, bytes, bits), $"{(submarine ? "a submarine" : "a character")} arrives as sent");
        }
    }

    [Test]
    public static void Headers_AreTheSameOnBothSides()
    {
        // The game sends a header as its place within the registered enum: both builds must hold the same one.
        static string Names(Assembly mod) => string.Join(",", Enum.GetValues(mod.GetType("Barohaka.Platform.BarohakaNet", throwOnError: true)!)
            .Cast<object>().Select(v => $"{v}={Convert.ToInt32(v)}"));
        Check.Equal(Names(GameContext.Client), Names(GameContext.Server));
    }

    [Test]
    public static void RelationsMessage_TravelsFromTheServersBuildToTheClients()
    {
        // 300 entries with every field at its ends: what one snapshot carries, written by the server's build and read by the client's.
        Assembly serverGame = GameContext.ServerSide.Load("DedicatedServer.dll");
        Assembly clientGame = GameContext.Instance.Load("Barotrauma.dll");
        Type serverEntry = GameContext.Server.GetType("Barohaka.Platform.RelationEntryMessage", throwOnError: true)!;
        Type serverMessage = GameContext.Server.GetType("Barohaka.Platform.RelationsMessage", throwOnError: true)!;
        var entries = Array.CreateInstance(serverEntry, 300);
        for (int i = 0; i < 300; i++)
        {
            object entry = Activator.CreateInstance(serverEntry)!;
            serverEntry.GetProperty("Id")!.SetValue(entry, (ushort)(i == 299 ? ushort.MaxValue : i));
            serverEntry.GetProperty("Relation")!.SetValue(entry, (byte)(i % 3));
            serverEntry.GetProperty("Reasons")!.SetValue(entry, (byte)(i % 2 == 0 ? 255 : 0));
            serverEntry.GetProperty("State")!.SetValue(entry, (byte)(i % 18));
            serverEntry.GetProperty("Target")!.SetValue(entry, (byte)(i % 4));
            serverEntry.GetProperty("IsSubmarine")!.SetValue(entry, i % 5 == 0);
            entries.SetValue(entry, i);
        }
        // The game ships its own System.Collections.Immutable: the array must be of that copy.
        Type immutable = GameContext.ServerSide.Load("System.Collections.Immutable.dll").GetType("System.Collections.Immutable.ImmutableArray", throwOnError: true)!;
        object array = immutable.GetMethods().Single(m => m.Name == "Create" && m.GetParameters() is [{ ParameterType.IsArray: true }])
            .MakeGenericMethod(serverEntry).Invoke(null, [entries])!;
        object message = Activator.CreateInstance(serverMessage)!;
        serverMessage.GetProperty("Entries")!.SetValue(message, array);
        (byte[] bytes, int bits) = WriteStruct(serverGame, message);
        object read = ReadStruct(clientGame, GameContext.Client.GetType("Barohaka.Platform.RelationsMessage", throwOnError: true)!, bytes, bits);
        var back = ((System.Collections.IEnumerable)read.GetType().GetProperty("Entries")!.GetValue(read)!).Cast<object>().ToList();
        Check.Equal(300, back.Count);
        for (int i = 0; i < 300; i++)
        {
            foreach (string field in new[] { "Id", "Relation", "Reasons", "State", "Target", "IsSubmarine" })
            {
                Check.Equal(serverEntry.GetProperty(field)!.GetValue(entries.GetValue(i))!.ToString(), back[i].GetType().GetProperty(field)!.GetValue(back[i])!.ToString(), $"{i}.{field}");
            }
        }
    }

    private static (byte[] Bytes, int Bits) WriteStruct(Assembly game, object value)
    {
        Type buffer = game.GetType("Barotrauma.Networking.ReadWriteMessage", throwOnError: true)!;
        object outgoing = Activator.CreateInstance(buffer)!;
        Type serializable = game.GetType("Barotrauma.INetSerializableStruct", throwOnError: true)!;
        serializable.GetMethod("Write", [game.GetType("Barotrauma.Networking.IWriteMessage", throwOnError: true)!])!.Invoke(value, [outgoing]);
        return ((byte[])buffer.GetProperty("Buffer")!.GetValue(outgoing)!, (int)buffer.GetProperty("LengthBits")!.GetValue(outgoing)!);
    }

    private static object ReadStruct(Assembly game, Type type, byte[] bytes, int bits)
    {
        Type buffer = game.GetType("Barotrauma.Networking.ReadWriteMessage", throwOnError: true)!;
        object incoming = Activator.CreateInstance(buffer, bytes, 0, bits, true)!;
        MethodInfo read = game.GetType("Barotrauma.INetSerializableStruct", throwOnError: true)!.GetMethods()
            .Single(m => m.Name == "Read" && m.IsGenericMethodDefinition).MakeGenericMethod(type);
        return read.Invoke(null, [incoming])!;
    }

    /// <summary>The message written as the game sends it (<c>INetSerializableStruct.Write</c>), with the given build.</summary>
    private static (byte[] Bytes, int Bits) Write(Assembly game, Assembly mod, ushort id, byte relation, bool submarine)
    {
        Type message = mod.GetType("Barohaka.Platform.RelationEntryMessage", throwOnError: true)!;
        object entry = Activator.CreateInstance(message)!;
        message.GetProperty("Id")!.SetValue(entry, id);
        message.GetProperty("Relation")!.SetValue(entry, relation);
        message.GetProperty("IsSubmarine")!.SetValue(entry, submarine);
        Type buffer = game.GetType("Barotrauma.Networking.ReadWriteMessage", throwOnError: true)!;
        object outgoing = Activator.CreateInstance(buffer)!;
        Type serializable = game.GetType("Barotrauma.INetSerializableStruct", throwOnError: true)!;
        Type writeMessage = game.GetType("Barotrauma.Networking.IWriteMessage", throwOnError: true)!;
        serializable.GetMethod("Write", [writeMessage])!.Invoke(entry, [outgoing]);
        return ((byte[])buffer.GetProperty("Buffer")!.GetValue(outgoing)!, (int)buffer.GetProperty("LengthBits")!.GetValue(outgoing)!);
    }

    /// <summary>The message read as the game reads it (<c>INetSerializableStruct.Read</c>), with the given build.</summary>
    private static (int Id, int Relation, bool Submarine) Read(Assembly game, Assembly mod, byte[] bytes, int bits)
    {
        Type message = mod.GetType("Barohaka.Platform.RelationEntryMessage", throwOnError: true)!;
        Type buffer = game.GetType("Barotrauma.Networking.ReadWriteMessage", throwOnError: true)!;
        object incoming = Activator.CreateInstance(buffer, bytes, 0, bits, true)!;
        MethodInfo read = game.GetType("Barotrauma.INetSerializableStruct", throwOnError: true)!.GetMethods()
            .Single(m => m.Name == "Read" && m.IsGenericMethodDefinition).MakeGenericMethod(message);
        object entry = read.Invoke(null, [incoming])!;
        return ((ushort)message.GetProperty("Id")!.GetValue(entry)!, (byte)message.GetProperty("Relation")!.GetValue(entry)!, (bool)message.GetProperty("IsSubmarine")!.GetValue(entry)!);
    }
}
