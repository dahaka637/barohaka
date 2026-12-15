using System.Globalization;
using System.Text;
using Barohaka.Diagnostics;

namespace Barohaka.Aim;

/// <summary>
/// Plain-text record of what a module did, to diagnose a session nobody else watched: the lock's (every lock-button press,
/// the targets near the cursor and why each could or could not be locked, and while locked a line a second) in
/// ModData/Barohaka/aim-log.txt, the throws' (predicted against seen) in throw-log.txt. Appended across sessions; past
/// 4 MiB a log is moved to its .old.txt. Lines are written only on such events, never per frame.
/// </summary>
internal sealed class AimLog(string folder, string name = "aim")
{
    private const long MaxBytes = 4L * 1024 * 1024;

    private readonly string path = Path.Combine(folder, name + "-log.txt");
    private readonly StringBuilder line = new();
    private StreamWriter? writer;
    private bool failed;

    /// <summary>The line being built; <see cref="Flush"/> writes it.</summary>
    public StringBuilder Begin(string what)
    {
        line.Clear();
        line.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)).Append(' ').Append(what);
        return line;
    }

    public void Flush()
    {
        if (failed)
        {
            return;
        }
        try
        {
            writer ??= Open();
            writer.WriteLine(line.ToString());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The log is a diagnostic aid: losing it must not cost the lock.
            failed = true;
            Log.Warn(name, $"{name} log disabled, could not write {path}: {e.Message}");
        }
    }

    public void Close()
    {
        writer?.Dispose();
        writer = null;
    }

    private StreamWriter Open()
    {
        Directory.CreateDirectory(folder);
        if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
        {
            File.Move(path, Path.Combine(folder, name + "-log.old.txt"), overwrite: true);
        }
        var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
        return new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
    }
}
