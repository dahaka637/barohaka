using System.Diagnostics;

namespace Barohaka.Packager;

/// <summary>
/// The packager's commands. <c>runningGame</c> names a running game or server process, or null; tests pass their own so
/// a real game being open does not fail them.
/// </summary>
public sealed class Commands(string repository, TextWriter output, Func<string?>? runningGame = null)
{
    /// <summary>The game's assemblies the mod references, copied by <see cref="Refs"/> (MonoGame by its Linux name).</summary>
    public static readonly string[] GameAssemblies =
    [
        "Barotrauma.dll", "DedicatedServer.dll", "BarotraumaCore.dll", "XNATypes.dll", "Farseer.NetStandard.dll",
        "Lidgren.NetStandard.dll", "0Harmony.dll", "System.Collections.Immutable.dll", "MonoGame.Framework.Linux.NetStandard.dll",
        "Mono.Cecil.dll",
    ];

    private readonly Func<string?> runningGame = runningGame ?? RunningGameProcess;

    public string Repository { get; } = Path.GetFullPath(repository);

    public string Game => Path.GetFullPath(Path.Combine(Repository, "..", ".."));

    public string GameRef => Path.Combine(Repository, ".gameref");

    public string Build => Path.Combine(Repository, "build");

    public string PackageFolder => Path.Combine(Build, "mod", ModPackage.Name);

    public string Installed => Path.Combine(Game, "LocalMods", ModPackage.LocalFolder);

    /// <summary>Copies the game's assemblies into .gameref/, with the game's version in version.txt.</summary>
    public int Refs()
    {
        foreach (string name in GameAssemblies)
        {
            string source = Path.Combine(Game, name);
            if (!File.Exists(source))
            {
                return Fail($"{source} is missing; is Barotrauma installed at {Game}?");
            }
            Files.CopyAtomically(source, Path.Combine(GameRef, name));
        }
        string version = FileVersionInfo.GetVersionInfo(Path.Combine(Game, "Barotrauma.dll")).FileVersion ?? "?";
        Files.WriteAtomically(Path.Combine(GameRef, "version.txt"), version);
        output.WriteLine($"copied {GameAssemblies.Length} game assemblies of Barotrauma {version} to {GameRef}");
        return 0;
    }

    /// <summary>The game's assemblies the mod's two sides compile against, which a game update replaces.</summary>
    public static readonly string[] Sides = ["Barotrauma.dll", "DedicatedServer.dll"];

    /// <summary>Refuses when the game's assemblies are no longer the ones in .gameref/ (the game was updated since refs).</summary>
    public int Verify()
    {
        foreach (string name in Sides)
        {
            string copy = Path.Combine(GameRef, name), game = Path.Combine(Game, name);
            if (!File.Exists(copy))
            {
                return Fail("no game assemblies; run: ./barohaka refs");
            }
            if (File.Exists(game) && Files.Hash(copy) != Files.Hash(game))
            {
                return Fail($"the game's {name} is not the one in .gameref (the game was updated?): run ./barohaka refs, then update what the update broke");
            }
        }
        return 0;
    }

    /// <summary>Writes the mod-list package into build/mod/Barohaka and its zip into build/release. Never touches the game.</summary>
    public int Package(string modVersion)
    {
        string versionFile = Path.Combine(GameRef, "version.txt");
        if (!File.Exists(versionFile))
        {
            return Fail("no game assemblies; run: ./barohaka refs");
        }
        foreach (string built in new[] { Path.Combine(Build, "Client", "Barohaka.Client.dll"), Path.Combine(Build, "Server", "Barohaka.Server.dll") })
        {
            if (!File.Exists(built))
            {
                return Fail($"{built} is missing; build first (./barohaka build)");
            }
        }
        string gameVersion = File.ReadAllText(versionFile).Trim();
        string? workshopId = ModPackage.WorkshopIdOf(Installed);
        ModPackage.Write(Build, PackageFolder, modVersion, gameVersion, Path.Combine(Repository, "LICENSE"), Path.Combine(Repository, "content"),
            workshopId, [GameRef]);
        string zip = Path.Combine(Build, "release", $"{ModPackage.Name}-{modVersion}.zip");
        ModPackage.Zip(PackageFolder, zip);
        output.WriteLine($"packaged {ModPackage.Name} {modVersion} for game {gameVersion}{(workshopId is null ? "" : $", Workshop item {workshopId}")}: {PackageFolder}");
        foreach (string file in new[] { zip }.Concat(Directory.EnumerateFiles(PackageFolder, "*.dll", SearchOption.AllDirectories).Order(StringComparer.Ordinal)))
        {
            output.WriteLine($"  sha256 {ModPackage.Sha256(file)}  {Path.GetRelativePath(Build, file)}");
        }
        return 0;
    }

    /// <summary>Copies the package into LocalMods/BarohakaMod, only while neither the game nor its server runs.</summary>
    public int Install()
    {
        if (runningGame() is { } running)
        {
            return Fail($"{running} is running: close it first; LocalMods/{ModPackage.LocalFolder} left as it was");
        }
        if (!File.Exists(Path.Combine(PackageFolder, "filelist.xml")))
        {
            return Fail("no package; run: ./barohaka package");
        }
        string staging = Installed + ".new";
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, recursive: true);
        }
        foreach (string file in Directory.EnumerateFiles(PackageFolder, "*", SearchOption.AllDirectories))
        {
            Files.CopyAtomically(file, Path.Combine(staging, Path.GetRelativePath(PackageFolder, file)));
        }
        if (Directory.Exists(Installed))
        {
            Directory.Delete(Installed, recursive: true);
        }
        Directory.Move(staging, Installed);
        output.WriteLine($"copied to {Installed} (Mods → Publish in the game uploads it to the Workshop)");
        return 0;
    }

    private int Fail(string message)
    {
        output.WriteLine($"error: {message}");
        return 1;
    }

    /// <summary>The game or its dedicated server by exact process name (as pgrep -x), or null.</summary>
    private static string? RunningGameProcess()
    {
        foreach (string candidate in new[] { "Barotrauma", "DedicatedServer" })
        {
            Process[] processes = Process.GetProcessesByName(candidate);
            foreach (Process process in processes)
            {
                process.Dispose();
            }
            if (processes.Length > 0)
            {
                return candidate;
            }
        }
        return null;
    }
}
