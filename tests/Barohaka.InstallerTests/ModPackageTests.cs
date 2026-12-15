using System.IO.Compression;
using System.Xml.Linq;
using Barohaka.Installer;
using Barohaka.Tests.Runner;
using Mono.Cecil;

namespace Barohaka.InstallerTests;

public static class ModPackageTests
{
    private static void Ok(int code, FakeGame game, string step) => Check.Equal(0, code, $"{step}: {game.Output}");

    [Test]
    public static void Package_IsAModListPackageForLinuxWindowsAndServers()
    {
        using var game = new FakeGame();
        Ok(game.Operations.Baseline(), game, "baseline");
        string client = game.WriteBuiltClient();
        Ok(game.Operations.Package("9.9.9"), game, "package");
        string mod = game.Game(Path.Combine("LocalMods", ModPackage.LocalFolder));

        // Linux: the build itself. Windows: the same assembly with MonoGame renamed, any version.
        Check.Equal(Files.Hash(client), Files.Hash(Path.Combine(mod, "bin", "Client", "Linux", "Barohaka.Client.dll")));
        using (AssemblyDefinition windows = AssemblyDefinition.ReadAssembly(Path.Combine(mod, "bin", "Client", "Windows", "Barohaka.Client.dll")))
        {
            Check.Equal("Barohaka.Client", windows.Name.Name);
            AssemblyNameReference monoGame = windows.MainModule.AssemblyReferences.Single(r => r.Name.StartsWith("MonoGame", StringComparison.Ordinal));
            Check.Equal(ModPackage.WindowsMonoGame, monoGame.Name);
            Check.Equal(new Version(0, 0, 0, 0), monoGame.Version);
            Check.True(windows.MainModule.AssemblyReferences.Any(r => r.Name == "Barotrauma"), "the other references stay");
        }

        XElement filelist = XDocument.Load(Path.Combine(mod, "filelist.xml")).Root!;
        Check.Equal("Barohaka", filelist.Attribute("name")?.Value);
        Check.Equal("9.9.9", filelist.Attribute("modversion")?.Value);
        Check.Equal("1.15.38.1", filelist.Attribute("gameversion")?.Value);
        Check.Equal("%ModDir%/plugin.xml", filelist.Element("PluginInfo")?.Attribute("file")?.Value);
        Check.True(filelist.Attribute("steamworkshopid") is null, "no Workshop item yet");

        XElement plugin = XDocument.Load(Path.Combine(mod, "plugin.xml")).Root!;
        Check.Equal("true", plugin.Attribute("notSyncedInMultiplayer")?.Value);
        string[] assemblies = plugin.Elements("MainAssemblyInfo")
            .Select(e => $"{e.Attribute("Platforms")?.Value ?? "Any"} {e.Attribute("Targets")?.Value}")
            .ToArray();
        Check.Equal("Linux Client|Windows Client|Any Server", string.Join("|", assemblies));
        foreach (XElement assembly in plugin.Elements("MainAssemblyInfo"))
        {
            string path = assembly.Attribute("AssemblyPath")!.Value.Replace("%ModDir%/", "", StringComparison.Ordinal);
            Check.True(File.Exists(Path.Combine(mod, path)), $"{path} is in the package");
        }
        Check.True(File.Exists(Path.Combine(mod, "LICENSE")));

        using (ZipArchive zip = ZipFile.OpenRead(Path.Combine(game.Repository, "build", "release", "Barohaka-9.9.9.zip")))
        {
            Check.True(zip.GetEntry("Barohaka/filelist.xml") is not null && zip.GetEntry("Barohaka/bin/Client/Windows/Barohaka.Client.dll") is not null,
                "the zip holds the package under one folder");
        }
    }

    [Test]
    public static void Package_KeepsTheWorkshopIdAndWaitsForAClosedGame()
    {
        using var game = new FakeGame();
        Ok(game.Operations.Baseline(), game, "baseline");
        game.WriteBuiltClient();
        Ok(game.Operations.Package("1.0.0"), game, "package");
        string filelist = game.Game(Path.Combine("LocalMods", ModPackage.LocalFolder, "filelist.xml"));

        // The in-game publisher writes the item's id into the local copy; the next package keeps it.
        XDocument published = XDocument.Load(filelist);
        published.Root!.SetAttributeValue("steamworkshopid", "123456");
        published.Save(filelist);
        Ok(game.Operations.Package("1.0.1"), game, "package again");
        XElement root = XDocument.Load(filelist).Root!;
        Check.Equal("123456", root.Attribute("steamworkshopid")?.Value);
        Check.Equal("1.0.1", root.Attribute("modversion")?.Value);

        game.Running = "Barotrauma";
        Ok(game.Operations.Package("1.0.2"), game, "package with the game open");
        Check.Equal("1.0.1", XDocument.Load(filelist).Root!.Attribute("modversion")?.Value, "the local copy waits for a closed game");
        Check.True(File.Exists(Path.Combine(game.Repository, "build", "release", "Barohaka-1.0.2.zip")), "the release zip is made anyway");
    }
}
