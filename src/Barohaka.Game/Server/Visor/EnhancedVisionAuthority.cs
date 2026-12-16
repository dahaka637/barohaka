using System.Runtime.CompilerServices;
using Barohaka.Diagnostics;
using Barohaka.Runtime;
using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;

namespace Barohaka.Visor;

/// <summary>
/// Enhanced vision on a server with the mod (docs/adr/0016), where the game decides every hit: each player's game reports
/// its special vision (<see cref="SightMessage"/>), and every tick the buff goes to each player whose vision is on and who
/// wears the visor, and away from every other character (<see cref="EnhancedVision"/>); a change goes out with the
/// character's next position update. What players reported is forgotten when they leave and when the round ends. Bots
/// never have it.
/// </summary>
internal sealed class EnhancedVisionAuthority
{
    // The game keeps a plugin's message handlers and hooks for its whole load (and in 1.15.40.0 DeregisterHook removes
    // nothing): they are registered once per load and reach whichever authority runs, none after Stop.
    private static EnhancedVisionAuthority? current;
    private static bool registered;

    private readonly Dictionary<Client, bool> sights = [];
    private readonly Dictionary<Character, Client> players = [];
    private readonly List<Client> gone = [];

    /// <summary>
    /// Starts on a server whose plugin loader runs this copy; null on any other (an installed copy has no plugin services,
    /// and then no player gets the buff).
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)] // the services find the plugin by the assembly calling them
    public static EnhancedVisionAuthority? Start()
    {
        if (PluginNet.Network is not { } network)
        {
            return null;
        }
        if (!registered)
        {
            ISimpleHookService hooks = PluginServiceProvider.GetService<ISimpleHookService>();
            network.RegisterHandler<PluginNet.Header, SightMessage>(PluginNet.Header.Sight, Heard);
            hooks.RegisterHook<PluginOnPostUpdateDelegate>(Updated);
            hooks.RegisterHook<PluginRoundEndedDelegate>(RoundEnded);
            registered = true;
        }
        current = new EnhancedVisionAuthority();
        return current;
    }

    /// <summary>Stops, and takes the buff from everyone: nothing it gave outlives it.</summary>
    public void Stop()
    {
        if (current == this)
        {
            current = null;
        }
        sights.Clear();
        foreach (Character character in Character.CharacterList)
        {
            if (EnhancedVision.Reconcile(character, on: false))
            {
                character.HealthUpdateInterval = 0f; // the players see it with the next position update
            }
        }
    }

    private static void Heard(SightMessage message, Client client)
    {
        if (current is { } authority)
        {
            authority.sights[client] = message.On;
        }
    }

    private static void Updated(float deltaTime) => current?.Update();

    // Each player's game reports again for its next character (whose vision starts off).
    private static void RoundEnded(GameSession session) => current?.sights.Clear();

    // Called by the game's update loop, unguarded: nothing may escape into it.
    private void Update()
    {
        try
        {
            if (GameMain.Server is not { } server)
            {
                return;
            }
            players.Clear();
            foreach (Client client in server.ConnectedClients)
            {
                if (client.Character is { } character)
                {
                    players[character] = client;
                }
            }
            // Whoever left: what they reported goes with them.
            gone.Clear();
            foreach (Client reporter in sights.Keys)
            {
                if (!server.ConnectedClients.Contains(reporter))
                {
                    gone.Add(reporter);
                }
            }
            foreach (Client reporter in gone)
            {
                sights.Remove(reporter);
            }
            foreach (Character character in Character.CharacterList)
            {
                bool holds = players.TryGetValue(character, out Client? player) && sights.TryGetValue(player, out bool sight)
                    && EnhancedVision.Holds(character, sight);
                if (EnhancedVision.Reconcile(character, holds))
                {
                    character.HealthUpdateInterval = 0f; // the players see it with the next position update
                }
            }
        }
        catch (Exception e)
        {
            Log.Error("enhancedvision", e);
        }
    }
}
