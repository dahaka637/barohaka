using Barohaka.Core.Settings;
using Barohaka.Diagnostics;

namespace Barohaka.Settings;

/// <summary>
/// Persists <see cref="BarohakaSettings"/> in &lt;save folder&gt;/ModData/Barohaka/&lt;file&gt; (one per edition, docs/adr/0015).
/// Writes go through a temporary file and a rename. An unreadable file is moved aside (never overwritten) and the defaults
/// are used. A missing file starts from <c>seedFrom</c> when that one reads (never changing it); a <c>profile</c> holds
/// the values the edition fixes, on load and on every change.
/// </summary>
internal sealed class SettingsStore(string fileName, string? seedFrom = null, Func<BarohakaSettings, bool>? profile = null)
{

    public string Path { get; } = ModFolder.File(fileName);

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
            Current = Seed() ?? new BarohakaSettings();
            profile?.Invoke(Current);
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
        bool held = profile?.Invoke(Current) ?? false;
        if (normalized.Count > 0)
        {
            Log.Warn("settings", $"reset invalid values: {string.Join(", ", normalized)}");
        }
        if (normalized.Count > 0 || held)
        {
            Save();
        }
    }

    /// <summary>The settings of <c>seedFrom</c>, or null when it is missing or does not read.</summary>
    private BarohakaSettings? Seed()
    {
        string? seed = seedFrom is null ? null : ModFolder.File(seedFrom);
        try
        {
            if (seed is not null && File.Exists(seed)
                && SettingsCodec.Read(File.ReadAllText(seed), out BarohakaSettings settings, out _, out _) == SettingsCodec.ReadResult.Ok)
            {
                Log.Info("settings", $"{Path} starts from {seed}");
                return settings;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("settings", $"could not read {seed}: {e.Message}; starting from the defaults");
        }
        return null;
    }

    /// <summary>Applies <paramref name="change"/> and saves.</summary>
    public void Update(Action<BarohakaSettings> change)
    {
        change(Current);
        profile?.Invoke(Current);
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
