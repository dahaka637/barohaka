using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Barohaka.Core.Diagnostics;

/// <summary>
/// The mod's one diary (design §6.10): JSON lines {"t": game time, "k": kind, "a": area, "m": message} in
/// <see cref="FileName"/>, rotated by size into .1, .2 … so at most <c>keep</c> files remain. Lines are buffered and
/// written at most every <see cref="FlushSeconds"/> of the clock, and on <see cref="Flush"/> and <see cref="Dispose"/>.
/// A disk that fails turns the journal off for the session; it never throws into the caller. Safe from any thread.
/// </summary>
public sealed class Journal(string folder, Func<double> clock, long maxBytes = 2_000_000, int keep = 3) : IDisposable
{
    /// <summary>The current file's name; older ones carry .1, .2 ….</summary>
    public const string FileName = "journal.jsonl";

    /// <summary>Seconds between writes of the buffered lines.</summary>
    public const double FlushSeconds = 2.0;

    private readonly List<string> pending = [];
    private double lastFlush = double.NegativeInfinity;
    private bool broken;

    /// <summary>The folder the files are in.</summary>
    public string Folder { get; } = folder;

    /// <summary>
    /// Opens a session: the line that says what was running. Not whether it is multiplayer: the client starts at the main
    /// menu, before it joins anything; each round's line says that.
    /// </summary>
    public void Session(string gameVersion, string modVersion) =>
        Write("session", "journal", $"game {gameVersion}, mod {modVersion}");

    /// <summary>Adds one line.</summary>
    public void Write(string kind, string area, string message)
    {
        if (broken)
        {
            return;
        }
        var line = new StringBuilder(64 + message.Length);
        line.Append("{\"t\":").Append(clock().ToString("0.###", CultureInfo.InvariantCulture))
            .Append(",\"k\":").Append(JsonSerializer.Serialize(kind))
            .Append(",\"a\":").Append(JsonSerializer.Serialize(area))
            .Append(",\"m\":").Append(JsonSerializer.Serialize(message))
            .Append("}\n");
        lock (pending)
        {
            pending.Add(line.ToString());
        }
    }

    /// <summary>Writes the buffered lines if <see cref="FlushSeconds"/> passed since the last write.</summary>
    public void FlushIfDue()
    {
        lock (pending)
        {
            if (pending.Count > 0 && clock() - lastFlush >= FlushSeconds)
            {
                Flush();
            }
        }
    }

    /// <summary>Writes the buffered lines now.</summary>
    public void Flush()
    {
        lock (pending)
        {
            WritePending();
        }
    }

    private void WritePending()
    {
        lastFlush = clock();
        if (broken || pending.Count == 0)
        {
            pending.Clear();
            return;
        }
        try
        {
            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, FileName);
            long size = File.Exists(path) ? new FileInfo(path).Length : 0;
            var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            try
            {
                foreach (string line in pending)
                {
                    int bytes = Encoding.UTF8.GetByteCount(line);
                    if (size > 0 && size + bytes > maxBytes)
                    {
                        stream.Dispose();
                        Rotate(path);
                        stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                        size = 0;
                    }
                    stream.Write(Encoding.UTF8.GetBytes(line));
                    size += bytes;
                }
            }
            finally
            {
                stream.Dispose();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            broken = true;
        }
        pending.Clear();
    }

    /// <summary>Writes what is left.</summary>
    public void Dispose() => Flush();

    private void Rotate(string path)
    {
        File.Delete($"{path}.{keep - 1}");
        for (int i = keep - 2; i >= 1; i--)
        {
            if (File.Exists($"{path}.{i}"))
            {
                File.Move($"{path}.{i}", $"{path}.{i + 1}");
            }
        }
        File.Move(path, $"{path}.1");
    }
}
