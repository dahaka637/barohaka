namespace Barohaka.Core.Settings;

/// <summary>
/// Keeps <see cref="ModSettings"/> in a file. A change marks the settings dirty; they are written at most every
/// <see cref="FlushSeconds"/> of the clock and on <see cref="Flush"/>, through a temporary file and a rename, so no key
/// press writes to the disk. An unreadable file is set aside (never overwritten) and the defaults are used; a file that
/// cannot be read at all (locked, no permission) leaves the session on defaults without saving them.
/// </summary>
public sealed class SettingsStore(string path, Func<double> clock, Action<string> warn)
{
    /// <summary>Seconds between writes of a change.</summary>
    public const double FlushSeconds = 2.0;

    private double lastFlush = double.NegativeInfinity;
    private bool dirty;
    private bool readOnly;

    /// <summary>The file.</summary>
    public string Path { get; } = path;

    /// <summary>The settings in use.</summary>
    public ModSettings Current { get; private set; } = new();

    /// <summary>Increments on every change, so readers can refresh derived state cheaply.</summary>
    public int Version { get; private set; }

    /// <summary>Reads the file, or starts from the defaults.</summary>
    public void Load()
    {
        Version++;
        if (!File.Exists(Path))
        {
            Current = new ModSettings();
            dirty = true;
            return;
        }
        string json;
        try
        {
            json = File.ReadAllText(Path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            warn($"could not read {Path}: {e.Message}; using defaults for this session, without saving them");
            Current = new ModSettings();
            readOnly = true;
            return;
        }
        if (SettingsCodec.Read(json, out ModSettings settings, out IReadOnlyList<string> normalized, out string? error) == SettingsCodec.ReadResult.Unreadable)
        {
            Current = settings;
            string aside = $"{Path}.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
            try
            {
                File.Move(Path, aside);
                warn($"{Path} was unreadable ({error}); kept as {aside}, using defaults");
                dirty = true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                warn($"{Path} was unreadable ({error}) and could not be set aside ({e.Message}); using defaults, without saving them");
                readOnly = true;
            }
            return;
        }
        Current = settings;
        if (normalized.Count > 0)
        {
            warn($"reset invalid values: {string.Join(", ", normalized)}");
            dirty = true;
        }
    }

    /// <summary>Applies <paramref name="change"/>; it is written with the next due flush.</summary>
    public void Update(Action<ModSettings> change)
    {
        change(Current);
        Current.Normalize();
        Version++;
        dirty = true;
    }

    /// <summary>Writes a pending change if <see cref="FlushSeconds"/> passed since the last write.</summary>
    public void FlushIfDue()
    {
        if (dirty && clock() - lastFlush >= FlushSeconds)
        {
            Flush();
        }
    }

    /// <summary>Writes a pending change now (round end, unload).</summary>
    public void Flush()
    {
        lastFlush = clock();
        if (!dirty || readOnly)
        {
            return;
        }
        dirty = false;
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            string temporary = Path + ".tmp";
            File.WriteAllText(temporary, SettingsCodec.Write(Current));
            File.Move(temporary, Path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            warn($"could not save {Path}: {e.Message}");
        }
    }
}
