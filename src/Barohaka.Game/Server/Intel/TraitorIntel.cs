using System.Reflection;
using Barohaka.Core.Intel;
using Barohaka.Diagnostics;
using Barotrauma;
using Barotrauma.Networking;
using HarmonyLib;

namespace Barohaka.Intel;

/// <summary>
/// Tells the visor who the round's traitors are (<see cref="IntelProtocol"/>): when the server picks them
/// (TraitorManager.CreateTraitorEvent, after which their characters carry IsTraitor) it sends the line to the owner and to
/// clients granted <c>f3intel</c>; such a client may also ask with that command. Nobody else hears anything.
/// </summary>
internal static class TraitorIntel
{
    private const string Help = "f3intel: tells the sender's visor who the round's traitors are (Barohaka; the owner, or grant it with givecommandperm).";

    private static readonly MethodInfo? Created = AccessTools.Method(typeof(TraitorManager), "CreateTraitorEvent");

    /// <summary>The game members this binds; the game tests check them against the dedicated server.</summary>
    internal static IEnumerable<(string Name, MemberInfo? Member)> Targets()
    {
        yield return ("TraitorManager.CreateTraitorEvent", Created);
    }

    public static void Install(Harmony harmony)
    {
        harmony.Patch(Created ?? throw new MissingMethodException("TraitorManager.CreateTraitorEvent"),
            postfix: new HarmonyMethod(typeof(TraitorIntel), nameof(CreatedPostfix)));
        Spawn.SpawnCommand.Add(IntelProtocol.Command, Help, (client, _, _) => Send(client));
    }

    private static void CreatedPostfix()
    {
        try
        {
            if (GameMain.Server is not { } server)
            {
                return;
            }
            foreach (Client client in server.ConnectedClients)
            {
                if (Camera.CameraRelevance.IsEntitled(server, client, IntelProtocol.Command))
                {
                    Send(client);
                }
            }
        }
        catch (Exception e)
        {
            Log.Error("intel", e);
        }
    }

    /// <summary>The traitors now, to one client (the game's dispatch already checked an asking client's permission).</summary>
    private static void Send(Client client)
    {
        if (GameMain.Server is not { } server || Level.Loaded is not { } level)
        {
            return;
        }
        IEnumerable<ushort> traitors = Character.CharacterList.Where(c => c.IsTraitor && !c.Removed).Select(c => c.ID);
        server.SendConsoleMessage(IntelProtocol.Format(IntelProtocol.RoundKey(level.Seed), traitors), client, Microsoft.Xna.Framework.Color.Gray);
    }
}
