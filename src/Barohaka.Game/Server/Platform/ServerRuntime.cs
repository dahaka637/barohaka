using System.Reflection;
using Barohaka.Authority;
using Barohaka.Core.Diagnostics;
using Barohaka.Core.Relations;
using Barohaka.Core.Resilience;
using Barohaka.Core.Runtime;
using Barohaka.Gunnery;
using Barohaka.Platform;
using Barohaka.Platform.Hooks;
using Barohaka.World;
using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using HarmonyLib;

namespace Barohaka.Server.Platform;

/// <summary>
/// The server's composition root: the log, the journal, the network headers, and what only the server knows, decided
/// every tick of the game's own update loop (an official hook, which the game calls unguarded and cannot take back: each
/// hook checks the runtime is alive and catches what it throws).
/// </summary>
internal sealed class ServerRuntime
{
    private readonly ModLog log = new(() => Timing.TotalTime);
    private readonly Journal journal = new(ModFolder.File("journal-server"), () => Timing.TotalTime);
    private readonly WorldFrame frame = new();
    private readonly Blows blows;
    private readonly List<Viewer> viewers = [];
    private readonly Dictionary<(Client, BarohakaNet), RateLimiter> limits = [];
    private readonly RelationsAuthority relations;
    private readonly EnhancedVisionAuthority enhancedVision;
    private readonly BotGunnery gunnery;
    private IGameNetwork? network;
    private Harmony? harmony;
    private bool alive;

    private ServerRuntime()
    {
        blows = new Blows(() => Timing.TotalTime, e => log.Error("blows", e));
        relations = new RelationsAuthority(frame, blows, Deliver);
        enhancedVision = new EnhancedVisionAuthority(frame);
        gunnery = new BotGunnery(frame, journal, log.Error);
    }

    /// <summary>Starts the server's part; null when the game changed under the mod or a hook could not go in.</summary>
    public static ServerRuntime? Start(Assembly self)
    {
        return Startup.Contained(() =>
        {
            var runtime = new ServerRuntime();
            return runtime.TryStart(self) ? runtime : null;
        });
    }

    private bool TryStart(Assembly self)
    {
        log.Attach(Services.Get<IDebugConsole>(out _), journal);
        journal.Session(GameMain.Version.ToString(), Startup.Version(self));
        // First: without the headers a player's message is misread and the player kicked; the handlers check alive.
        network = Net.Register(log);
        network?.RegisterHandler<BarohakaNet, SightMessage>(BarohakaNet.Sight, (message, client) => Guard("enhancedvision", r => r.enhancedVision.Heard(client, message.On)));
        network?.RegisterHandler<BarohakaNet, ForgiveMessage>(BarohakaNet.Forgive, (_, client) => Guard("forgive", r => r.Forgive(client)));
        network?.RegisterHandler<BarohakaNet, ResyncMessage>(BarohakaNet.Resync, (_, client) => Guard("resync", r => r.Resync(client)));
        if (!Startup.Compatible(self, log))
        {
            journal.Flush();
            return false;
        }
        try
        {
            ISimpleHookService hooks = Services.Get<ISimpleHookService>(out string? why) ?? throw new InvalidOperationException($"no hook service from the game: {why}");
            hooks.RegisterHook<PluginOnCharacterCreated>(character => Guard("blows", r => r.blows.Watch(character)));
            hooks.RegisterHook<PluginRoundStartedDelegate>(_ => Guard("round", static r => r.RoundChanged()));
            hooks.RegisterHook<PluginRoundEndedDelegate>(_ => Guard("round", static r => r.RoundChanged()));
            hooks.RegisterHook<PluginOnPostUpdateDelegate>(_ => Guard("tick", static r => r.Update()));
            frame.Refresh();
            foreach (Character character in frame.Characters)
            {
                blows.Watch(character);
            }
            alive = true;
            // The bots' gunnery (docs/adr/0025) on its own: without Harmony or its patches the rest runs, the buff included.
            harmony = Services.Get<IHarmonyProvider>(out string? noHarmony)?.GetHarmony();
            if (harmony is null)
            {
                log.Warn("gunnery", $"no Harmony from the game: {noHarmony}");
            }
            else
            {
                GunneryHooks.Start(harmony, gunnery, log.Error);
            }
        }
        catch (Exception e)
        {
            log.Error("start", e);
            Stop();
            return false;
        }
        log.Info("server", "ready");
        journal.Flush();
        return true;
    }

    /// <summary>Takes everything out, each step on its own.</summary>
    public void Stop()
    {
        alive = false;
        Shutdown.Run((step, e) => log.Error($"stop.{step}", e),
            ("enhancedvision", enhancedVision.Stop),
            ("gunnery", () => GunneryHooks.Stop(gunnery)),
            ("patches", () => harmony?.UnpatchSelf()),
            ("blows", blows.Stop),
            ("world", frame.Clear),
            ("journal", journal.Flush));
    }

    private void Update()
    {
        viewers.Clear();
        if (GameMain.Server is { } server)
        {
            IReadOnlyList<Client> clients = server.ConnectedClients;
            for (int i = 0; i < clients.Count; i++)
            {
                if (clients[i].InGame) // as the game itself sends round data (GameServer.ClientWrite): never to the lobby
                {
                    viewers.Add(new Viewer(clients[i], clients[i].Character, clients[i].SpectatePos));
                }
            }
        }
        frame.Refresh();
        enhancedVision.Update(viewers);
        gunnery.Prune(Timing.TotalTime);
        relations.Update(Timing.TotalTime, viewers);
        journal.FlushIfDue();
    }

    private void RoundChanged()
    {
        blows.Prune();
        limits.Clear();
        relations.Reset();
        enhancedVision.RoundChanged();
        gunnery.Reset();
    }

    private void Deliver(Viewer viewer, List<RelationEntry> entries)
    {
        if (viewer.Key is Client client)
        {
            network?.SendToClient(client, BarohakaNet.Relations, Net.ToMessage(entries));
        }
    }

    /// <summary>A player's game, its round just started, asks for its whole snapshot again.</summary>
    private void Resync(Client client)
    {
        if (Allowed(client, BarohakaNet.Resync))
        {
            relations.Forget(client);
        }
    }

    /// <summary>
    /// What a client asks of the server goes through at most once every <see cref="AskSeconds"/> per kind: a buggy or
    /// hostile client cannot flood the journal or the work.
    /// </summary>
    private bool Allowed(Client client, BarohakaNet kind)
    {
        if (!limits.TryGetValue((client, kind), out RateLimiter? limiter))
        {
            limits[(client, kind)] = limiter = new RateLimiter(AskSeconds);
        }
        return limiter.TryPass(Timing.TotalTime, out _);
    }

    /// <summary>Seconds between two requests of a kind from one client.</summary>
    private const double AskSeconds = 1.0;

    private void Forgive(Client client)
    {
        if (Allowed(client, BarohakaNet.Forgive) && client.Character is { } character)
        {
            blows.Forgive(character);
            journal.Write("forgive", "relations", client.Name);
        }
    }

    /// <summary>Runs a hook's body only while alive, catching what it throws.</summary>
    private void Guard(string area, Action<ServerRuntime> body)
    {
        if (!alive)
        {
            return;
        }
        try
        {
            body(this);
        }
        catch (Exception e)
        {
            log.Error(area, e);
        }
    }
}
