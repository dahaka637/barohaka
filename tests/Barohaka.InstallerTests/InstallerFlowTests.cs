using Barohaka.Installer;
using Barohaka.Tests.Runner;

namespace Barohaka.InstallerTests;

public static class InstallerFlowTests
{
    private static void Ok(int code, FakeGame game, string step) => Check.Equal(0, code, $"{step}: {game.Output}");

    [Test]
    public static void CleanInstall_PatchesInstallsAndRestores()
    {
        using var game = new FakeGame();
        string pristine = Files.Hash(game.Game("Barotrauma.dll"))!;
        Ok(game.Operations.Baseline(), game, "baseline");
        Ok(game.Operations.Stage("9.9.9"), game, "stage");
        Ok(game.Operations.Install(), game, "install");
        Check.Equal(GameState.Barohaka, game.Operations.Detect(out _));
        Check.True(Patcher.IsPatched(game.Game("Barotrauma.dll"), out string? by) && by == "Barohaka");
        Check.True(File.Exists(Path.Combine(game.Root, "Barohaka", "Barohaka.Client.dll")));
        Ok(game.Operations.Restore(), game, "restore");
        Check.Equal(pristine, Files.Hash(game.Game("Barotrauma.dll")));
        Check.False(Directory.Exists(Path.Combine(game.Root, "Barohaka")));
        Check.Equal(GameState.Pristine, game.Operations.Detect(out _));
    }

    [Test]
    public static void Install_FailingMidway_PutsTheGamesFilesBack()
    {
        // A read-only folder is how the failure is made; the installer itself runs on Linux alone (docs/01 §3).
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        using var game = new FakeGame();
        string pristine = Files.Hash(game.Game("Barotrauma.dll"))!;
        string server = Files.Hash(game.Game("DedicatedServer.dll"))!;
        Ok(game.Operations.Baseline(), game, "baseline");
        Ok(game.Operations.Stage("9.9.9"), game, "stage");
        // The mod's folder takes no new file: the game's patched assemblies are already in place when it fails (they are
        // installed first), and they must be put back from the snapshot.
        string folder = game.Game("Barohaka");
        Directory.CreateDirectory(folder);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Check.Equal(1, game.Operations.Install(), game.Output.ToString());
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        Check.True(game.Output.ToString().Contains("undoing", StringComparison.Ordinal), game.Output.ToString());
        Check.Equal(pristine, Files.Hash(game.Game("Barotrauma.dll")), "the game's assembly is back");
        Check.Equal(server, Files.Hash(game.Game("DedicatedServer.dll")), "and the server's");
        Check.Equal(GameState.Pristine, game.Operations.Detect(out _));
    }

    [Test]
    public static void FormerName_IsReplacedByTheNextInstall()
    {
        using var game = new FakeGame();
        string pristine = Files.Hash(game.Game("Barotrauma.dll"))!;
        Ok(game.Operations.Baseline(), game, "baseline");
        game.WriteFormerInstall("0.4.56");
        Check.Equal(GameState.FormerName, game.Operations.Detect(out _));
        Check.True(Patcher.IsPatched(game.Game("Barotrauma.dll"), out string? by) && by!.StartsWith("Baroraka", StringComparison.Ordinal));
        Ok(game.Operations.Baseline(), game, "baseline again is a no-op");
        Ok(game.Operations.Stage("9.9.9"), game, "stage");
        Ok(game.Operations.Install(), game, "install over the former name");
        Check.Equal(GameState.Barohaka, game.Operations.Detect(out _));
        Check.False(Directory.Exists(game.Game("Baroraka")), "the former folder is gone");
        Check.True(File.Exists(game.Game(Path.Combine("Barohaka", "Barohaka.Client.dll"))));
        Check.True(Patcher.IsPatched(game.Game("Barotrauma.dll"), out by) && by == "Barohaka");
        Check.Equal(1, Directory.GetFiles(Path.Combine(game.Repository, ".backup"), "Baroraka.Client.dll", SearchOption.AllDirectories).Length,
            "the former files are kept in the snapshot");
        Ok(game.Operations.Restore(), game, "restore");
        Check.Equal(pristine, Files.Hash(game.Game("Barotrauma.dll")));
    }

    [Test]
    public static void FormerName_CanBeRestored()
    {
        using var game = new FakeGame();
        string pristine = Files.Hash(game.Game("Barotrauma.dll"))!;
        Ok(game.Operations.Baseline(), game, "baseline");
        game.WriteFormerInstall("0.4.56");
        Ok(game.Operations.Restore(), game, "restore the former name");
        Check.Equal(pristine, Files.Hash(game.Game("Barotrauma.dll")));
        Check.False(Directory.Exists(game.Game("Baroraka")));
        Check.Equal(GameState.Pristine, game.Operations.Detect(out _));
    }

    [Test]
    public static void DamagedRecord_IsNamedNotCrashedOn()
    {
        using var game = new FakeGame();
        Ok(game.Operations.Baseline(), game, "baseline");
        Ok(game.Operations.Stage("9.9.9"), game, "stage");
        string record = Directory.GetFiles(Path.Combine(game.Repository, ".stage"), "stage.json").Single();
        File.WriteAllText(record, ""); // what a power cut left behind
        try
        {
            game.Operations.Install();
            Check.True(false, "a damaged stage record must not be read as valid");
        }
        catch (InvalidDataException e)
        {
            Check.True(e.Message.Contains("stage.json") && e.Message.Contains("unreadable"), e.Message);
        }
        Ok(game.Operations.Stage("9.9.9"), game, "staging again replaces it");
        Ok(game.Operations.Install(), game, "install");
    }

    [Test]
    public static void RunningGame_BlocksInstallAndRestore()
    {
        using var game = new FakeGame();
        Ok(game.Operations.Baseline(), game, "baseline");
        Ok(game.Operations.Stage("9.9.9"), game, "stage");
        game.Running = "DedicatedServer";
        string before = Files.Hash(game.Game("Barotrauma.dll"))!;
        Check.Equal(1, game.Operations.Install(), "no install under a running game");
        Check.Equal(before, Files.Hash(game.Game("Barotrauma.dll")));
        Check.Equal(GameState.Pristine, game.Operations.Detect(out _));
        game.Running = null;
        Ok(game.Operations.Install(), game, "install once it closed");
        game.Running = "Barotrauma";
        Check.Equal(1, game.Operations.Restore(), "no restore under a running game");
        Check.Equal(GameState.Barohaka, game.Operations.Detect(out _));
    }

    [Test]
    public static void SteamUpdate_IsRecognisedAndRecoverable()
    {
        using var game = new FakeGame();
        Ok(game.Operations.Baseline(), game, "baseline");
        Ok(game.Operations.Stage("9.9.9"), game, "stage");
        Ok(game.Operations.Install(), game, "install");

        game.WriteGame("1.15.39.0"); // Steam replaces the patched assemblies with a new pristine version
        Check.Equal(GameState.Superseded, game.Operations.Detect(out _));
        Check.Equal(1, game.Operations.Install(), "the old stage must not go over the new game");
        Ok(game.Operations.Baseline(), game, "baseline after update");
        Check.Equal(GameState.Pristine, game.Operations.Detect(out _), "the stale record was archived");
        Ok(game.Operations.Stage("9.9.9"), game, "stage after update");
        Ok(game.Operations.Install(), game, "install after update");
        Check.Equal(GameState.Barohaka, game.Operations.Detect(out _));
        Check.True(Patcher.VersionOf(game.Game("Barotrauma.dll")).StartsWith("1.15.39", StringComparison.Ordinal));
    }

    [Test]
    public static void ForeignChanges_AreNeverOverwritten()
    {
        using var game = new FakeGame();
        Ok(game.Operations.Baseline(), game, "baseline");
        Ok(game.Operations.Stage("9.9.9"), game, "stage");
        Ok(game.Operations.Install(), game, "install");

        File.AppendAllText(game.Game("Barotrauma.deps.json"), " "); // untouched by Barohaka: does not change the state
        string installed = Files.Hash(game.Game("Barotrauma.dll"))!;
        File.WriteAllText(Path.Combine(game.Root, "Barohaka", "Barohaka.Client.dll"), "edited"); // a file Barohaka installed, changed by someone else
        Check.Equal(GameState.BarohakaChanged, game.Operations.Detect(out _));
        Check.Equal(1, game.Operations.Install(), "install refuses");
        Check.Equal(1, game.Operations.Restore(), "restore refuses");
        Check.Equal(installed, Files.Hash(game.Game("Barotrauma.dll")), "nothing was overwritten");
    }

    [Test]
    public static void StaleStage_IsRefused()
    {
        using var game = new FakeGame();
        Ok(game.Operations.Baseline(), game, "baseline");
        Ok(game.Operations.Stage("9.9.9"), game, "stage");
        game.WriteGame("1.15.39.0"); // the game changed after staging, before installing
        Check.Equal(1, game.Operations.Install(), "a stage made from another game must not be installed");
        Check.False(Patcher.IsPatched(game.Game("Barotrauma.dll"), out _));
    }
}

public static class InstallerRestoreTests
{
    [Test]
    public static void Restore_PutsBackOnlyWhatBarohakaReplaced()
    {
        // Another mod edits a manifest after install; restore must not erase that edit.
        using var game = new FakeGame();
        Check.Equal(0, game.Operations.Baseline());
        Check.Equal(0, game.Operations.Stage("9.9.9"));
        Check.Equal(0, game.Operations.Install());
        File.WriteAllText(game.Game("Barotrauma.deps.json"), "{\"edited\":\"by another mod\"}");
        Check.Equal(0, game.Operations.Restore(), game.Output.ToString());
        Check.Equal("{\"edited\":\"by another mod\"}", File.ReadAllText(game.Game("Barotrauma.deps.json")));
        Check.False(Patcher.IsPatched(game.Game("Barotrauma.dll"), out _));
    }
}

public static class InstallerSnapshotTests
{
    [Test]
    public static void Snapshots_KeepTheOriginalStateAndOnlyRecentSelfUpdates()
    {
        using var game = new FakeGame();
        Check.Equal(0, game.Operations.Baseline());
        Check.Equal(0, game.Operations.Stage("9.9.9"));
        Check.Equal(0, game.Operations.Install());
        for (int i = 0; i < 5; i++)
        {
            Thread.Sleep(1100); // snapshot folders are named by second
            Check.Equal(0, game.Operations.Install(), game.Output.ToString());
        }
        string[] snapshots = Directory.GetDirectories(Path.Combine(game.Repository, ".backup")).Select(Path.GetFileName).ToArray()!;
        Check.Equal(1, snapshots.Count(s => s.EndsWith("-Pristine", StringComparison.Ordinal)), "the original state is never pruned");
        Check.Equal(Operations.KeptSelfUpdates, snapshots.Count(s => s.EndsWith("-Barohaka", StringComparison.Ordinal)));
    }
}
