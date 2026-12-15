using System.Reflection;
using Barohaka.Tests.Fixtures;
using Barohaka.Tests.Runner;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Barohaka.GameTests;

/// <summary>The staged (patched) game assemblies: the injected loader is where it should be and actually runs.</summary>
public static class LoaderTests
{
    private static readonly Lazy<GameContext> Staged = new(() => new GameContext("stage", Repo.Path(".stage")));

    [Test]
    public static void Client_CallsTheLoaderRightAfterLoadingSucceeded()
    {
        using AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(Repo.Path(".stage", "Barotrauma.dll"));
        MethodDefinition load = assembly.MainModule.GetType("Barotrauma.GameMain").Methods.Single(m => m.Name == "Load" && !m.HasParameters);
        Instruction anchor = load.Body.Instructions.Single(i => i.Operand is MethodReference { Name: "set_HasLoaded" });
        Check.Equal("Barohaka.Client.dll", anchor.Next.Operand as string);
        Check.Equal("Start", (anchor.Next.Next.Operand as MethodReference)?.Name);
        Check.Equal("Barotrauma.BarohakaLoader", (anchor.Next.Next.Operand as MethodReference)?.DeclaringType.FullName);
    }

    [Test]
    public static void Server_CallsTheLoaderAtTheEndOfInit()
    {
        using AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(Repo.Path(".stage", "DedicatedServer.dll"));
        MethodDefinition init = assembly.MainModule.GetType("Barotrauma.GameMain").Methods.Single(m => m.Name == "Init" && !m.HasParameters);
        Instruction ret = init.Body.Instructions.Single(i => i.OpCode == OpCodes.Ret);
        Check.Equal("Start", (ret.Previous.Operand as MethodReference)?.Name);
        Check.Equal("Barohaka.Server.dll", ret.Previous.Previous.Operand as string);
    }

    [Test]
    public static void Loader_WithoutTheMod_ReportsAndReturns()
    {
        MethodInfo start = Staged.Value.Load("Barotrauma.dll").GetType("Barotrauma.BarohakaLoader", throwOnError: true)!
            .GetMethod("Start", BindingFlags.Public | BindingFlags.Static)!;
        TextWriter original = Console.Error;
        var captured = new StringWriter();
        Console.SetError(captured);
        try
        {
            start.Invoke(null, ["Barohaka.Missing.dll"]);
        }
        finally
        {
            Console.SetError(original);
        }
        Check.True(captured.ToString().Contains("[Barohaka] did not start", StringComparison.Ordinal), captured.ToString());
    }

    [Test]
    public static void Loader_FindsAndStartsTheModEntry()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "Barohaka");
        Directory.CreateDirectory(folder);
        File.Copy(typeof(LoaderTests).Assembly.Location, Path.Combine(folder, "Fixture.dll"), overwrite: true);
        MethodInfo start = Staged.Value.Load("Barotrauma.dll").GetType("Barotrauma.BarohakaLoader", throwOnError: true)!
            .GetMethod("Start", BindingFlags.Public | BindingFlags.Static)!;
        int before = Barohaka.Entry.Calls;
        start.Invoke(null, ["Fixture.dll"]);
        Check.Equal(before + 1, Barohaka.Entry.Calls, "the loader resolved Barohaka.Entry.Start in the loaded assembly and called it");
    }
}
