using System.Collections;
using System.Collections.Immutable;
using System.Reflection;
using Barohaka.Core.Loadouts;
using Barohaka.Core.Spawning;
using Barohaka.Diagnostics;
using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace Barohaka.Spawn;

/// <summary>
/// Server half of the F3 catalogue in multiplayer (<see cref="SpawnProtocol"/>). The game's <c>spawnitem</c> is a cheat, so
/// a server without "enablecheats" refuses it and the items never come. This adds a console command of Barohaka's own,
/// not a cheat: the game's client-command dispatch still checks the sender is the owner or was granted it, then this
/// queues the items with the round's spawner for the sender's living character (into its inventory, the floor when full;
/// or at the cursor the client sent, inside a submarine in its own coordinates) and answers in the sender's console once
/// they exist. The game's console is internal: its command list is reached by reflection (the game tests check it).
/// The F3 loadouts' <c>f3loadout</c> (<see cref="LoadoutProtocol"/>) is registered the same way: it empties the sender's
/// inventory and makes the loadout's items in their slots at once (<see cref="LoadoutKit"/>).
/// </summary>
internal static class SpawnCommand
{
    private const string Help = "f3spawn \"identifier\" inventory|cursor [1-100] [ticket]: spawns items for the sender (Barohaka's F3 catalogue; not a cheat, grant it with givecommandperm).";
    private const string LoadoutHelp = "f3loadout ticket payload: replaces the sender's inventory with one of their F3 loadouts (Barohaka; not a cheat, grant it with givecommandperm).";

    // The server's own console: looked up in the server assembly, since a process holding the client too has another.
    private static readonly Type? Console = typeof(GameServer).Assembly.GetType("Barotrauma.DebugConsole");
    private static readonly Type? CommandType = Console?.GetNestedType("Command", BindingFlags.Public);
    private static readonly PropertyInfo? Commands = Console is null ? null : AccessTools.Property(Console, "Commands");
    private static readonly FieldInfo? Names = CommandType is null ? null : AccessTools.Field(CommandType, "Names");
    private static readonly FieldInfo? ClientExecute = CommandType is null ? null : AccessTools.Field(CommandType, "OnClientRequestExecute");
    private static readonly ConstructorInfo? Create = CommandType is null ? null
        : AccessTools.Constructor(CommandType, [typeof(string), typeof(string), typeof(Action<string[]>), typeof(Func<string[][]>), typeof(bool)]);

    private static readonly List<object> registered = [];

    /// <summary>The game members this binds; the game tests check them against the dedicated server.</summary>
    internal static IEnumerable<(string Name, MemberInfo? Member)> Targets()
    {
        yield return ("DebugConsole", Console);
        yield return ("DebugConsole.Command", CommandType);
        yield return ("DebugConsole.Commands", Commands);
        yield return ("DebugConsole.Command.Names", Names);
        yield return ("DebugConsole.Command.OnClientRequestExecute", ClientExecute);
        yield return ("DebugConsole.Command(string, string, Action<string[]>, Func<string[][]>, bool)", Create);
    }

    /// <summary>Adds the commands, unless one of that name is there already (the predecessor's, or a reload's).</summary>
    public static void Register()
    {
        Add(SpawnProtocol.Command, Help, Spawn);
        Add(LoadoutProtocol.Command, LoadoutHelp, (client, _, args) => Loadout(client, args));
    }

    /// <summary>Adds a client command of Barohaka's (the F3 menu's, the visor's); taken out again by <see cref="Unregister"/>.</summary>
    internal static void Add(string commandName, string help, Action<Client, Vector2, string[]> execute)
    {
        if (Commands?.GetValue(null) is not IList list || Names is null || ClientExecute is null || Create is null)
        {
            throw new MissingMemberException("Barotrauma.DebugConsole", "Commands");
        }
        Identifier name = commandName.ToIdentifier();
        foreach (object? command in list)
        {
            if (command is not null && Names.GetValue(command) is ImmutableArray<Identifier> names && names.Contains(name))
            {
                Log.Info("spawn", $"{commandName} is already registered; keeping it");
                return;
            }
        }
        Action<string[]> local = _ => Log.Info("spawn", $"{commandName} is sent by a client's F3 menu; grant it to a player with: givecommandperm \"name\" {commandName}");
        object created = Create.Invoke([commandName, help, local, null, false]);
        ClientExecute.SetValue(created, (Action<Client, Vector2, string[]>)((client, cursor, args) =>
        {
            try
            {
                execute(client, cursor, args);
            }
            catch (Exception e)
            {
                Log.Error("spawn", e);
            }
        }));
        list.Add(created);
        registered.Add(created);
    }

    /// <summary>Takes the commands back out (the server runtime stops).</summary>
    public static void Unregister()
    {
        if (Commands?.GetValue(null) is IList list)
        {
            foreach (object command in registered)
            {
                list.Remove(command);
            }
        }
        registered.Clear();
    }

    // When each player last equipped a loadout: one makes and removes many items at once, so they are spaced out.
    private static readonly Dictionary<Client, double> lastLoadout = [];

    private static void Loadout(Client client, string[] args)
    {
        if (!LoadoutProtocol.TryParse(args, out int ticket, out List<LoadoutItem> items))
        {
            Reply(client, new LoadoutReply(ticket, LoadoutOutcome.Invalid));
            return;
        }
        double now = Timing.TotalTime;
        if (lastLoadout.TryGetValue(client, out double last) && now - last < LoadoutProtocol.CooldownSeconds)
        {
            Reply(client, new LoadoutReply(ticket, LoadoutOutcome.Busy));
            return;
        }
        lastLoadout[client] = now;
        lastLoadout.Keys.Where(c => !GameMain.Server!.ConnectedClients.Contains(c)).ToList().ForEach(c => lastLoadout.Remove(c));
        if (GameMain.Server is not { GameStarted: true } || GameMain.GameSession is null || Entity.Spawner is not { Removed: false }
            || client.Character is not { Removed: false, IsDead: false, Inventory: not null } character)
        {
            Reply(client, new LoadoutReply(ticket, LoadoutOutcome.NoCharacter));
            return;
        }
        LoadoutKit.Result result = LoadoutKit.Apply(character, items);
        Log.Info("spawn", $"{client.Name}: loadout of {items.Sum(i => i.Total)} items ({result.Placed} placed, {result.Dropped} dropped, {result.Unknown} unknown)");
        Reply(client, new LoadoutReply(ticket, LoadoutOutcome.Done, result.Placed, result.Dropped, result.Unknown));
    }

    private static void Reply(Client client, in LoadoutReply reply) =>
        GameMain.Server?.SendConsoleMessage(LoadoutProtocol.Format(reply), client,
            reply.Outcome == LoadoutOutcome.Done ? Color.LightGreen : Color.OrangeRed);

    private static void Spawn(Client client, Vector2 cursor, string[] args)
    {
        if (!SpawnProtocol.TryParse(args, out SpawnRequest request))
        {
            Reply(client, new SpawnReply(0, SpawnOutcome.Invalid));
            return;
        }
        if (GameMain.Server is not { GameStarted: true } || GameMain.GameSession is null || Entity.Spawner is not { Removed: false } spawner
            || client.Character is not { Removed: false, IsDead: false } character
            || request.Destination == SpawnDestination.Inventory && character.Inventory is null)
        {
            Reply(client, new SpawnReply(request.Ticket, SpawnOutcome.NoCharacter));
            return;
        }
        ItemPrefab? prefab = ItemPrefab.Prefabs.FirstOrDefault(p => p.Identifier.Value.Equals(request.Identifier, StringComparison.OrdinalIgnoreCase));
        if (prefab is null)
        {
            Reply(client, new SpawnReply(request.Ticket, SpawnOutcome.Unknown, Identifier: request.Identifier));
            return;
        }
        if (request.Destination == SpawnDestination.Cursor && !MathUtils.IsValid(cursor))
        {
            Reply(client, new SpawnReply(request.Ticket, SpawnOutcome.Invalid));
            return;
        }

        // The answer goes once every item exists (the spawner makes them on its next update), counting those that fit.
        int remaining = request.Amount, inInventory = 0;
        void Spawned(Item item)
        {
            if (request.Destination == SpawnDestination.Inventory && item.ParentInventory == character.Inventory)
            {
                inInventory++;
            }
            // Radios and other wireless items work for the requester's team, as when the game hands them out.
            foreach (WifiComponent wifi in item.GetComponents<WifiComponent>())
            {
                wifi.TeamID = character.TeamID;
            }
            if (--remaining == 0)
            {
                Reply(client, request.Destination == SpawnDestination.Inventory
                    ? new SpawnReply(request.Ticket, SpawnOutcome.Delivered, request.Amount, inInventory, prefab.Identifier.Value)
                    : new SpawnReply(request.Ticket, SpawnOutcome.Placed, request.Amount, 0, prefab.Identifier.Value));
            }
        }
        Submarine? inside = request.Destination == SpawnDestination.Cursor ? Hull.FindHull(cursor)?.Submarine : null;
        for (int i = 0; i < request.Amount; i++)
        {
            if (request.Destination == SpawnDestination.Inventory)
            {
                spawner.AddItemToSpawnQueue(prefab, character.Inventory, onSpawned: Spawned);
            }
            else if (inside is null)
            {
                spawner.AddItemToSpawnQueue(prefab, cursor, onSpawned: Spawned);
            }
            else
            {
                spawner.AddItemToSpawnQueue(prefab, cursor - inside.Position, inside, onSpawned: Spawned);
            }
        }
        Log.Info("spawn", $"{client.Name}: {request.Amount}x {prefab.Identifier} ({request.Destination})");
    }

    private static void Reply(Client client, in SpawnReply reply) =>
        GameMain.Server?.SendConsoleMessage(SpawnProtocol.Format(reply), client,
            reply.Outcome is SpawnOutcome.Delivered or SpawnOutcome.Placed ? Color.LightGreen : Color.OrangeRed);
}
