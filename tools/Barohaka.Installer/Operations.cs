using System.Diagnostics;

namespace Barohaka.Installer;

/// <summary>What the game folder holds right now.</summary>
public enum GameState
{
    /// <summary>Unmodified game assemblies.</summary>
    Pristine,

    /// <summary>The legacy Dahaka Changes integration, matching its own record.</summary>
    Dahaka,

    /// <summary>Barohaka, matching its install record.</summary>
    Barohaka,

    /// <summary>Barohaka was installed but files changed since (manual edits, a partial update): left alone.</summary>
    BarohakaChanged,

    /// <summary>Barohaka's record remains but the game assemblies are unpatched again (Steam update or verification).</summary>
    Superseded,

    /// <summary>The mod under its former name (Baroraka, up to 0.4.56), matching that install's own record.</summary>
    FormerName,

    /// <summary>Patched by something unknown, or a mix that matches no record.</summary>
    Unknown,
}

/// <summary>
/// The installer's commands. Each one checks before it writes and never leaves the game half changed.
/// <c>runningGame</c> names a running game process, or null; tests on a fake game pass their own so a real game being
/// open does not fail them.
/// </summary>
public sealed class Operations(Layout layout, TextWriter output, Func<string?>? runningGame = null)
{
    private readonly Func<string?> runningGame = runningGame ?? RunningGameProcess;

    public GameState Detect(out string detail)
    {
        InstallRecord? installed = Files.ReadJson<InstallRecord>(layout.InstallRecord);
        if (installed is not null && !Patcher.IsPatched(layout.GameFile("Barotrauma.dll"), out _) && !Patcher.IsPatched(layout.GameFile("DedicatedServer.dll"), out _))
        {
            detail = $"Barohaka {installed.ModVersion} was replaced by unmodified game files {Patcher.VersionOf(layout.GameFile("Barotrauma.dll"))} (Steam update?)";
            return GameState.Superseded;
        }
        if (installed is not null)
        {
            string[] changed = installed.Files.Where(f => Files.Hash(layout.GameFile(f.Key)) != f.Value).Select(f => f.Key).ToArray();
            detail = changed.Length == 0
                ? $"Barohaka {installed.ModVersion} for game {installed.GameVersion}"
                : $"Barohaka {installed.ModVersion}, changed since install: {string.Join(", ", changed)}";
            return changed.Length == 0 ? GameState.Barohaka : GameState.BarohakaChanged;
        }
        InstallRecord? former = Files.ReadJson<InstallRecord>(layout.FormerInstallRecord);
        if (former is not null)
        {
            if (!Patcher.IsPatched(layout.GameFile("Barotrauma.dll"), out _) && !Patcher.IsPatched(layout.GameFile("DedicatedServer.dll"), out _))
            {
                detail = $"Baroraka (former name) {former.ModVersion} was replaced by unmodified game files {Patcher.VersionOf(layout.GameFile("Barotrauma.dll"))} (Steam update?)";
                return GameState.Superseded;
            }
            string[] changed = former.Files.Where(f => Files.Hash(layout.GameFile(f.Key)) != f.Value).Select(f => f.Key).ToArray();
            detail = changed.Length == 0
                ? $"Baroraka {former.ModVersion} for game {former.GameVersion} (Barohaka's former name)"
                : $"Baroraka (former name) {former.ModVersion}, changed since install: {string.Join(", ", changed)}";
            return changed.Length == 0 ? GameState.FormerName : GameState.Unknown;
        }
        DahakaRecord? dahaka = Files.ReadJson<DahakaRecord>(layout.DahakaRecord);
        if (dahaka is not null && dahaka.files.All(f => Files.Hash(layout.GameFile(f.Key)) == f.Value))
        {
            detail = "Dahaka Changes integration (legacy)";
            return GameState.Dahaka;
        }
        bool clientPatched = Patcher.IsPatched(layout.GameFile("Barotrauma.dll"), out string? clientBy);
        bool serverPatched = Patcher.IsPatched(layout.GameFile("DedicatedServer.dll"), out string? serverBy);
        if (!clientPatched && !serverPatched)
        {
            detail = $"unmodified game {Patcher.VersionOf(layout.GameFile("Barotrauma.dll"))}";
            return GameState.Pristine;
        }
        detail = $"patched by {clientBy ?? serverBy} without a matching record";
        return GameState.Unknown;
    }

    public int Status()
    {
        GameState state = Detect(out string detail);
        output.WriteLine($"game folder: {layout.Game}");
        output.WriteLine($"state:       {state} — {detail}");
        BaselineRecord? baseline = Files.ReadJson<BaselineRecord>(Path.Combine(layout.Baseline, "baseline.json"));
        output.WriteLine(baseline is null ? "baseline:    none (run: barohaka baseline)" : $"baseline:    game {baseline.GameVersion}, from {baseline.Source}");
        StageRecord? stage = Files.ReadJson<StageRecord>(Path.Combine(layout.Stage, "stage.json"));
        output.WriteLine(stage is null ? "stage:       none" : $"stage:       Barohaka {stage.ModVersion} for game {stage.GameVersion}");
        return 0;
    }

    /// <summary>Captures the pristine game files, from the game itself or from Dahaka's verified backup.</summary>
    public int Baseline()
    {
        GameState state = Detect(out string detail);
        var files = new Dictionary<string, string?>();
        string source;
        string staging = layout.Baseline + ".new";
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, recursive: true);
        }
        Directory.CreateDirectory(staging);
        switch (state)
        {
            case GameState.Pristine or GameState.Superseded:
                source = "game folder";
                foreach (string name in Layout.PatchedGameFiles.Concat(Layout.DahakaTouchedGameFiles))
                {
                    CopyIfPresent(layout.GameFile(name), Path.Combine(staging, name), files, name);
                }
                break;
            case GameState.Dahaka:
                source = "Dahaka Changes backup (verified against its record)";
                DahakaRecord dahaka = Files.ReadJson<DahakaRecord>(layout.DahakaRecord)!;
                foreach (string name in new[] { "Barotrauma.dll", "DedicatedServer.dll" }.Concat(Layout.DahakaTouchedGameFiles))
                {
                    string backup = Path.Combine(layout.DahakaBackup, name);
                    if (Files.Hash(backup) != dahaka.originals[name])
                    {
                        return Fail($"Dahaka's backup of {name} does not match its recorded original; nothing captured");
                    }
                    CopyIfPresent(backup, Path.Combine(staging, name), files, name);
                }
                // Dahaka never touched the symbol files; the game's are pristine.
                foreach (string name in new[] { "Barotrauma.pdb", "DedicatedServer.pdb" })
                {
                    CopyIfPresent(layout.GameFile(name), Path.Combine(staging, name), files, name);
                }
                break;
            case GameState.Barohaka or GameState.FormerName when File.Exists(Path.Combine(layout.Baseline, "baseline.json")):
                Directory.Delete(staging, recursive: true);
                output.WriteLine("Barohaka is installed and the baseline already exists; nothing to capture.");
                return 0;
            default:
                Directory.Delete(staging, recursive: true);
                return Fail($"cannot capture a pristine baseline from this state ({state}: {detail}). " +
                    "If Steam updated the game, verify the game files in Steam first, then run baseline again.");
        }
        foreach (string dll in new[] { "Barotrauma.dll", "DedicatedServer.dll" })
        {
            if (Patcher.IsPatched(Path.Combine(staging, dll), out string? by))
            {
                Directory.Delete(staging, recursive: true);
                return Fail($"{dll} from {source} is patched by {by}; not a baseline");
            }
        }
        string version = Patcher.VersionOf(Path.Combine(staging, "Barotrauma.dll"));
        Files.WriteJson(Path.Combine(staging, "baseline.json"), new BaselineRecord(version, source, files));
        if (Directory.Exists(layout.Baseline))
        {
            Directory.Delete(layout.Baseline, recursive: true);
        }
        Directory.Move(staging, layout.Baseline);
        if (state == GameState.Superseded)
        {
            ArchiveInstallRecord();
        }
        output.WriteLine($"baseline captured: game {version}, from {source}");
        return 0;
    }

    /// <summary>Patches the baseline and gathers the built mod into the stage. Never touches the game folder.</summary>
    public int Stage(string modVersion)
    {
        BaselineRecord? baseline = Files.ReadJson<BaselineRecord>(Path.Combine(layout.Baseline, "baseline.json"));
        if (baseline is null)
        {
            return Fail("no baseline; run: barohaka baseline");
        }
        foreach (var (name, hash) in baseline.Files)
        {
            if (Files.Hash(Path.Combine(layout.Baseline, name)) != hash)
            {
                return Fail($"baseline file {name} changed since it was captured");
            }
        }
        string staging = layout.Stage + ".new";
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, recursive: true);
        }
        Patcher.Patch(Path.Combine(layout.Baseline, "Barotrauma.dll"), Path.Combine(staging, "Barotrauma.dll"), Patcher.Side.Client, layout.Game);
        Patcher.Patch(Path.Combine(layout.Baseline, "DedicatedServer.dll"), Path.Combine(staging, "DedicatedServer.dll"), Patcher.Side.Server, layout.Game);
        foreach (string name in Layout.ModFiles)
        {
            string side = name.StartsWith("Barohaka.Client", StringComparison.Ordinal) ? "Client" : "Server";
            string built = Path.Combine(layout.Build, side, name);
            if (!File.Exists(built))
            {
                Directory.Delete(staging, recursive: true);
                return Fail($"{built} is missing; build first (barohaka build)");
            }
            Files.CopyAtomically(built, Path.Combine(staging, "Barohaka", name));
        }
        var hashes = Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(staging, path), path => Files.Hash(path)!);
        Files.WriteJson(Path.Combine(staging, "stage.json"), new StageRecord(baseline.GameVersion, modVersion, hashes, baseline.Files));
        if (Directory.Exists(layout.Stage))
        {
            Directory.Delete(layout.Stage, recursive: true);
        }
        Directory.Move(staging, layout.Stage);
        output.WriteLine($"staged Barohaka {modVersion} for game {baseline.GameVersion}: {hashes.Count} files");
        return 0;
    }

    /// <summary>
    /// Writes the mod-list package (<see cref="ModPackage"/>) from the build into build/mod and zips it into build/release,
    /// then copies it to &lt;game&gt;/LocalMods/BarohakaMod for the in-game Workshop publisher (only with the game closed),
    /// keeping the Workshop id the publisher wrote there.
    /// </summary>
    public int Package(string modVersion)
    {
        BaselineRecord? baseline = Files.ReadJson<BaselineRecord>(Path.Combine(layout.Baseline, "baseline.json"));
        if (baseline is null)
        {
            return Fail("no baseline; run: barohaka baseline");
        }
        // Both parts of the mod: the client and the server part (docs/adr/0016), of the public edition alike.
        foreach (string built in new[] { Path.Combine(layout.Build, "Client", "Barohaka.Client.dll"), Path.Combine(layout.Build, "Server", "Barohaka.Server.dll") })
        {
            if (!File.Exists(built))
            {
                return Fail($"{built} is missing; build first (barohaka build Public)");
            }
            if (!ModPackage.IsEdition(built, "Public"))
            {
                return Fail($"{built} is the {ModPackage.EditionOf(built)?.ToLowerInvariant() ?? "unmarked"} edition; the mod is the public edition " +
                    "(docs/adr/0015): run barohaka package, which builds it");
            }
        }
        string local = Path.Combine(layout.Game, "LocalMods", ModPackage.LocalFolder);
        string? workshopId = ModPackage.WorkshopIdOf(local);
        string package = Path.Combine(layout.Build, "mod", ModPackage.Name);
        ModPackage.Write(layout.Build, package, modVersion, baseline.GameVersion, Path.Combine(layout.Repository, "LICENSE"),
            Path.Combine(layout.Repository, "content", "visor"), workshopId,
            [layout.Baseline, layout.Game]);
        string zip = Path.Combine(layout.Build, "release", $"{ModPackage.Name}-{modVersion}.zip");
        ModPackage.Zip(package, zip);

        string windows = Path.Combine(package, "bin", "Client", "Windows", "Barohaka.Client.dll");
        output.WriteLine($"packaged {ModPackage.Name} {modVersion} for game {baseline.GameVersion}{(workshopId is null ? "" : $", Workshop item {workshopId}")}: {package}");
        output.WriteLine($"  Windows client references: {string.Join(", ", ModPackage.References(windows).Where(r => r.StartsWith("MonoGame", StringComparison.Ordinal)))}");
        foreach (string file in new[] { zip }.Concat(Directory.EnumerateFiles(package, "*.dll", SearchOption.AllDirectories).Order(StringComparer.Ordinal)))
        {
            output.WriteLine($"  sha256 {ModPackage.Sha256(file)}  {Path.GetRelativePath(layout.Build, file)}");
        }

        if (runningGame() is { } running)
        {
            output.WriteLine($"{running} is running: LocalMods/{ModPackage.LocalFolder} left as it was");
            return 0;
        }
        string staging = local + ".new";
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, recursive: true);
        }
        foreach (string file in Directory.EnumerateFiles(package, "*", SearchOption.AllDirectories))
        {
            Files.CopyAtomically(file, Path.Combine(staging, Path.GetRelativePath(package, file)));
        }
        if (Directory.Exists(local))
        {
            Directory.Delete(local, recursive: true);
        }
        Directory.Move(staging, local);
        output.WriteLine($"copied to {local} (Mods → Publish in the game uploads it to the Workshop)");
        return 0;
    }

    /// <summary>Installs or updates the staged build. Replaces the legacy Dahaka integration when it is present.</summary>
    public int Install()
    {
        if (runningGame() is { } running)
        {
            return Fail($"{running} is running; close the game and any dedicated server first");
        }
        StageRecord? stage = Files.ReadJson<StageRecord>(Path.Combine(layout.Stage, "stage.json"));
        if (stage is null)
        {
            return Fail("nothing staged; run: barohaka stage");
        }
        foreach (var (name, hash) in stage.Files)
        {
            if (Files.Hash(Path.Combine(layout.Stage, name)) != hash)
            {
                return Fail($"staged file {name} changed after staging; stage again");
            }
        }
        BaselineRecord? baseline = Files.ReadJson<BaselineRecord>(Path.Combine(layout.Baseline, "baseline.json"));
        if (baseline is null || stage.Baseline is null || !SameFiles(baseline.Files, stage.Baseline))
        {
            return Fail("the stage was made from another baseline; run: barohaka stage");
        }
        foreach (string side in new[] { "Client", "Server" })
        {
            string staged = Path.Combine(layout.Stage, "Barohaka", $"Barohaka.{side}.dll");
            if (!ModPackage.IsEdition(staged, "Special"))
            {
                return Fail($"the staged {side.ToLowerInvariant()} is the {ModPackage.EditionOf(staged)?.ToLowerInvariant() ?? "unmarked"} edition; only the " +
                    "special edition goes into the game, the public one is the mod (docs/adr/0015): run barohaka install, which builds it");
            }
        }
        GameState state = Detect(out string detail);
        if (state is GameState.BarohakaChanged or GameState.Unknown)
        {
            return Fail($"refusing to install over {state}: {detail}. Verify the game files in Steam, then baseline, stage and install.");
        }
        // The game files about to be replaced must be the ones the stage was patched from.
        string[] mismatched = state switch
        {
            GameState.Pristine or GameState.Superseded => new[] { "Barotrauma.dll", "DedicatedServer.dll" }
                .Where(name => Files.Hash(layout.GameFile(name)) != stage.Baseline[name]).ToArray(),
            GameState.Dahaka => new[] { "Barotrauma.dll", "DedicatedServer.dll" }
                .Where(name => Files.ReadJson<DahakaRecord>(layout.DahakaRecord)!.originals[name] != stage.Baseline[name]).ToArray(),
            _ => [],
        };
        if (mismatched.Length > 0)
        {
            return Fail($"{string.Join(", ", mismatched)} in the game is not the baseline the stage was made from (game updated?); run baseline and stage again");
        }
        if (state == GameState.Superseded)
        {
            ArchiveInstallRecord();
        }

        // Everything that will be overwritten or removed is copied aside first, so a failure can be undone.
        string snapshot = Path.Combine(layout.Backup, $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{state}");
        // Under the former name, its own files go too (its record lists them; the game assemblies are replaced anyway).
        string[] formerFiles = state == GameState.FormerName ? FormerModFiles() : [];
        var touched = stage.Files.Keys.Where(name => name != "stage.json")
            .Concat(Layout.DahakaTouchedGameFiles).Concat(Layout.DahakaAddedFiles).Append(Path.Combine("Barohaka", "install.json"))
            .Concat(formerFiles)
            .Distinct().ToArray();
        foreach (string name in touched)
        {
            if (File.Exists(layout.GameFile(name)))
            {
                Files.CopyAtomically(layout.GameFile(name), Path.Combine(snapshot, name));
            }
        }

        try
        {
            if (state == GameState.Dahaka)
            {
                foreach (string name in Layout.DahakaAddedFiles)
                {
                    File.Delete(layout.GameFile(name));
                }
                foreach (string name in Layout.DahakaTouchedGameFiles)
                {
                    Files.CopyAtomically(Path.Combine(layout.Baseline, name), layout.GameFile(name));
                }
            }
            var installed = new Dictionary<string, string>();
            foreach (var (name, hash) in stage.Files)
            {
                if (name == "stage.json")
                {
                    continue;
                }
                Files.CopyAtomically(Path.Combine(layout.Stage, name), layout.GameFile(name));
                installed[name] = hash;
            }
            Files.WriteJson(layout.InstallRecord, new InstallRecord(stage.GameVersion, stage.ModVersion, DateTimeOffset.UtcNow, installed));
            RemoveFormer(formerFiles);
        }
        catch (Exception e)
        {
            output.WriteLine($"install failed ({e.Message}); undoing from {snapshot}");
            Rollback(snapshot, touched);
            return 1;
        }
        output.WriteLine($"installed Barohaka {stage.ModVersion} (was: {detail}); previous files kept in {snapshot}");
        PruneSnapshots();
        return Check();
    }

    /// <summary>Verifies the installed files against the install record.</summary>
    public int Check()
    {
        GameState state = Detect(out string detail);
        output.WriteLine($"{state}: {detail}");
        return state == GameState.Barohaka ? 0 : 1;
    }

    /// <summary>Puts the pristine game back: baseline assemblies and manifests, and no Barohaka folder.</summary>
    public int Restore()
    {
        if (runningGame() is { } running)
        {
            return Fail($"{running} is running; close the game and any dedicated server first");
        }
        BaselineRecord? baseline = Files.ReadJson<BaselineRecord>(Path.Combine(layout.Baseline, "baseline.json"));
        if (baseline is null)
        {
            return Fail("no baseline to restore from");
        }
        GameState state = Detect(out string detail);
        if (state == GameState.Superseded)
        {
            // The game files are unmodified already; only Barohaka's own folder remains to remove.
            ArchiveInstallRecord();
            foreach (string folder in new[] { layout.GameModFolder, layout.FormerModFolder })
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }
            }
            output.WriteLine($"the game files were already unmodified ({detail}); removed Barohaka's folder");
            return 0;
        }
        if (state is not (GameState.Barohaka or GameState.FormerName))
        {
            // Never overwrite files Barohaka did not install exactly as recorded.
            return Fail($"Barohaka is not installed as recorded ({state}: {detail}); nothing restored. Verify the game files in Steam.");
        }
        // Only what Barohaka replaced goes back: the game files listed in its install record. Anything else — a manifest
        // another mod edited after the install — is left as it is.
        bool former = state == GameState.FormerName;
        InstallRecord installed = Files.ReadJson<InstallRecord>(former ? layout.FormerInstallRecord : layout.InstallRecord)!;
        string modFolder = former ? layout.FormerModFolder : layout.GameModFolder;
        string[] replaced = installed.Files.Keys.Where(name => !name.StartsWith(Path.GetFileName(modFolder), StringComparison.Ordinal) && baseline.Files.ContainsKey(name)).ToArray();
        foreach (string name in replaced)
        {
            if (baseline.Files[name] is null || Files.Hash(Path.Combine(layout.Baseline, name)) != baseline.Files[name])
            {
                return Fail($"baseline file {name} is missing or damaged; nothing restored");
            }
        }
        string snapshot = Path.Combine(layout.Backup, $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-restore");
        foreach (string name in replaced)
        {
            Files.CopyAtomically(layout.GameFile(name), Path.Combine(snapshot, name));
        }
        // The mod's folder (with the install record) is moved aside first, in one step, and deleted only once the game files
        // are back: a failure on the way puts everything back as it was, so the game is never left in a state no command
        // recognises.
        string aside = $"{modFolder}.restoring-{DateTime.UtcNow:yyyyMMddHHmmss}";
        try
        {
            Directory.Move(modFolder, aside);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Fail($"could not move {modFolder} aside ({e.Message}); nothing restored. Close anything using it and try again.");
        }
        try
        {
            foreach (string name in replaced)
            {
                Files.CopyAtomically(Path.Combine(layout.Baseline, name), layout.GameFile(name));
            }
        }
        catch (Exception e)
        {
            output.WriteLine($"restore failed ({e.Message}); putting the installed files back from {snapshot}");
            Rollback(snapshot, replaced);
            Directory.Move(aside, modFolder);
            return 1;
        }
        try
        {
            Directory.Delete(aside, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            output.WriteLine($"warning: the game is restored, but {aside} could not be deleted ({e.Message}); delete it by hand");
        }
        output.WriteLine($"restored the unmodified game {baseline.GameVersion}");
        return 0;
    }

    /// <summary>Snapshots of Barohaka updating itself kept; snapshots of any other prior state are always kept.</summary>
    public const int KeptSelfUpdates = 3;

    /// <summary>
    /// Keeps every snapshot of a state that was not Barohaka (the original game, the legacy integration, restores) and
    /// only the newest <see cref="KeptSelfUpdates"/> snapshots of Barohaka over Barohaka, which only ever hold earlier
    /// builds of the mod itself.
    /// </summary>
    private void PruneSnapshots()
    {
        if (!Directory.Exists(layout.Backup))
        {
            return;
        }
        string[] selfUpdates = Directory.GetDirectories(layout.Backup)
            .Where(path => Path.GetFileName(path).EndsWith("-" + GameState.Barohaka, StringComparison.Ordinal))
            .OrderByDescending(path => Path.GetFileName(path), StringComparer.Ordinal)
            .Skip(KeptSelfUpdates)
            .ToArray();
        int pruned = 0;
        foreach (string path in selfUpdates)
        {
            // Housekeeping after a finished install: a snapshot that cannot be deleted now stays for the next run.
            try
            {
                Directory.Delete(path, recursive: true);
                pruned++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                output.WriteLine($"warning: could not remove old snapshot {path} ({e.Message})");
            }
        }
        if (pruned > 0)
        {
            output.WriteLine($"pruned {pruned} old self-update snapshots");
        }
    }

    private static bool SameFiles(Dictionary<string, string?> a, Dictionary<string, string?> b) =>
        a.Count == b.Count && a.All(pair => b.TryGetValue(pair.Key, out string? hash) && hash == pair.Value);

    /// <summary>Moves a stale install record aside so detection sees the game as it is.</summary>
    private void ArchiveInstallRecord()
    {
        foreach (var (record, tag) in new[] { (layout.InstallRecord, "superseded"), (layout.FormerInstallRecord, "superseded-former-name") })
        {
            if (File.Exists(record))
            {
                string aside = Path.Combine(layout.Backup, $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{tag}-install.json");
                Directory.CreateDirectory(layout.Backup);
                File.Move(record, aside);
                output.WriteLine($"archived the stale install record to {aside}");
            }
        }
    }

    /// <summary>The former name's own files in the game folder (relative names), its record included.</summary>
    private string[] FormerModFiles()
    {
        string folder = Path.GetFileName(layout.FormerModFolder);
        InstallRecord former = Files.ReadJson<InstallRecord>(layout.FormerInstallRecord)!;
        return former.Files.Keys.Where(name => name.StartsWith(folder + "/", StringComparison.Ordinal) || name.StartsWith(folder + "\\", StringComparison.Ordinal))
            .Append(Path.Combine(folder, "install.json")).Distinct().ToArray();
    }

    /// <summary>Deletes the former name's files (already in the snapshot), and its folder once nothing else is in it.</summary>
    private void RemoveFormer(string[] formerFiles)
    {
        foreach (string name in formerFiles)
        {
            if (File.Exists(layout.GameFile(name)))
            {
                File.Delete(layout.GameFile(name));
            }
        }
        if (formerFiles.Length > 0 && Directory.Exists(layout.FormerModFolder) && !Directory.EnumerateFileSystemEntries(layout.FormerModFolder).Any())
        {
            Directory.Delete(layout.FormerModFolder);
        }
    }

    private void Rollback(string snapshot, IEnumerable<string> touched)
    {
        foreach (string name in touched)
        {
            string saved = Path.Combine(snapshot, name);
            if (File.Exists(saved))
            {
                Files.CopyAtomically(saved, layout.GameFile(name));
            }
            else if (File.Exists(layout.GameFile(name)))
            {
                File.Delete(layout.GameFile(name));
            }
        }
    }

    private static void CopyIfPresent(string source, string destination, Dictionary<string, string?> files, string name)
    {
        if (File.Exists(source))
        {
            Files.CopyAtomically(source, destination);
        }
        files[name] = Files.Hash(destination);
    }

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

    private int Fail(string message)
    {
        output.WriteLine($"error: {message}");
        return 1;
    }
}
