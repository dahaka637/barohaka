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
    public static void ModListBackup_IsWhereTheHandBackReadsIt()
    {
        // docs/adr/0014: the player's own list while a server's is in place; without it, joining a server that lacks the
        // mod would hand over to the installed copy.
        var field = (FieldInfo?)Client.Value.GetType("Barohaka.Plugin", throwOnError: true)!
            .GetField("BackupList", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null);
        Check.True(field is not null, "ContentPackageManager.EnabledPackages.BackupPackages.Regular exists");
        Type? backup = Nullable.GetUnderlyingType(field!.FieldType);
        Check.Equal("ImmutableArray`1", backup?.Name);
        Check.Equal("Barotrauma.RegularPackage", backup?.GetGenericArguments()[0].FullName);
    }

    [Test]
    public static void InstalledCopy_StaysOffWhileTheModListHoldsBarohaka_EveryTimeItIsAsked()
    {
        // docs/adr/0014: the game starts the installed copy first; the list copy marked itself when its plugin loaded.
        MethodInfo start = Client.Value.GetType("Barohaka.Entry", throwOnError: true)!.GetMethod("Start", BindingFlags.Public | BindingFlags.Static)!;
        TextWriter original = Console.Out;
        var captured = new StringWriter();
        Console.SetOut(captured);
        try
        {
            AppDomain.CurrentDomain.SetData("Barohaka.ModList", true);
            start.Invoke(null, null);
            start.Invoke(null, null);
            AppDomain.CurrentDomain.SetData("Barohaka.ModList", null);
            AppDomain.CurrentDomain.SetData("Barohaka.Running", "from the mod list");
            start.Invoke(null, null);
        }
        finally
        {
            AppDomain.CurrentDomain.SetData("Barohaka.ModList", null);
            AppDomain.CurrentDomain.SetData("Barohaka.Running", null);
            Console.SetOut(original);
        }
        string log = captured.ToString();
        Check.Equal(2, log.Split("enabled in the mod list, and that copy runs").Length - 1, log);
        Check.True(log.Contains("from the mod list is already running; this copy (installed into the game) stays off", StringComparison.Ordinal), log);
        Check.False(log.Contains("references resolved", StringComparison.Ordinal), "it never went on to start: " + log);
    }

    /// <summary>The special edition's own types (docs/adr/0015): all in it, none in the public one.</summary>
    private static readonly string[] SpecialTypes = ["Barohaka.Spawn.SpawnModule", "Barohaka.Spawn.LoadoutKit", "Barohaka.FreeCamera.FreeCameraModule",
        "Barohaka.Interface.SettingsTab", "Barohaka.Interface.DiagnosticsModule", "Barohaka.Diagnostics.TestHarness",
        "Barohaka.Core.Intel.IntelProtocol", "Barohaka.Core.Spawning.SpawnProtocol"];

    [Test(Edition = "Public")]
    public static void PublicEdition_CarriesNoneOfTheSpecialCode()
    {
        // docs/adr/0015: the mod has no training tools, no traitor intel, no settings tab of its own.
        foreach (string name in SpecialTypes)
        {
            Check.True(Client.Value.GetType(name) is null, $"{name} is the special edition's");
        }
        Check.True(Client.Value.GetType("Barohaka.Visor.VisorModule") is not null, "the headset is the public edition's");
        // Loading the type proves it implements every member of the game's ISetting.
        Type? page = Client.Value.GetType("Barohaka.Interface.ModSettingsPanel");
        Check.True(page?.GetInterfaces().Any(i => i.FullName == "Barotrauma.Plugins.ISetting") == true, "the Mod settings page is a setting the game's service takes");
    }

    [Test]
    public static void SettingsFormTargets_AllExist()
    {
        AssertTargets(Internal("Barohaka.Interface.SettingsForm"));
    }

    [Test(Edition = "Special")]
    public static void SpecialEdition_HasItsToolsAndNoHeadset()
    {
        foreach (string name in SpecialTypes)
        {
            Check.True(Client.Value.GetType(name) is not null, $"{name} is in the special edition (the public check looks for this name)");
        }
        Check.True(Client.Value.GetType("Barohaka.Visor.VisorModule") is null, "no headset in the special edition");
        Check.True(Client.Value.GetType("Barohaka.Interface.ModSettingsPanel") is null, "its options are in its own tab");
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

    [Test(Edition = "Special")]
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

    [Test(Edition = "Special")]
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

    [Test(Edition = "Special")]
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
    public static void WeaponProbe_BindsTheHeldWeaponsTurn()
    {
        Check.True((bool)Internal("Barohaka.Aim.WeaponProbe").GetMethod("VerifyHeldTurn", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!);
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
