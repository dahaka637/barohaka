using System.Diagnostics;
using Barohaka.Core.Diagnostics;
using Barohaka.Core.Resilience;
using Barohaka.Core.Settings;
using Barohaka.Diagnostics;
using Barotrauma;

namespace Barohaka.Runtime;

/// <summary>
/// Owns the modules: enables and disables them from the settings, and runs every call into a module through
/// <see cref="Run{TState}"/>, which times it, catches its exceptions and feeds its circuit breaker.
/// </summary>
internal sealed class ModuleHost
{
    private readonly List<Module> modules = [];

    public ModuleHost(SectionProfiler profiler) => Profiler = profiler;

    public SectionProfiler Profiler { get; }

    public IReadOnlyList<Module> Modules => modules;

    /// <summary>Adds <paramref name="module"/>; a <paramref name="gated"/> one runs only while <see cref="Sync"/>'s gate is open.</summary>
    public T Add<T>(T module, bool gated = false) where T : Module
    {
        module.Gated = gated;
        module.Stats = Profiler.Section(module.Name);
        modules.Add(module);
        return module;
    }

    /// <summary>
    /// Enables the modules the settings want, that have not failed for good and, if gated, while <paramref name="gateOpen"/>;
    /// disables the others.
    /// </summary>
    public void Sync(BarohakaSettings settings, bool gateOpen = true)
    {
        foreach (Module module in modules)
        {
            bool wanted = module.IsWanted(settings) && (gateOpen || !module.Gated) && module.Breaker.State != BreakerState.Tripped && module.DisabledReason is null;
            if (wanted && !module.Enabled)
            {
                Enable(module);
            }
            else if (!wanted && module.Enabled)
            {
                Disable(module);
            }
        }
    }

    /// <summary>Clears the failures of every module so <see cref="Sync"/> retries them (console "barohaka reset").</summary>
    public void ResetFailures()
    {
        foreach (Module module in modules)
        {
            module.Breaker.Reset();
            module.DisabledReason = null;
        }
    }

    /// <summary>
    /// Round cleanup for every enabled module, even one paused by its breaker: skipping it would carry the old round's
    /// state over. Guarded like any call into a module.
    /// </summary>
    public void RoundChanged()
    {
        foreach (Module module in modules)
        {
            if (!module.Enabled)
            {
                continue;
            }
            try
            {
                module.OnRoundChanged();
            }
            catch (Exception e)
            {
                ReportFailure(module, e);
            }
        }
    }

    /// <summary>Like <see cref="Run{TState}"/> for calls that answer: false when the module is off, paused or throws.</summary>
    public bool Ask<TState>(Module module, TState state, Func<Module, TState, bool> question)
    {
        if (!module.Enabled || !module.Breaker.Allows(Timing.TotalTime))
        {
            return false;
        }
        long start = Stopwatch.GetTimestamp();
        bool answer = false;
        try
        {
            answer = question(module, state);
        }
        catch (Exception e)
        {
            ReportFailure(module, e);
        }
        module.Stats?.Accumulate((float)Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        return answer;
    }

    /// <summary>Ends a game tick for the profiler: each module's calls since the last one become one sample.</summary>
    public void EndTick()
    {
        foreach (Module module in modules)
        {
            module.Stats?.Commit();
        }
    }

    public void DisableAll()
    {
        foreach (Module module in modules)
        {
            if (module.Enabled)
            {
                Disable(module);
            }
        }
    }

    /// <summary>
    /// Runs <paramref name="action"/> on <paramref name="module"/> if it is enabled and its breaker allows it. The static
    /// lambda plus explicit state keep the per-frame path free of closure allocations.
    /// </summary>
    public void Run<TState>(Module module, TState state, Action<Module, TState> action)
    {
        if (!module.Enabled || !module.Breaker.Allows(Timing.TotalTime))
        {
            return;
        }
        long start = Stopwatch.GetTimestamp();
        try
        {
            action(module, state);
        }
        catch (Exception e)
        {
            Fail(module, e);
        }
        module.Stats?.Accumulate((float)Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }

    /// <summary>Records a failure that happened in a module outside <see cref="Run{TState}"/> (e.g. a widget callback).</summary>
    public void ReportFailure(Module module, Exception e) => Fail(module, e);

    private void Fail(Module module, Exception e)
    {
        Log.Error(module.Name, e);
        if (module.Breaker.RecordFailure(Timing.TotalTime, $"{e.GetType().Name}: {e.Message}") && module.Breaker.State == BreakerState.Tripped)
        {
            module.DisabledReason = $"stopped after repeated errors ({module.Breaker.LastFailure})";
            Log.Warn(module.Name, module.DisabledReason);
            Disable(module);
        }
    }

    private static void Enable(Module module)
    {
        try
        {
            module.OnEnable();
            // Off, it heard no round change (the headset taken off, a death, a setting): it comes back to a clean round.
            module.OnRoundChanged();
            module.Enabled = true;
        }
        catch (Exception e)
        {
            module.DisabledReason = $"{e.GetType().Name}: {e.Message}";
            Log.Error(module.Name, $"could not start: {module.DisabledReason}");
            SafeDisable(module);
        }
    }

    private static void Disable(Module module)
    {
        module.Enabled = false;
        SafeDisable(module);
    }

    private static void SafeDisable(Module module)
    {
        try
        {
            module.OnDisable();
        }
        catch (Exception e)
        {
            Log.Error(module.Name, $"failed to release: {e.GetType().Name}: {e.Message}");
        }
    }
}
