using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml.Linq;
using Mono.Cecil;

namespace Barohaka.Packager;

/// <summary>
/// Barohaka as a mod for the game's mod list (docs/adr/0013-mod-list-package.md): a content package whose plugin the
/// game's own loader starts, with no change to the game's files, and which carries the Barohaka headset (docs/adr/0014).
/// The client is built against the Linux game; the Windows
/// game ships the same MonoGame under another assembly name, so the Windows copy of the client is the same assembly with
/// that one reference renamed, and the plugin file tells the game which copy is whose.
/// </summary>
public static class ModPackage
{
    /// <summary>The package's name in the mod list and on the Workshop.</summary>
    public const string Name = "Barohaka";

    /// <summary>The folder in &lt;game&gt;/LocalMods the in-game Workshop publisher uploads from.</summary>
    public const string LocalFolder = "BarohakaMod";

    public const string LinuxMonoGame = "MonoGame.Framework.Linux.NetStandard";
    public const string WindowsMonoGame = "MonoGame.Framework.Windows.NetStandard";

    /// <summary>
    /// Writes the package into <paramref name="folder"/> (replaced) from the assemblies in <paramref name="build"/>
    /// (Client/, Server/), with <paramref name="license"/> and the mod's content in <paramref name="content"/>: visor/ (the
    /// headset's item, its enhanced vision buff and the disembark perk, docs/adr/0014, 0016, 0017), texts/ (every text,
    /// in the game's own text packs, docs/adr/0021) and sounds/. Keeps <paramref name="workshopId"/> so the publisher
    /// updates the existing Workshop item. <paramref name="gameFolders"/> hold the game's assemblies the client references.
    /// </summary>
    public static void Write(string build, string folder, string version, string gameVersion, string license, string content, string? workshopId,
        IReadOnlyList<string> gameFolders)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
        // A client for each platform, and the server part, one assembly for every platform (the server has no MonoGame).
        string client = Path.Combine(build, "Client", "Barohaka.Client.dll");
        Copy(client, Path.Combine(folder, "bin", "Client", "Linux", "Barohaka.Client.dll"));
        Retarget(client, Path.Combine(folder, "bin", "Client", "Windows", "Barohaka.Client.dll"), LinuxMonoGame, WindowsMonoGame, gameFolders);
        Copy(Path.Combine(build, "Server", "Barohaka.Server.dll"), Path.Combine(folder, "bin", "Server", "Barohaka.Server.dll"));
        File.Copy(license, Path.Combine(folder, "LICENSE"));
        foreach (string part in Parts)
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(content, part), "*", SearchOption.AllDirectories))
            {
                Copy(file, Path.Combine(folder, part, Path.GetRelativePath(Path.Combine(content, part), file)));
            }
        }

        var package = new XElement("contentpackage",
            new XAttribute("name", Name),
            workshopId is null ? null : new XAttribute("steamworkshopid", workshopId),
            new XAttribute("modversion", version),
            new XAttribute("corepackage", "false"),
            new XAttribute("gameversion", gameVersion),
            new XElement("Item", new XAttribute("file", "%ModDir%/visor/barohaka.xml")),
            new XElement("Afflictions", new XAttribute("file", "%ModDir%/visor/afflictions.xml")),
            new XElement("DisembarkPerk", new XAttribute("file", "%ModDir%/visor/perks.xml")),
            Directory.EnumerateFiles(Path.Combine(content, "texts"), "*.xml").Order(StringComparer.Ordinal)
                .Select(text => new XElement("Text", new XAttribute("file", "%ModDir%/texts/" + Path.GetFileName(text)))),
            new XElement("PluginInfo", new XAttribute("file", "%ModDir%/plugin.xml")));
        Save(package, Path.Combine(folder, "filelist.xml"));

        // A client and a server part: the game syncs the plugin in multiplayer, as it does the package for the headset item,
        // so a server with the mod runs its part and every player the same build. No Platforms: loads everywhere.
        var plugin = new XElement("PluginInfos",
            MainAssembly("bin/Client/Linux/Barohaka.Client.dll", "Linux", "Client"),
            MainAssembly("bin/Client/Windows/Barohaka.Client.dll", "Windows", "Client"),
            MainAssembly("bin/Server/Barohaka.Server.dll", null, "Server"));
        Save(plugin, Path.Combine(folder, "plugin.xml"));
    }

    /// <summary>The folders of content/ the package carries as they are.</summary>
    public static readonly string[] Parts = ["visor", "texts", "sounds"];

    /// <summary>The Workshop item id a package folder's filelist.xml carries (the publisher writes it there), or null.</summary>
    public static string? WorkshopIdOf(string folder)
    {
        string filelist = Path.Combine(folder, "filelist.xml");
        return File.Exists(filelist) ? XDocument.Load(filelist).Root?.Attribute("steamworkshopid")?.Value : null;
    }

    /// <summary>Zips <paramref name="folder"/> as &lt;Name&gt;/... into <paramref name="zip"/> (replaced).</summary>
    public static void Zip(string folder, string zip)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(zip)!);
        File.Delete(zip);
        using ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create);
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string entry = Name + "/" + Path.GetRelativePath(folder, file).Replace('\\', '/');
            archive.CreateEntryFromFile(file, entry, CompressionLevel.Optimal);
        }
    }

    /// <summary>
    /// Copies <paramref name="assembly"/> with its reference to <paramref name="from"/> renamed to <paramref name="to"/> (as it is, when it has none).
    /// Writing resolves the references in <paramref name="folders"/>; <paramref name="to"/> is not there (it is the other
    /// platform's), so it is resolved as <paramref name="from"/>, the same library.
    /// </summary>
    public static void Retarget(string assembly, string destination, string from, string to, IReadOnlyList<string> folders)
    {
        using var resolver = new Renamed(from, to);
        foreach (string folder in folders.Append(Path.GetDirectoryName(assembly)!))
        {
            resolver.AddSearchDirectory(folder);
        }
        using AssemblyDefinition definition = AssemblyDefinition.ReadAssembly(assembly, new ReaderParameters { AssemblyResolver = resolver });
        AssemblyNameReference? reference = definition.MainModule.AssemblyReferences.SingleOrDefault(r => r.Name == from);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        if (reference is null)
        {
            // Nothing of MonoGame used: the same assembly serves both platforms.
            File.Copy(assembly, destination, overwrite: true);
            return;
        }
        reference.Name = to;
        // Any version the game ships binds (both are 3.7 today), and neither is signed.
        reference.Version = new Version(0, 0, 0, 0);
        reference.PublicKeyToken = [];
        definition.Write(destination);
    }

    /// <summary>The assembly references of <paramref name="assembly"/>, by name.</summary>
    public static IReadOnlyList<string> References(string assembly)
    {
        using AssemblyDefinition definition = AssemblyDefinition.ReadAssembly(assembly);
        return definition.MainModule.AssemblyReferences.Select(r => r.Name).ToList();
    }

    public static string Sha256(string file)
    {
        using FileStream stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    /// <summary>Resolves the renamed reference as the library it was renamed from.</summary>
    private sealed class Renamed(string from, string to) : DefaultAssemblyResolver
    {
        public override AssemblyDefinition Resolve(AssemblyNameReference name) =>
            base.Resolve(name.Name == to ? new AssemblyNameReference(from, name.Version) : name);
    }

    private static XElement MainAssembly(string path, string? platforms, string targets) =>
        new("MainAssemblyInfo",
            new XAttribute("AssemblyPath", "%ModDir%/" + path),
            platforms is null ? null : new XAttribute("Platforms", platforms),
            new XAttribute("Targets", targets));

    private static void Copy(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(source, destination);
    }

    private static void Save(XElement root, string path) =>
        new XDocument(new XDeclaration("1.0", "utf-8", null), root).Save(path);
}
