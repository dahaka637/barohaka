using System.Text;
using System.Text.Json;
using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace Barohaka.Scenarios;

/// <summary>
/// Server half of the multiplayer scenario: when the test client has joined, starts a sandbox round in a fixed sub, seats
/// the client's character at a turret's periscope (the selection reaches the client through the game's own position
/// updates), powers the reactor and spawns crawlers in front of the turret. It then records, authoritatively, what the
/// client's turret did to them, and writes a JSON report. Everything the client sends is the game's normal input.
/// </summary>
public static class Harness
{
    private const string Sub = "Humpback";
    private const string Creature = "crawler";
    private const double ObserveSeconds = 75;

    private static readonly Harmony Harmony = new("barohaka.scenarios.server");
    private static readonly Dictionary<string, object?> Report = new();
    private static readonly List<string> Log = [];
    private static readonly List<Character> Spawned = [];
    private static Stage stage = Stage.WaitClient;
    private static double stageStarted;
    private static Item? periscope;
    private static Turret? turret;
    private static int shotsFired;
    private static Character? FarCreature;

    private enum Stage { WaitClient, WaitRound, Prepare, Observe, Done }

    public static void Start(object serverRuntime)
    {
        Harmony.Patch(AccessTools.Method(typeof(GameServer), nameof(GameServer.Update)), postfix: new HarmonyMethod(typeof(Harness), nameof(Tick)));
        Harmony.Patch(AccessTools.Method(typeof(Turret), "Launch"), postfix: new HarmonyMethod(typeof(Harness), nameof(AfterLaunch)));
        Note("server harness started");
    }

    private static void Note(string text)
    {
        Log.Add($"{Timing.TotalTime:0.00} {text}");
        Console.WriteLine($"[Barohaka] [harness] {text}");
    }

    private static void Advance(Stage next)
    {
        Note($"stage {stage} -> {next}");
        stage = next;
        stageStarted = Timing.TotalTime;
    }

    private static void AfterLaunch(Turret __instance)
    {
        if (__instance == turret)
        {
            shotsFired++;
        }
    }

    private static void Tick()
    {
        try
        {
            Step();
        }
        catch (Exception e)
        {
            Report["failure"] = e.ToString();
            Finish();
        }
    }

    private static void Step()
    {
        double now = Timing.TotalTime;
        GameServer? server = GameMain.Server;
        if (server is null || stage == Stage.Done)
        {
            return;
        }
        if (stage != Stage.WaitClient && now - stageStarted > 90)
        {
            Report["failure"] = $"timeout in {stage}";
            Finish();
            return;
        }
        Client? client = server.ConnectedClients.FirstOrDefault();
        switch (stage)
        {
            case Stage.WaitClient:
                if (client is not null && now - stageStarted > 8 && !server.GameStarted)
                {
                    GameMain.NetLobbyScreen.SelectedModeIdentifier = "sandbox".ToIdentifier();
                    SubmarineInfo? sub = SubmarineInfo.SavedSubmarines.FirstOrDefault(s => s.Name == Sub);
                    if (sub is not null)
                    {
                        GameMain.NetLobbyScreen.SelectedSub = sub;
                    }
                    Report["client"] = client.Name;
                    Note($"starting a round for {client.Name}: {server.TryStartGame()}");
                    Advance(Stage.WaitRound);
                }
                break;

            case Stage.WaitRound:
                if (GameMain.GameSession?.IsRunning == true && client?.Character is { IsDead: false } && now - stageStarted > 3)
                {
                    Advance(Stage.Prepare);
                }
                break;

            case Stage.Prepare:
                Prepare(client!.Character!);
                Advance(Stage.Observe);
                break;

            case Stage.Observe:
                Character? character = client?.Character;
                if (character is not null && character.SelectedItem != periscope && periscope is not null && !character.IsDead)
                {
                    periscope.TryInteract(character, ignoreRequiredItems: true, forceSelectKey: true);
                }
                bool allDead = false; // the client also tests the free camera; it ends the run by leaving
                if (allDead || character is null || now - stageStarted > ObserveSeconds)
                {
                    Report["shotsFired"] = shotsFired;
                    Report["creatures"] = Spawned.Select(c => $"{c.SpeciesName} dead={c.IsDead} vitality={c.Vitality:0}").ToList();
                    Report["killed"] = Spawned.Count(c => c.IsDead);
                    Report["secondsObserved"] = now - stageStarted;
                    Report["clientLeft"] = character is null;
                    Report["farCreature"] = FarCreature is null ? null : $"enabled={FarCreature.Enabled} at {FarCreature.WorldPosition}";
                    Finish();
                }
                break;
        }
    }

    private static void Prepare(Character character)
    {
        foreach (Item item in Item.ItemList.Where(i => i.Submarine == Submarine.MainSub))
        {
            if (item.GetComponent<Reactor>() is { } reactor)
            {
                reactor.PowerOn = true;
                reactor.AutoTemp = true;
            }
            if (turret is null && item.GetComponent<Controller>() is not null && item.Connections?.Find(c => c.Name == "position_out") is { } output)
            {
                foreach (Connection recipient in output.Recipients)
                {
                    if (recipient.Item.GetComponent<Turret>() is { } candidate && candidate.GetLoadedProjectiles().Any())
                    {
                        periscope = item;
                        turret = candidate;
                    }
                }
            }
        }
        if (turret is null)
        {
            throw new InvalidOperationException("no periscope-operated turret with ammunition in the sub");
        }
        Report["sub"] = Submarine.MainSub?.Info.Name;
        Report["turret"] = turret.Item.Prefab.Identifier.Value;
        // Entitle the test client to the free camera's relevance, as a host would with a trusted friend.
        Client? client = GameMain.Server!.ConnectedClients.FirstOrDefault(c => c.Character == character);
        bool entitle = Environment.GetEnvironmentVariable("BAROHAKA_SCENARIO_ENTITLE") != "0";
        if (client is not null)
        {
            // In memory only (the public field, not GivePermission/SetPermissions, which also save clientpermissions.xml):
            // the test account may hold saved permissions of its own, so the run decides them explicitly.
            client.Permissions = entitle ? client.Permissions | ClientPermissions.ConsoleCommands : ClientPermissions.None;
        }
        Report["entitled"] = entitle;
        character.TeleportTo(periscope!.WorldPosition);
        periscope.TryInteract(character, ignoreRequiredItems: true, forceSelectKey: true);

        Vector2 limits = turret.RotationLimits;
        float arcCenter = -(MathHelper.ToRadians(limits.X) + MathHelper.ToRadians(limits.Y)) / 2f;
        Vector2 pivot = new(turret.Item.WorldRect.X + turret.TransformedBarrelPos.X, turret.Item.WorldRect.Y - turret.TransformedBarrelPos.Y);
        for (int i = 0; i < 3; i++)
        {
            float angle = arcCenter + (i - 1) * 0.35f;
            Vector2 position = pivot + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (2800f + i * 600f);
            Entity.Spawner.AddCharacterToSpawnQueue(Creature.ToIdentifier(), position, c => Spawned.Add(c));
        }
        // One more, far beyond the streaming distance from the character: only the free camera can bring it in.
        Vector2 far = character.WorldPosition + new Vector2(0f, -35000f);
        Entity.Spawner.AddCharacterToSpawnQueue(Creature.ToIdentifier(), far, c => { FarCreature = c; Note($"far crawler at {c.WorldPosition}"); });
        Note($"seated {character.Name} at {periscope.Name}, spawned crawlers");
    }

    private static void Finish()
    {
        if (stage == Stage.Done)
        {
            return;
        }
        stage = Stage.Done;
        Report["log"] = Log;
        string path = Environment.GetEnvironmentVariable("BAROHAKA_SERVER_REPORT") ?? Path.Combine(Path.GetTempPath(), "barohaka-server.json");
        File.WriteAllText(path, JsonSerializer.Serialize(Report, new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);
        Note($"report written to {path}");
    }
}
