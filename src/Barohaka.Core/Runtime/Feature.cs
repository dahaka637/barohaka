using Barohaka.Core.Diagnostics;
using Barohaka.Core.Resilience;
using Barohaka.Core.Settings;

namespace Barohaka.Core.Runtime;

/// <summary>
/// A feature with its own lifecycle and failure isolation. The host enables it when the settings ask for it, runs every
/// call into it through its breaker, which pauses it while it keeps failing and lets it run again by itself. A failing
/// feature never takes another one, or the game, down with it.
/// </summary>
public abstract class Feature
{
    /// <summary>Short identifier used in logs, the profiler and the console ("aim", "sonar").</summary>
    public abstract string Name { get; }

    /// <summary>True while enabled and called.</summary>
    public bool Enabled { get; internal set; }

    /// <summary>On only while the host's gate is open (the visor on the face).</summary>
    public bool Gated { get; internal set; }

    /// <summary>Why the feature is off despite the settings, or null.</summary>
    public string? DisabledReason { get; internal set; }

    /// <summary>Its timing, one sample per tick.</summary>
    public SectionStats? Stats { get; internal set; }

    internal CircuitBreaker Breaker { get; } = new();

    /// <summary>Whether the settings ask for this feature.</summary>
    public abstract bool IsWanted(ModSettings settings);

    /// <summary>Acquires what the feature needs. Throwing disables it with the message.</summary>
    protected internal virtual void OnEnable() { }

    /// <summary>Releases everything <see cref="OnEnable"/> acquired. Must be idempotent.</summary>
    protected internal virtual void OnDisable() { }

    /// <summary>Clears per-round state (a round ended or started, or the feature was just enabled).</summary>
    protected internal virtual void OnRoundChanged() { }

    /// <summary>Its breaker just opened: it will not run for a while, so it gives the game back what it holds (the lighting).</summary>
    protected internal virtual void OnPaused() { }
}
