using Barohaka.Core.Settings;
using Barohaka.Diagnostics;

namespace Barohaka.Settings;

/// <summary>
/// Persists <see cref="BarohakaSettings"/> in &lt;save folder&gt;/ModData/Barohaka/settings.json. Writes go through a temporary
/// file and a rename. An unreadable file is moved aside (never overwritten) and the defaults are used.
/// </summary>
internal sealed class SettingsStore
{
    public SettingsStore() => Path = ModFolder.File("settings.json");

    public string Path { get; }

    public BarohakaSettings Current { get; private set; } = new();

    /// <summary>Increments on every change, so readers can refresh derived state cheaply.</summary>
    public int Version { get; private set; }

    // The file is there but could not be read (locked, no permission) or set aside: the session runs on defaults and
    // saves nothing, so settings never seen are never written over.
    private bool readOnly;

    public void Load()
    {
        if (!File.Exists(Path))
        {
            Current = new BarohakaSettings();
            Save();
            return;
        }
        string json;
        try
        {
            json = File.ReadAllText(Path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("settings", $"could not read {Path}: {e.Message}; using defaults for this session, without saving them");
            Current = new BarohakaSettings();
            readOnly = true;
            Version++;
            return;
        }
        if (SettingsCodec.Read(json, out BarohakaSettings settings, out IReadOnlyList<string> normalized, out string? error) == SettingsCodec.ReadResult.Unreadable)
        {
            Current = settings;
            string aside = $"{Path}.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
            try
            {
                File.Move(Path, aside);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Warn("settings", $"{Path} was unreadable ({error}) and could not be set aside ({e.Message}); using defaults, without saving them");
                readOnly = true;
                Version++;
                return;
            }
            Log.Warn("settings", $"{Path} was unreadable ({error}); kept as {aside}, using defaults");
            Save();
            return;
        }
        Current = settings;
        Version++;
        if (normalized.Count > 0)
        {
            Log.Warn("settings", $"reset invalid values: {string.Join(", ", normalized)}");
            Save();
        }
    }

    /// <summary>Applies <paramref name="change"/> and saves.</summary>
    public void Update(Action<BarohakaSettings> change)
    {
        change(Current);
        Current.Normalize();
        Save();
    }

    public void Save()
    {
        Version++;
        if (readOnly)
        {
            return;
        }
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            string temporary = Path + ".tmp";
            File.WriteAllText(temporary, SettingsCodec.Write(Current));
            File.Move(temporary, Path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("settings", $"could not save {Path}: {e.Message}");
        }
    }
}
