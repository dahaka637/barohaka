using System.Collections;
using System.Reflection;
using Barohaka.Compatibility;
using Barohaka.Diagnostics;
using Barotrauma;
using Barotrauma.Networking;
using HarmonyLib;
using Lidgren.Network;
using Microsoft.Xna.Framework;

namespace Barohaka.Camera;

/// <summary>
/// Server half of the free camera (docs/adr/0010). A Barohaka client in free camera sends the game's own "spectating
/// position" segment; the game stores it but ignores it while the player's character lives. For the owner and clients the
/// game itself would let use its <c>freecam</c> command, this keeps creatures near a recent camera position simulated and
/// streams their positions to that client, as the game already does for spectators. Everyone else gets nothing, and a
/// vanilla server just ignores the segment.
/// </summary>
internal static class CameraRelevance
{
    /// <summary>A camera position older than this no longer counts, seconds (clients send it about 20 times a second).</summary>
    public const double FreshSeconds = 1.0;

    /// <summary>How long an entitlement verdict is reused, seconds.</summary>
    public const double EntitlementSeconds = 1.0;

    /// <summary>The game command whose permission entitles a client (the game's own free camera).</summary>
    public const string Command = "freecam";

    private static readonly Func<object, Vector2> SpectatePosition = Accessors.Field<Vector2>(AccessTools.Field(typeof(Client), "spectatePos"));
    private static readonly FieldInfo? PermittedCommands = AccessTools.Field(typeof(Client), "PermittedConsoleCommands");
    // The server's own console type: by name alone, a process holding the client too could hand back the client's.
    private static readonly FieldInfo? CommandNames = typeof(GameServer).Assembly.GetType("Barotrauma.DebugConsole")?.GetNestedType("Command", BindingFlags.Public) is { } type
        ? AccessTools.Field(type, "Names")
        : null;

    private sealed class Camera
    {
        public double SentAt;
        public bool Entitled;
        public double EntitledAt = double.NegativeInfinity;
    }

    private static readonly Dictionary<Client, Camera> Cameras = new();

    // Rebuilt once per server tick: (client, position) of fresh, entitled cameras. Hot paths read these arrays only.
    private static Client[] activeClients = new Client[8];
    private static Vector2[] activePositions = new Vector2[8];
    private static int activeCount;

    internal static IEnumerable<(string Name, MethodBase? Target, string Postfix)> Targets()
    {
        yield return ("Client.SpectatePos.set", AccessTools.PropertySetter(typeof(Client), nameof(Client.SpectatePos)), nameof(SpectatePosSetPostfix));
        yield return ("GameServer.Update", AccessTools.Method(typeof(GameServer), nameof(GameServer.Update)), nameof(ServerUpdatePostfix));
        yield return ("GameServer.ClientWriteIngame", AccessTools.Method(typeof(GameServer), "ClientWriteIngame"), nameof(WriteIngamePostfix));
        yield return ("Character.GetDistanceSqrToClosestPlayer", AccessTools.Method(typeof(Character), "GetDistanceSqrToClosestPlayer"), nameof(ClosestPlayerPostfix));
    }

    /// <summary>The private members read here; the game tests check them.</summary>
    internal static bool BindingsResolve => PermittedCommands is not null && CommandNames is not null;

    public static void Install(Harmony harmony)
    {
        if (!BindingsResolve)
        {
            throw new MissingMemberException("Client.PermittedConsoleCommands or DebugConsole.Command.Names");
        }
        foreach (var (name, target, postfix) in Targets())
        {
            harmony.Patch(target ?? throw new MissingMethodException(name), postfix: new HarmonyMethod(typeof(CameraRelevance), postfix));
        }
    }

    private static void SpectatePosSetPostfix(Client __instance)
    {
        try
        {
            if (__instance.Character is { IsDead: false })
            {
                if (!Cameras.TryGetValue(__instance, out Camera? camera))
                {
                    Cameras[__instance] = camera = new Camera();
                }
                camera.SentAt = Timing.TotalTime;
            }
        }
        catch (Exception e)
        {
            Log.Error("camera", e);
        }
    }

    /// <summary>Once per server tick: drop departed or silent clients, then list the fresh entitled cameras.</summary>
    private static void ServerUpdatePostfix()
    {
        try
        {
            Array.Clear(activeClients, 0, activeCount); // no lingering references to departed clients
            activeCount = 0;
            if (Cameras.Count == 0 || GameMain.Server is not { } server)
            {
                return;
            }
            double now = Timing.TotalTime;
            List<Client>? departed = null;
            foreach (var (client, camera) in Cameras)
            {
                if (!server.ConnectedClients.Contains(client) || now - camera.SentAt > 10 * FreshSeconds)
                {
                    (departed ??= []).Add(client);
                    continue;
                }
                if (now - camera.SentAt > FreshSeconds || client.Character is not { IsDead: false })
                {
                    continue;
                }
                if (now - camera.EntitledAt > EntitlementSeconds)
                {
                    camera.Entitled = IsEntitled(server, client, Command);
                    camera.EntitledAt = now;
                }
                // A position from a client is checked before use: NaN would poison every distance it is compared with.
                if (camera.Entitled && SpectatePosition(client) is var position && MathUtils.IsValid(position))
                {
                    Add(client, position);
                }
            }
            if (departed is not null)
            {
                foreach (Client client in departed)
                {
                    Cameras.Remove(client);
                }
            }
        }
        catch (Exception e)
        {
            Log.Error("camera", e);
        }
    }

    private static void Add(Client client, Vector2 position)
    {
        if (activeCount == activeClients.Length)
        {
            Array.Resize(ref activeClients, activeCount * 2);
            Array.Resize(ref activePositions, activeCount * 2);
        }
        activeClients[activeCount] = client;
        activePositions[activeCount] = position;
        activeCount++;
    }

    /// <summary>The game's own rule for a console command: the owner, or console permission with that command allowed.</summary>
    internal static bool IsEntitled(GameServer server, Client client, string commandName)
    {
        if (server.OwnerConnection is not null && server.OwnerConnection == client.Connection)
        {
            return true;
        }
        if (!client.HasPermission(ClientPermissions.ConsoleCommands) || PermittedCommands!.GetValue(client) is not IEnumerable commands)
        {
            return false;
        }
        foreach (object command in commands)
        {
            if (CommandNames!.GetValue(command) is IEnumerable names)
            {
                foreach (object name in names)
                {
                    if (name.ToString()!.Equals(commandName, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    /// <summary>Mirrors the game's relevance loop for characters near the camera (ClientWriteIngame).</summary>
    private static void WriteIngamePostfix(Client c)
    {
        try
        {
            int index = Array.IndexOf(activeClients, c, 0, activeCount);
            if (index < 0 || c.NeedsMidRoundSync)
            {
                return;
            }
            Vector2 camera = activePositions[index];
            foreach (Character character in Character.CharacterList)
            {
                if (!character.Enabled || character == c.Character)
                {
                    continue;
                }
                float distance = Vector2.Distance(camera, character.WorldPosition);
                if (distance >= character.Params.DisableDistance || c.PendingPositionUpdates.Contains(character))
                {
                    continue;
                }
                // The game's interval grows with distance from the character (0 s at 10 m, 1 s at 100 m); same curve from the camera.
                float interval = MathHelper.Clamp((distance - 1000f) / 9000f, 0f, 1f);
                c.PositionUpdateLastSent.TryGetValue(character, out float lastSent);
                if (lastSent > NetTime.Now)
                {
                    c.PositionUpdateLastSent.Remove(character);
                }
                else if (lastSent > NetTime.Now - interval)
                {
                    continue;
                }
                c.PendingPositionUpdates.Enqueue(character);
            }
        }
        catch (Exception e)
        {
            Log.Error("camera", e);
        }
    }

    /// <summary>Keeps characters near an entitled camera simulated, as the game does near spectators.</summary>
    private static void ClosestPlayerPostfix(Character __instance, ref float __result)
    {
        try
        {
            for (int i = 0; i < activeCount; i++)
            {
                __result = MathF.Min(__result, Vector2.DistanceSquared(activePositions[i], __instance.WorldPosition));
            }
        }
        catch (Exception e)
        {
            Log.Error("camera", e);
        }
    }
}
