using System.Collections;
using System.Reflection;
using Barohaka.Tests.Runner;

namespace Barohaka.GameTests;

/// <summary>The built client against the pristine game: every reference and every patch target must exist.</summary>
public static class ClientBindingTests
{
    private static readonly Lazy<Assembly> Client = new(() =>
    {
        GameContext.Baseline.Load("Barotrauma.dll");
        return GameContext.Baseline.Load("Barohaka.Client.dll");
    });

    private static Type Internal(string name) => Client.Value.GetType(name, throwOnError: true)!;

    [Test]
    public static void ModList_HasOnePluginAndTheLoaderOneStart()
    {
        // The game's plugin loader creates every IBarotraumaPlugin it finds; the installed loader calls GetMethod("Start").
        Type[] plugins = Client.Value.GetTypes().Where(t => t.GetInterface("Barotrauma.Plugins.IBarotraumaPlugin") is not null).ToArray();
        Check.Equal(1, plugins.Length, "plugins in the client assembly");
        Check.True(plugins[0].IsPublic && plugins[0].GetConstructor(Type.EmptyTypes) is not null, "the plugin can be created");
        Type entry = Client.Value.GetType("Barohaka.Entry", throwOnError: true)!;
        Check.Equal(1, entry.GetMethods(BindingFlags.Public | BindingFlags.Static).Count(m => m.Name == "Start"), "public Start methods");
    }

    [Test]
    public static void LinkCheck_ResolvesEveryGameReference()
    {
        MethodInfo run = Internal("Barohaka.Compatibility.LinkCheck").GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!;
        object?[] arguments = [Client.Value, 0, 0];
        var missing = (List<string>)run.Invoke(null, arguments)!;
        Check.Equal(0, missing.Count, string.Join("; ", missing));
        Check.AtLeast(150f, (int)arguments[1]!, "the check actually walked the references");
    }

    [Test]
    public static void ClientHookTargets_AllExist()
    {
        AssertTargets(Internal("Barohaka.Runtime.ClientHooks"));
    }

    [Test]
    public static void SettingsTabTargets_AllExist()
    {
        AssertTargets(Internal("Barohaka.Interface.SettingsTab"));
    }

    [Test]
    public static void GrenadeTargets_AllExist()
    {
        AssertTargets(Internal("Barohaka.Combat.GrenadeModule"));
    }

    [Test]
    public static void ThrowSimulator_FliesAGrenadeWithTheGamesEngine()
    {
        var report = (string)Internal("Barohaka.Combat.ThrowSimulator").GetMethod("SelfTest", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;
        Console.WriteLine("  ThrowSimulator: " + report);
    }

    [Test]
    public static void IntelTargets_AllExist()
    {
        AssertTargets(Internal("Barohaka.Intel.IntelModule"));
    }

    [Test]
    public static void LoadoutKitTargets_AllExist()
    {
        AssertTargets(Internal("Barohaka.Spawn.LoadoutKit"));
    }

    [Test]
    public static void BlowTargets_AllExist()
    {
        AssertTargets(Internal("Barohaka.Intel.Blows"));
    }

    [Test]
    public static void MissionTargets_AllExist()
    {
        AssertTargets(Internal("Barohaka.Intel.MissionTargets"));
    }

    [Test]
    public static void SpawnMenuTargets_AllExist()
    {
        AssertTargets(Internal("Barohaka.Spawn.SpawnModule"));
    }

    [Test]
    public static void WeaponProbe_BindsTheTurretSpringState()
    {
        Internal("Barohaka.Aim.WeaponProbe").GetMethod("Verify", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);
    }

    [Test]
    public static void TacticalScene_BindsTheTriggerAttacks()
    {
        Check.True((bool)Internal("Barohaka.Tactical.TacticalScene").GetMethod("Verify", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!);
    }

    [Test]
    public static void WeakPointProbe_BindsTheLimbHealth()
    {
        Check.True((bool)Internal("Barohaka.Aim.WeakPointProbe").GetMethod("Verify", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!);
    }

    [Test]
    public static void SonarBinding_CompilesItsAccessors()
    {
        Internal("Barohaka.Tactical.SonarBinding").GetMethod("Create", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);
    }

    [Test]
    public static void ConsoleCommandTargets_AllExist()
    {
        AssertTargets(Internal("Barohaka.Runtime.ConsoleCommands"));
    }

    [Test]
    public static void LogTargets_AllExist()
    {
        AssertTargets(Internal("Barohaka.Diagnostics.Log"));
    }

    [Test]
    public static void ClientPrefixTargets_AllExist()
    {
        AssertTargets(Internal("Barohaka.Runtime.ClientHooks"), "Prefixes");
    }

    [Test]
    public static void FrameHook_FindsTheEndOfTheFrame()
    {
        Type hooks = Internal("Barohaka.Runtime.ClientHooks");
        AssertTargets(hooks, "Transpilers");
        int at = (int)hooks.GetMethod("FrameDoneInGame", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;
        Check.True(at > 0, "GameScreen.DrawMap sets the back buffer after the grain");
    }

    private static void AssertTargets(Type hooks, string list = "Targets")
    {
        var targets = (IEnumerable)hooks.GetMethod(list, BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null)!;
        int count = 0;
        foreach (object entry in targets)
        {
            count++;
            Type tuple = entry.GetType();
            string name = (string)tuple.GetField("Item1")!.GetValue(entry)!;
            object? member = tuple.GetField("Item2")!.GetValue(entry);
            Check.True(member is not null, $"{name} not found in the game");
        }
        Check.AtLeast(1f, count);
    }
}
