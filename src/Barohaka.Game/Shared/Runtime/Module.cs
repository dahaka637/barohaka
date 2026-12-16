using Barohaka.Core.Diagnostics;
using Barohaka.Core.Resilience;
using Barohaka.Core.Settings;

namespace Barohaka.Runtime;

/// <summary>
/// A feature with its own lifecycle and failure isolation. The host enables it when the settings ask for it, routes game
/// events to it through the capability interfaces it implements, and disables it (with the reason) when it keeps failing.
/// A failing module never takes another one, or the game, down with it (docs/02-architecture.md §4.3).
/// </summary>
internal abstract class Module
{
    /// <summary>Short identifier used in logs, the profiler and the console ("aim", "sonar").</summary>
    public abstract string Name { get; }

    /// <summary>True while enabled and routed events.</summary>
    public bool Enabled { get; internal set; }

    /// <summary>On only while the host's gate is open (the vision's modules and the Barohaka headset, docs/adr/0014).</summary>
    public bool Gated { get; internal set; }

    /// <summary>Why the module is off despite the settings, or null.</summary>
    public string? DisabledReason { get; internal set; }

    internal CircuitBreaker Breaker { get; } = new();

    internal SectionStats? Stats { get; set; }

    /// <summary>Whether the settings ask for this module.</summary>
    public abstract bool IsWanted(BarohakaSettings settings);

    /// <summary>Acquires what the module needs (patches, caches). Throwing disables the module with the message.</summary>
    protected internal virtual void OnEnable() { }

    /// <summary>Releases everything <see cref="OnEnable"/> acquired. Must be idempotent and must not throw.</summary>
    protected internal virtual void OnDisable() { }

    /// <summary>Clears per-round state (round ended or started).</summary>
    protected internal virtual void OnRoundChanged() { }
}
