namespace Barohaka.Installer;

/// <summary>The pristine game files, hashed when captured.</summary>
public sealed record BaselineRecord(string GameVersion, string Source, Dictionary<string, string?> Files);

/// <summary>What <c>stage</c> produced: patched game files and mod files, hashed, and the baseline they were made from.</summary>
public sealed record StageRecord(string GameVersion, string ModVersion, Dictionary<string, string> Files, Dictionary<string, string?> Baseline);

/// <summary>What <c>install</c> put in the game folder, hashed; also kept in &lt;game&gt;/Barohaka/install.json.</summary>
public sealed record InstallRecord(string GameVersion, string ModVersion, DateTimeOffset InstalledAt, Dictionary<string, string> Files);

/// <summary>Dahaka's own install record (LocalMods/Dahaka changes/integration/installed.json).</summary>
public sealed record DahakaRecord(Dictionary<string, string?> files, Dictionary<string, string?> originals);
