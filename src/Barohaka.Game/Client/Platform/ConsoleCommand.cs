using Barohaka.Core.Runtime;
using Barotrauma.Plugins;

namespace Barohaka.Client.Platform;

/// <summary>
/// The console's <c>barohaka</c> command: each feature's state and timing; <c>barohaka reset</c> retries the ones that
/// failed. Run on the player's own game, never relayed to a server.
/// </summary>
internal static class ConsoleCommand
{
    public const string Name = "barohaka";

    public static void Register(IDebugConsole console, string help, FeatureHost host, Action reset) =>
        console.RegisterCommand(Name, help,
            CommandFlags.DoNotRelayToServer, args =>
            {
                if (args.Length > 0 && args[0].Equals("reset", StringComparison.OrdinalIgnoreCase))
                {
                    reset();
                    console.NewMessage("[Barohaka] failed features are retried");
                    return;
                }
                foreach (string line in Status(host))
                {
                    console.NewMessage(line);
                }
            }, () => [["reset"]]);

    /// <summary>One line per feature: on or off and why, mean and 95th percentile per tick.</summary>
    public static IEnumerable<string> Status(FeatureHost host)
    {
        if (host.Features.Count == 0)
        {
            yield return "[Barohaka] running, no features yet";
        }
        foreach (Feature feature in host.Features)
        {
            var (mean, p95, _) = feature.Stats?.Summarize() ?? default;
            string state = feature.Enabled ? (feature.Breaker.State == Barohaka.Core.Resilience.BreakerState.Open ? $"paused: {feature.Breaker.LastFailure}" : "on")
                : feature.DisabledReason is { } why ? $"off: {why}" : "off";
            yield return $"[Barohaka] {feature.Name}: {state}, {mean:0.000} ms mean, {p95:0.000} ms p95";
        }
    }
}
