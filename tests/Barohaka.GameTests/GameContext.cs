using System.Reflection;
using System.Runtime.Loader;
using Barohaka.Tests.Fixtures;

namespace Barohaka.GameTests;

/// <summary>
/// Loads the game's assemblies from .gameref (the copy the mod compiles against) and the built mod from build/, in their
/// own context, as the game's plugin loader would (what those load in turn comes from the game folder); the framework comes from the test runtime, as it does in the game.
/// </summary>
public sealed class GameContext : AssemblyLoadContext
{
    private readonly string? primary;

    /// <summary>A context of its own; <paramref name="primary"/>, when given, is searched first (a game of another shape).</summary>
    public GameContext(string name, string? primary = null) : base(name, isCollectible: false) => this.primary = primary;

    /// <summary>The client's world: Barotrauma.dll and the client build.</summary>
    public static GameContext Instance { get; } = new("client");

    /// <summary>The server's world, apart, as on a dedicated server: DedicatedServer.dll and the server build.</summary>
    public static GameContext ServerSide { get; } = new("server");

    public static Assembly Client => Instance.Load("Barohaka.Client.dll");

    public static Assembly Server => ServerSide.Load("Barohaka.Server.dll");

    public Assembly Load(string fileName)
    {
        string path = Locate(fileName) ?? throw new FileNotFoundException(fileName);
        return Assemblies.FirstOrDefault(a => a.Location == path) ?? LoadFromAssemblyPath(path);
    }

    protected override Assembly? Load(AssemblyName name)
    {
        string? path = Locate(name.Name + ".dll");
        return path is null || IsFramework(name.Name!) ? null : Assemblies.FirstOrDefault(a => a.Location == path) ?? LoadFromAssemblyPath(path);
    }

    /// <summary>The game folder, for what the referenced assemblies themselves load (Harmony's MonoMod).</summary>
    private static string Game => Path.GetFullPath(Path.Combine(Repo.Root, "..", ".."));

    private string? Locate(string fileName) =>
        new[] { primary, Repo.Path("build", "Client"), Repo.Path("build", "Server"), Repo.Path(".gameref"), Game }
            .OfType<string>()
            .Select(folder => Path.Combine(folder, fileName))
            .FirstOrDefault(File.Exists);

    private static bool IsFramework(string name) =>
        name.StartsWith("System.", StringComparison.Ordinal) && name != "System.Collections.Immutable"
        || name is "System" or "mscorlib" or "netstandard" or "Microsoft.CSharp" or "Microsoft.Win32.Primitives";
}
