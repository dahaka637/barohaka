namespace Barohaka.Installer;

/// <summary>Every path the installer touches. The repository sits in &lt;game&gt;/LocalMods/Barohaka.</summary>
public sealed class Layout
{
    /// <summary>Game files the patch changes; captured pristine in the baseline and restored by <c>restore</c>.</summary>
    public static readonly string[] PatchedGameFiles = ["Barotrauma.dll", "Barotrauma.pdb", "DedicatedServer.dll", "DedicatedServer.pdb"];

    /// <summary>Game files Barohaka never changes but Dahaka did; captured so a Dahaka install can be undone.</summary>
    public static readonly string[] DahakaTouchedGameFiles = ["Barotrauma.deps.json", "DedicatedServer.deps.json"];

    /// <summary>Files Dahaka added to the game folder.</summary>
    public static readonly string[] DahakaAddedFiles =
        ["DahakaChanges.Integrated.Client.dll", "DahakaChanges.Integrated.Server.dll", "DahakaChanges.Integrated.xml"];

    /// <summary>Assemblies of the mod, loaded from &lt;game&gt;/Barohaka by the patched loader.</summary>
    public static readonly string[] ModFiles = ["Barohaka.Client.dll", "Barohaka.Client.pdb", "Barohaka.Server.dll", "Barohaka.Server.pdb"];

    public Layout(string repository)
    {
        Repository = Path.GetFullPath(repository);
        Game = Path.GetFullPath(Path.Combine(Repository, "..", ".."));
    }

    public string Repository { get; }
    public string Game { get; }
    public string Baseline => Path.Combine(Repository, ".baseline");
    public string Stage => Path.Combine(Repository, ".stage");
    public string Backup => Path.Combine(Repository, ".backup");
    public string Build => Path.Combine(Repository, "build");
    public string GameModFolder => Path.Combine(Game, "Barohaka");
    public string InstallRecord => Path.Combine(GameModFolder, "install.json");

    /// <summary>
    /// The mod's folder under its former, misspelt name (Baroraka, up to 0.4.56): an install made then is recognised by
    /// its own record and replaced by the next install, or undone by restore.
    /// </summary>
    public string FormerModFolder => Path.Combine(Game, "Baroraka");

    public string FormerInstallRecord => Path.Combine(FormerModFolder, "install.json");
    public string DahakaRecord => Path.Combine(Game, "LocalMods", "Dahaka changes", "integration", "installed.json");
    public string DahakaBackup => Path.Combine(Game, "LocalMods", "Dahaka changes", "integration", "backup");

    public string GameFile(string name) => Path.Combine(Game, name);
}
