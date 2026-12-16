using System.Collections;
using System.Reflection;
using Barohaka.Tests.Fixtures;
using Barohaka.Tests.Runner;

namespace Barohaka.GameTests;

/// <summary>The built server against the pristine dedicated server: references and patch targets.</summary>
public static class ServerBindingTests
{
    private static readonly Lazy<GameContext> Context = new(() => new GameContext("server", Repo.Path(".baseline")));

    private static readonly Lazy<Assembly> Server = new(() =>
    {
        Context.Value.Load("DedicatedServer.dll");
        return Context.Value.Load("Barohaka.Server.dll");
    });

    [Test]
    public static void ModList_HasOnePluginAndTheLoaderOneStart()
    {
        // The game's plugin loader creates every IBarotraumaPlugin it finds; the installed loader calls GetMethod("Start").
        Type[] plugins = Server.Value.GetTypes().Where(t => t.GetInterface("Barotrauma.Plugins.IBarotraumaPlugin") is not null).ToArray();
        Check.Equal(1, plugins.Length, "plugins in the server assembly");
        Check.True(plugins[0].IsPublic && plugins[0].GetConstructor(Type.EmptyTypes) is not null, "the plugin can be created");
        Type entry = Server.Value.GetType("Barohaka.Entry", throwOnError: true)!;
        Check.Equal(1, entry.GetMethods(BindingFlags.Public | BindingFlags.Static).Count(m => m.Name == "Start"), "public Start methods");
    }

    [Test]
    public static void ServerLinkCheck_ResolvesEveryGameReference()
    {
        MethodInfo run = Server.Value.GetType("Barohaka.Compatibility.LinkCheck", throwOnError: true)!.GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!;
        object?[] arguments = [Server.Value, 0, 0];
        var missing = (List<string>)run.Invoke(null, arguments)!;
        Check.Equal(0, missing.Count, string.Join("; ", missing));
    }

    [Test(Edition = "Special")]
    public static void SpawnCommandTargets_AllExist()
    {
        Type command = Server.Value.GetType("Barohaka.Spawn.SpawnCommand", throwOnError: true)!;
        var targets = (IEnumerable)command.GetMethod("Targets", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null)!;
        int count = 0;
        foreach (object entry in targets)
        {
            count++;
            string name = (string)entry.GetType().GetField("Item1")!.GetValue(entry)!;
            Check.True(entry.GetType().GetField("Item2")!.GetValue(entry) is not null, $"{name} not found in the dedicated server");
        }
        Check.Equal(6, count);
    }

    [Test(Edition = "Special")]
    public static void LoadoutKitTargets_AllExist()
    {
        foreach (string type in new[] { "Barohaka.Spawn.LoadoutKit" })
        {
            var targets = (IEnumerable)Server.Value.GetType(type, throwOnError: true)!.GetMethod("Targets", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null)!;
            int count = 0;
            foreach (object entry in targets)
            {
                count++;
                string name = (string)entry.GetType().GetField("Item1")!.GetValue(entry)!;
                Check.True(entry.GetType().GetField("Item2")!.GetValue(entry) is not null, $"{name} not found in the dedicated server");
            }
            Check.True(count >= 1, type);
        }
    }

    [Test(Edition = "Special")]
    public static void TraitorIntelTargets_AllExist()
    {
        Type intel = Server.Value.GetType("Barohaka.Intel.TraitorIntel", throwOnError: true)!;
        var targets = (IEnumerable)intel.GetMethod("Targets", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null)!;
        int count = 0;
        foreach (object entry in targets)
        {
            count++;
            string name = (string)entry.GetType().GetField("Item1")!.GetValue(entry)!;
            Check.True(entry.GetType().GetField("Item2")!.GetValue(entry) is not null, $"{name} not found in the dedicated server");
        }
        Check.Equal(1, count);
    }

    [Test(Edition = "Special")]
    public static void CameraRelevanceTargets_AllExist()
    {
        Type relevance = Server.Value.GetType("Barohaka.Camera.CameraRelevance", throwOnError: true)!;
        var targets = (IEnumerable)relevance.GetMethod("Targets", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null)!;
        int count = 0;
        foreach (object entry in targets)
        {
            count++;
            string name = (string)entry.GetType().GetField("Item1")!.GetValue(entry)!;
            Check.True(entry.GetType().GetField("Item2")!.GetValue(entry) is not null, $"{name} not found in the dedicated server");
        }
        Check.Equal(4, count);
        Check.True((bool)relevance.GetProperty("BindingsResolve", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!,
            "Client.PermittedConsoleCommands and DebugConsole.Command.Names resolve");
    }
}
