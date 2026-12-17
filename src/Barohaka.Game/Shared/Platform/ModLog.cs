using Barohaka.Core.Diagnostics;
using Barohaka.Core.Resilience;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace Barohaka.Platform;

/// <summary>
/// Writes "[Barohaka] [area] message" to stdout, the game's console (through the plugin service, once it is there) and
/// the journal. Warnings and errors are rate-limited per area; what is held back is counted on the next line through.
/// Safe from any thread.
/// </summary>
internal sealed class ModLog(Func<double> clock)
{
    /// <summary>At most one warning or error line per area per this many seconds.</summary>
    public const double AreaIntervalSeconds = 5.0;

    private readonly Dictionary<string, RateLimiter> limiters = new(StringComparer.Ordinal);
    private readonly object gate = new();
    private IDebugConsole? console;
    private Journal? journal;

    /// <summary>Starts writing to the game's console and the journal.</summary>
    public void Attach(IDebugConsole? gameConsole, Journal? diary)
    {
        lock (gate)
        {
            console = gameConsole;
            journal = diary;
        }
    }

    public void Info(string area, string message) => Write("info", area, message, limited: false, null);

    public void Warn(string area, string message) => Write("warn", area, message, limited: true, null);

    public void Error(string area, string message) => Write("error", area, message, limited: true, null);

    /// <summary>An exception, with its stack only when the line is let through (built after the limiter decides).</summary>
    public void Error(string area, Exception exception) => Write("error", area, null, limited: true, exception);

    private void Write(string level, string area, string? message, bool limited, Exception? exception)
    {
        lock (gate)
        {
            string suffix = "";
            if (limited)
            {
                if (!limiters.TryGetValue(area, out RateLimiter? limiter))
                {
                    limiters[area] = limiter = new RateLimiter(AreaIntervalSeconds);
                }
                if (!limiter.TryPass(clock(), out int held))
                {
                    return;
                }
                suffix = held > 0 ? $" (+{held} similar)" : "";
            }
            string text = (message ?? $"{exception!.GetType().Name}: {exception.Message}\n{exception.StackTrace}") + suffix;
            string line = $"[Barohaka] [{area}] {text}";
            Console.WriteLine(line);
            journal?.Write(level, area, text);
            try
            {
                console?.NewMessage(line, level switch { "warn" => Color.Orange, "error" => Color.Red, _ => Color.LightSeaGreen });
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // The console itself failed (not ready, shutting down): stdout and the journal have the line.
                console = null;
            }
        }
    }
}
