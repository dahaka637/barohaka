using System.Reflection;
using System.Runtime.Loader;
using Barohaka.Tests.Fixtures;

namespace Barohaka.GameTests;

/// <summary>
/// Loads game assemblies into their own context: Barotrauma.dll (and DedicatedServer.dll) from a chosen folder (baseline
/// or stage), everything else from the game folder, and the built mod from build/.
/// </summary>
public sealed class GameContext : AssemblyLoadContext
{
    private readonly string primary;
    private readonly string game;

    public GameContext(string name, string primaryFolder) : base(name, isCollectible: false)
    {
        primary = primaryFolder;
        game = Path.GetFullPath(Path.Combine(Repo.Root, "..", ".."));
    }

    public static GameContext Baseline { get; } = new("baseline", Repo.Path(".baseline"));

    public Assembly Load(string fileName) => LoadFromAssemblyPath(Locate(fileName) ?? throw new FileNotFoundException(fileName));

    protected override Assembly? Load(AssemblyName name)
    {
        string? path = Locate(name.Name + ".dll");
        // Framework assemblies come from the test runtime, like the game's own .NET does at run time.
        return path is null || IsFramework(name.Name!) ? null : LoadFromAssemblyPath(path);
    }

    private string? Locate(string fileName)
    {
        foreach (string folder in new[] { primary, Repo.Path("build", "Client"), Repo.Path("build", "Server"), game })
        {
            string candidate = Path.Combine(folder, fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }
        return null;
    }

    private static bool IsFramework(string name) =>
        name.StartsWith("System.", StringComparison.Ordinal) && name != "System.Collections.Immutable"
        || name is "System" or "mscorlib" or "netstandard" or "Microsoft.CSharp" or "Microsoft.Win32.Primitives";
}
