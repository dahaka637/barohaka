using System.Diagnostics;
using Barohaka.Core.Diagnostics;
using Barohaka.Core.Resilience;
using Barohaka.Core.Settings;

namespace Barohaka.Core.Runtime;

/// <summary>
/// Owns the features: enables and disables them from the settings and the gate, and runs every call into one through
/// <see cref="Run{TFeature, TState}"/>, which times it, catches its exceptions and feeds its breaker.
/// </summary>
/// <param name="profiler">Where each feature's timing goes.</param>
/// <param name="clock">The game's time, seconds (the breakers' cooldowns).</param>
/// <param name="error">Reports a feature's exception (area, exception).</param>
/// <param name="warn">Reports a feature going off (area, message).</param>
/// <param name="note">For the journal only (area, message): each feature turning on or off, so a session shows what ran.</param>
public sealed class FeatureHost(SectionProfiler profiler, Func<double> clock, Action<string, Exception> error, Action<string, string> warn, Action<string, string>? note = null)
{
    private readonly List<Feature> features = [];

    /// <summary>The features, in the order they were added.</summary>
    public IReadOnlyList<Feature> Features => features;

    /// <summary>Adds <paramref name="feature"/>; a <paramref name="gated"/> one runs only while <see cref="Sync"/>'s gate is open.</summary>
    public T Add<T>(T feature, bool gated = false) where T : Feature
    {
        feature.Gated = gated;
        feature.Stats = profiler.Section(feature.Name);
        features.Add(feature);
        return feature;
    }

    /// <summary>Enables the features the settings want, that have not failed for good and, if gated, while the gate is open; disables the rest.</summary>
    public void Sync(ModSettings settings, bool gateOpen = true)
    {
        foreach (Feature feature in features)
        {
            bool wanted = feature.IsWanted(settings) && (gateOpen || !feature.Gated)
                && feature.Breaker.State != BreakerState.Tripped && feature.DisabledReason is null;
            if (wanted && !feature.Enabled)
            {
                Enable(feature);
            }
            else if (!wanted && feature.Enabled)
            {
                Disable(feature);
            }
        }
    }

    /// <summary>Clears every feature's failures so <see cref="Sync"/> retries them (console "barohaka reset").</summary>
    public void ResetFailures()
    {
        foreach (Feature feature in features)
        {
            feature.Breaker.Reset();
            feature.DisabledReason = null;
        }
    }

    /// <summary>Round cleanup for every enabled feature, even one its breaker pauses: skipping it would carry the old round over.</summary>
    public void RoundChanged()
    {
        foreach (Feature feature in features)
        {
            if (feature.Enabled)
            {
                Guard(feature, static f => f.OnRoundChanged());
            }
        }
    }

    /// <summary>Runs <paramref name="action"/> if <paramref name="feature"/> is enabled and its breaker allows it. Static lambda plus state: no closure per call.</summary>
    public void Run<TFeature, TState>(TFeature feature, TState state, Action<TFeature, TState> action) where TFeature : Feature
    {
        if (!feature.Enabled || !feature.Breaker.Allows(clock()))
        {
            return;
        }
        long start = Stopwatch.GetTimestamp();
        try
        {
            action(feature, state);
        }
        catch (Exception e)
        {
            Fail(feature, e);
        }
        Measured(feature, start);
    }

    /// <summary>Like <see cref="Run{TFeature, TState}"/> for calls that answer: false when the feature is off, paused or throws.</summary>
    public bool Ask<TFeature, TState>(TFeature feature, TState state, Func<TFeature, TState, bool> question) where TFeature : Feature
    {
        if (!feature.Enabled || !feature.Breaker.Allows(clock()))
        {
            return false;
        }
        long start = Stopwatch.GetTimestamp();
        bool answer = false;
        try
        {
            answer = question(feature, state);
        }
        catch (Exception e)
        {
            Fail(feature, e);
        }
        Measured(feature, start);
        return answer;
    }

    /// <summary>Records a failure that happened in a feature outside <see cref="Run{TFeature, TState}"/> (a widget's callback).</summary>
    public void ReportFailure(Feature feature, Exception e) => Fail(feature, e);

    /// <summary>Ends a game tick for the profiler: each feature's calls since the last one become one sample.</summary>
    public void EndTick()
    {
        foreach (Feature feature in features)
        {
            feature.Stats?.Commit();
        }
    }

    /// <summary>Disables every feature (the mod stopping).</summary>
    public void DisableAll()
    {
        foreach (Feature feature in features)
        {
            if (feature.Enabled)
            {
                Disable(feature);
            }
        }
    }

    private void Fail(Feature feature, Exception e)
    {
        error(feature.Name, e);
        if (feature.Breaker.RecordFailure(clock(), $"{e.GetType().Name}: {e.Message}") && feature.Breaker.State == BreakerState.Tripped)
        {
            feature.DisabledReason = $"stopped after repeated errors ({feature.Breaker.LastFailure})";
            warn(feature.Name, feature.DisabledReason);
            Disable(feature);
        }
        else if (feature.Breaker.State == BreakerState.Open && feature.Enabled)
        {
            Guard(feature, static f => f.OnPaused());
        }
    }

    /// <summary>One call's time.</summary>
    private static void Measured(Feature feature, long start) =>
        feature.Stats?.Accumulate((float)Stopwatch.GetElapsedTime(start).TotalMilliseconds);

    private void Enable(Feature feature)
    {
        try
        {
            feature.OnEnable();
            // Off, it heard no round change (the visor taken off, a death, a setting): it comes back to a clean round.
            feature.OnRoundChanged();
            feature.Enabled = true;
            note?.Invoke(feature.Name, "on");
        }
        catch (Exception e)
        {
            feature.DisabledReason = $"{e.GetType().Name}: {e.Message}";
            warn(feature.Name, $"could not start: {feature.DisabledReason}");
            Release(feature);
        }
    }

    private void Disable(Feature feature)
    {
        feature.Enabled = false;
        note?.Invoke(feature.Name, feature.DisabledReason is { } why ? $"off: {why}" : "off");
        Release(feature);
    }

    private void Release(Feature feature) => Guard(feature, static f => f.OnDisable());

    private void Guard(Feature feature, Action<Feature> step)
    {
        try
        {
            step(feature);
        }
        catch (Exception e)
        {
            error(feature.Name, e);
        }
    }
}
