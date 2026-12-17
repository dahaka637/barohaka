using System.IO.Compression;
using System.Xml.Linq;
using Barohaka.Packager;
using Barohaka.Tests.Fixtures;
using Barohaka.Tests.Runner;
using Mono.Cecil;

namespace Barohaka.GameTests;

/// <summary>The mod-list package, written from the real build and content into a throwaway game folder (never the real LocalMods).</summary>
public static class PackageTests
{
    /// <summary>A game folder with LocalMods/Barohaka holding the build, the game's assemblies, the content and the licence.</summary>
    private sealed class FakeGame : IDisposable
    {
        public readonly string Root = Path.Combine(Path.GetTempPath(), "barohaka-package-" + Guid.NewGuid().ToString("N"));
        public readonly StringWriter Output = new();
        public string? Running;

        public FakeGame()
        {
            Copy(Repo.Path("build", "Client"), Path.Combine(Repository, "build", "Client"));
            Copy(Repo.Path("build", "Server"), Path.Combine(Repository, "build", "Server"));
            Copy(Repo.Path(".gameref"), Path.Combine(Repository, ".gameref"));
            Copy(Repo.Path("content"), Path.Combine(Repository, "content"));
            File.Copy(Repo.Path("LICENSE"), Path.Combine(Repository, "LICENSE"));
            Commands = new Commands(Repository, Output, () => Running);
        }

        public string Repository => Path.Combine(Root, "LocalMods", "Barohaka");

        public Commands Commands { get; }

        public void Dispose() => Directory.Delete(Root, recursive: true);

        private static void Copy(string from, string to)
        {
            foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(to, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
        }
    }

    [Test]
    public static void Package_IsAModListPackageForLinuxWindowsAndServers()
    {
        using var game = new FakeGame();
        Check.Equal(0, game.Commands.Package("9.9.9"), game.Output.ToString());
        string mod = game.Commands.PackageFolder;
        Check.Equal(Files.Hash(Repo.Path("build", "Client", "Barohaka.Client.dll")), Files.Hash(Path.Combine(mod, "bin", "Client", "Linux", "Barohaka.Client.dll")));
        using (AssemblyDefinition windows = AssemblyDefinition.ReadAssembly(Path.Combine(mod, "bin", "Client", "Windows", "Barohaka.Client.dll")))
        {
            // Until the client draws, it references no MonoGame and both platforms take the same assembly.
            Check.False(windows.MainModule.AssemblyReferences.Any(r => r.Name == ModPackage.LinuxMonoGame), "no Linux MonoGame on Windows");
            Check.True(windows.MainModule.AssemblyReferences.Any(r => r.Name == "Barotrauma"), "the other references stay");
        }

        XElement filelist = XDocument.Load(Path.Combine(mod, "filelist.xml")).Root!;
        Check.Equal("9.9.9", filelist.Attribute("modversion")?.Value);
        Check.Equal(File.ReadAllText(Repo.Path(".gameref", "version.txt")).Trim(), filelist.Attribute("gameversion")?.Value);
        Check.True(filelist.Attribute("steamworkshopid") is null, "no Workshop item in a new game folder");
        string[] content = filelist.Elements().Where(e => e.Name != "PluginInfo").Select(e => $"{e.Name.LocalName} {e.Attribute("file")?.Value}").ToArray();
        Check.Equal("Item %ModDir%/visor/barohaka.xml|Afflictions %ModDir%/visor/afflictions.xml|DisembarkPerk %ModDir%/visor/perks.xml",
            string.Join("|", content.Take(3)));
        Check.Equal(13, content.Count(c => c.StartsWith("Text %ModDir%/texts/", StringComparison.Ordinal)), string.Join("|", content));
        Check.Equal(16, content.Length, string.Join("|", content));
        foreach (string entry in content.Append("PluginInfo %ModDir%/plugin.xml"))
        {
            string path = entry[(entry.IndexOf(' ') + 1)..].Replace("%ModDir%/", "", StringComparison.Ordinal);
            Check.True(File.Exists(Path.Combine(mod, path)), $"{path} is in the package");
        }
        Check.True(Directory.GetFiles(Path.Combine(mod, "sounds"), "*.ogg").Length > 0, "the sounds travel as files");

        XElement plugin = XDocument.Load(Path.Combine(mod, "plugin.xml")).Root!;
        Check.Equal("Linux Client|Windows Client|Any Server", string.Join("|", plugin.Elements("MainAssemblyInfo")
            .Select(e => $"{e.Attribute("Platforms")?.Value ?? "Any"} {e.Attribute("Targets")?.Value}")));
        Check.True(File.Exists(Path.Combine(mod, "LICENSE")));
        using ZipArchive zip = ZipFile.OpenRead(Path.Combine(game.Repository, "build", "release", "Barohaka-9.9.9.zip"));
        Check.True(zip.GetEntry("Barohaka/filelist.xml") is not null && zip.GetEntry("Barohaka/bin/Client/Windows/Barohaka.Client.dll") is not null);
    }

    [Test]
    public static void Install_WaitsForAClosedGame_AndKeepsTheWorkshopId()
    {
        using var game = new FakeGame();
        Check.Equal(0, game.Commands.Package("1.0.0"), game.Output.ToString());
        game.Running = "DedicatedServer";
        Check.Equal(1, game.Commands.Install(), "refused while the server runs");
        Check.False(Directory.Exists(game.Commands.Installed));
        game.Running = null;
        Check.Equal(0, game.Commands.Install(), game.Output.ToString());

        // The in-game publisher writes the item's id into the installed copy; the next package keeps it.
        string filelist = Path.Combine(game.Commands.Installed, "filelist.xml");
        XDocument published = XDocument.Load(filelist);
        published.Root!.SetAttributeValue("steamworkshopid", "123456");
        published.Save(filelist);
        Check.Equal(0, game.Commands.Package("1.0.1"), game.Output.ToString());
        Check.Equal(0, game.Commands.Install(), game.Output.ToString());
        XElement root = XDocument.Load(filelist).Root!;
        Check.Equal("123456", root.Attribute("steamworkshopid")?.Value);
        Check.Equal("1.0.1", root.Attribute("modversion")?.Value);
    }

    [Test]
    public static void Verify_RefusesTheReferencesOfAnotherGame()
    {
        using var game = new FakeGame();
        foreach (string name in new[] { "Barotrauma.dll", "DedicatedServer.dll" })
        {
            File.Copy(Repo.Path(".gameref", name), Path.Combine(game.Root, name));
        }
        Check.Equal(0, game.Commands.Verify(), game.Output.ToString());
        File.AppendAllText(Path.Combine(game.Root, "DedicatedServer.dll"), "updated");
        Check.Equal(1, game.Commands.Verify(), "the game was updated after ./barohaka refs");
        Check.True(game.Output.ToString().Contains("./barohaka refs"), game.Output.ToString());
    }

    [Test]
    public static void Package_NeverTouchesTheInstalledCopy()
    {
        using var game = new FakeGame();
        Directory.CreateDirectory(game.Commands.Installed);
        File.WriteAllText(Path.Combine(game.Commands.Installed, "filelist.xml"), "<contentpackage name=\"Barohaka\" modversion=\"2.0.1\" />");
        Check.Equal(0, game.Commands.Package("3.0.0"), game.Output.ToString());
        Check.True(File.ReadAllText(Path.Combine(game.Commands.Installed, "filelist.xml")).Contains("2.0.1"), "only install copies");
    }
}
