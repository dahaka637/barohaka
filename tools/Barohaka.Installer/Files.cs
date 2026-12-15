using System.Security.Cryptography;
using System.Text.Json;

namespace Barohaka.Installer;

/// <summary>
/// Hashing, JSON records and atomic copies. Every write goes to a temporary file that is flushed to the disk before it is
/// renamed over the target: a power cut leaves the old file or the new one, never an empty one (2026-12-14, a cut left
/// an unflushed stage record at zero bytes).
/// </summary>
public static class Files
{
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string? Hash(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    public static T? ReadJson<T>(string path) where T : class
    {
        if (!File.Exists(path))
        {
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"{path} is unreadable (empty or damaged, for example by a power cut): {e.Message}", e);
        }
    }

    public static void WriteJson<T>(string path, T value) => WriteAtomically(path, JsonSerializer.Serialize(value, Json));

    public static void WriteAtomically(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write))
        {
            stream.Write(System.Text.Encoding.UTF8.GetBytes(text));
            stream.Flush(flushToDisk: true);
        }
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>Copies through a temporary file in the destination folder, then renames, so a crash never leaves half a file.</summary>
    public static void CopyAtomically(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        string temporary = destination + ".barohaka-tmp";
        File.Copy(source, temporary, overwrite: true);
        using (var stream = new FileStream(temporary, FileMode.Open, FileAccess.ReadWrite))
        {
            stream.Flush(flushToDisk: true);
        }
        File.Move(temporary, destination, overwrite: true);
    }
}
