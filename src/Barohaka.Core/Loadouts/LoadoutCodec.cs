using System.Text.Json;

namespace Barohaka.Core.Loadouts;

/// <summary>Reads and writes <see cref="LoadoutBook"/> as JSON, never throwing on bad input.</summary>
public static class LoadoutCodec
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>Parses <paramref name="json"/>; false (and an empty book) when it is not a loadout file.</summary>
    public static bool TryRead(string json, out LoadoutBook book, out string? error)
    {
        error = null;
        try
        {
            book = JsonSerializer.Deserialize<LoadoutBook>(json, Options) ?? new LoadoutBook();
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
        {
            book = new LoadoutBook();
            error = e.Message;
            return false;
        }
        book.Normalize();
        return true;
    }

    /// <summary>Serializes <paramref name="book"/>.</summary>
    public static string Write(LoadoutBook book) => JsonSerializer.Serialize(book, Options);
}
