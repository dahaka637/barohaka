using System.Reflection;
using Barohaka.Core.Resilience;
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace Barohaka.Diagnostics;

/// <summary>Severity of a log line.</summary>
internal enum LogLevel { Info, Warn, Error }

/// <summary>
/// Writes "[Barohaka] [area] message" to the game console (stdout as well, so headless servers and log files see it).
/// Repeated lines per area are rate-limited; the console method is bound by reflection because the game keeps it internal.
/// </summary>
internal static class Log
{
    /// <summary>At most one line per area per this many seconds; the rest are counted and summarized.</summary>
    public const double AreaIntervalSeconds = 5.0;

    private static readonly Dictionary<string, RateLimiter> Limiters = new(StringComparer.Ordinal);
    private static Action<string, Color?, bool>? consoleMessage;
    private static readonly object Gate = new();

    /// <summary>The game member the log binds; the game tests check the same list.</summary>
    internal static IEnumerable<(string Name, MemberInfo? Member, string? Postfix)> Targets()
    {
        yield return ("DebugConsole.NewMessage(string, Color?, bool)", AccessTools.TypeByName("Barotrauma.DebugConsole")?
            .GetMethod("NewMessage", BindingFlags.Public | BindingFlags.Static, [typeof(string), typeof(Color?), typeof(bool)]), null);
    }

    /// <summary>Binds the game console. Until then, or if it is missing, lines go to stdout only.</summary>
    public static void Bind()
    {
        MethodInfo? method = Targets().First().Member as MethodInfo;
        consoleMessage = method is null ? null : (Action<string, Color?, bool>)method.CreateDelegate(typeof(Action<string, Color?, bool>));
    }

    public static void Info(string area, string message) => Write(LogLevel.Info, area, message, limited: false);

    public static void Warn(string area, string message) => Write(LogLevel.Warn, area, message, limited: true);

    public static void Error(string area, string message) => Write(LogLevel.Error, area, message, limited: true);

    public static void Error(string area, Exception exception) =>
        Write(LogLevel.Error, area, $"{exception.GetType().Name}: {exception.Message}\n{exception.StackTrace}", limited: true);

    private static void Write(LogLevel level, string area, string message, bool limited)
    {
        lock (Gate)
        {
            string suffix = "";
            if (limited)
            {
                if (!Limiters.TryGetValue(area, out RateLimiter? limiter))
                {
                    Limiters[area] = limiter = new RateLimiter(AreaIntervalSeconds);
                }
                if (!limiter.TryPass(Timing.TotalTime, out int suppressed))
                {
                    return;
                }
                suffix = suppressed > 0 ? $" (+{suppressed} similar)" : "";
            }
            string line = $"[Barohaka] [{area}] {message}{suffix}";
            Console.WriteLine(line);
            try
            {
                consoleMessage?.Invoke(line, level switch
                {
                    LogLevel.Warn => Color.Orange,
                    LogLevel.Error => Color.Red,
                    _ => Color.LightSeaGreen,
                }, false);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // The console itself failed (not ready, shutting down); stdout already has the line.
                consoleMessage = null;
            }
        }
    }
}
