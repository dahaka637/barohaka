using Barohaka.Core.Loadouts;
using Barohaka.Diagnostics;

namespace Barohaka.Spawn;

/// <summary>
/// The player's loadouts in &lt;save folder&gt;/ModData/Barohaka/loadouts.json, read the first time the page opens. Writes go
/// through a temporary file and a rename; an unreadable file is moved aside (never overwritten).
/// </summary>
internal sealed class LoadoutStore
{
    private bool loaded;
    // The file exists but could not be read: saving would overwrite loadouts never seen, so it is refused this session.
    private bool unreadable;

    public string Path { get; } = Settings.ModFolder.File("loadouts.json");

    public LoadoutBook Book { get; private set; } = new();

    public void EnsureLoaded()
    {
        if (loaded)
        {
            return;
        }
        loaded = true;
        if (!File.Exists(Path))
        {
            return;
        }
        try
        {
            if (!LoadoutCodec.TryRead(File.ReadAllText(Path), out LoadoutBook book, out string? error))
            {
                string aside = $"{Path}.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
                File.Move(Path, aside);
                Log.Warn("loadouts", $"{Path} was unreadable ({error}); kept as {aside}");
            }
            Book = book;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            unreadable = true;
            Log.Warn("loadouts", $"could not read {Path}: {e.Message}; loadouts are not saved this session");
        }
    }

    /// <summary>False when the file could not be read this session (nothing is written over it).</summary>
    public bool Save()
    {
        if (unreadable)
        {
            return false;
        }
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            string temporary = Path + ".tmp";
            File.WriteAllText(temporary, LoadoutCodec.Write(Book));
            File.Move(temporary, Path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("loadouts", $"could not save {Path}: {e.Message}");
            return false;
        }
    }
}
