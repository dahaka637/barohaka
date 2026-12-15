using System.Text.Json;
using System.Text.Json.Serialization;

namespace Barohaka.Core.Settings;

/// <summary>Reads and writes <see cref="BarohakaSettings"/> as JSON, never throwing on bad input.</summary>
public static class SettingsCodec
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Outcome of <see cref="Read"/>.</summary>
    public enum ReadResult
    {
        /// <summary>Parsed; any invalid values were normalized.</summary>
        Ok,

        /// <summary>Not JSON or the wrong shape; defaults returned, the file should be kept aside.</summary>
        Unreadable,
    }

    /// <summary>Parses <paramref name="json"/>. On failure returns defaults and <see cref="ReadResult.Unreadable"/>.</summary>
    public static ReadResult Read(string json, out BarohakaSettings settings, out IReadOnlyList<string> normalized, out string? error)
    {
        error = null;
        try
        {
            settings = JsonSerializer.Deserialize<BarohakaSettings>(json, Options) ?? new BarohakaSettings();
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
        {
            settings = new BarohakaSettings();
            normalized = [];
            error = e.Message;
            return ReadResult.Unreadable;
        }
        normalized = settings.Normalize();
        return ReadResult.Ok;
    }

    /// <summary>Serializes <paramref name="settings"/>.</summary>
    public static string Write(BarohakaSettings settings) => JsonSerializer.Serialize(settings, Options);
}
