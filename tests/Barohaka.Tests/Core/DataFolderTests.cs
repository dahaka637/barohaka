using Barohaka.Core.Settings;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class DataFolderTests
{
    private static string Scratch()
    {
        string path = Path.Combine(Path.GetTempPath(), "barohaka-data-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    [Test]
    public static void FormerFolder_MovesOnceAndNeverOverwrites()
    {
        string modData = Scratch();
        try
        {
            Check.Equal(DataFolder.Adoption.Nothing, DataFolder.AdoptFormer(modData));
            Directory.CreateDirectory(Path.Combine(modData, "Baroraka"));
            File.WriteAllText(Path.Combine(modData, "Baroraka", "loadouts.json"), "kits");
            Check.Equal(DataFolder.Adoption.Moved, DataFolder.AdoptFormer(modData));
            Check.Equal("kits", File.ReadAllText(Path.Combine(modData, "Barohaka", "loadouts.json")));
            Check.False(Directory.Exists(Path.Combine(modData, "Baroraka")));

            Directory.CreateDirectory(Path.Combine(modData, "Baroraka"));
            File.WriteAllText(Path.Combine(modData, "Baroraka", "loadouts.json"), "older");
            Check.Equal(DataFolder.Adoption.BothKept, DataFolder.AdoptFormer(modData));
            Check.Equal("kits", File.ReadAllText(Path.Combine(modData, "Barohaka", "loadouts.json")), "the current folder is never overwritten");
        }
        finally
        {
            Directory.Delete(modData, recursive: true);
        }
    }
}
