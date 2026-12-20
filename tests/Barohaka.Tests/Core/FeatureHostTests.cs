using Barohaka.Core.Diagnostics;
using Barohaka.Core.Resilience;
using Barohaka.Core.Runtime;
using Barohaka.Core.Settings;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class FeatureHostTests
{
    private sealed class Probe(string name, bool wanted = true) : Feature
    {
        public int Runs, RoundChanges, Disables, Pauses;
        public bool ThrowOnRun, ThrowOnEnable, ThrowOnDisable;

        public override string Name => name;

        public override bool IsWanted(ModSettings settings) => wanted;

        public void Run()
        {
            Runs++;
            if (ThrowOnRun)
            {
                throw new InvalidOperationException("boom");
            }
        }

        protected override void OnEnable()
        {
            if (ThrowOnEnable)
            {
                throw new InvalidOperationException("no device");
            }
        }

        protected override void OnDisable()
        {
            Disables++;
            if (ThrowOnDisable)
            {
                throw new InvalidOperationException("stuck");
            }
        }

        protected override void OnRoundChanged() => RoundChanges++;

        protected override void OnPaused() => Pauses++;
    }

    private static (FeatureHost Host, List<string> Errors, Func<double> Clock, Action<double> Set) Make()
    {
        double now = 0;
        var errors = new List<string>();
        var host = new FeatureHost(new SectionProfiler(), () => now, (area, e) => errors.Add($"{area}: {e.Message}"), (area, m) => errors.Add($"{area}: {m}"));
        return (host, errors, () => now, t => now = t);
    }

    [Test]
    public static void Notes_EachSwitch_AndNothingElse()
    {
        double now = 0;
        var notes = new List<string>();
        var host = new FeatureHost(new SectionProfiler(), () => now, (_, _) => { }, (_, _) => { }, (area, m) => notes.Add($"{area}: {m}"));
        var aim = host.Add(new Probe("aim"));
        host.Add(new Probe("map", wanted: false));
        host.Sync(new ModSettings());
        Check.Equal("aim: on", string.Join("|", notes));
        for (int i = 0; i < 61 * 60; i++)
        {
            host.Run(aim, 0, static (f, _) => f.Run());
            host.EndTick();
            now += 1.0 / 60;
        }
        Check.Equal("aim: on", string.Join("|", notes), "the timings stay with the console command");
        aim.ThrowOnRun = true;
        for (int i = 0; i < 200 && aim.Enabled; i++)
        {
            host.Run(aim, 0, static (f, _) => f.Run());
            now += CircuitBreaker.CooldownSeconds / 4;
        }
        Check.True(notes[^1].StartsWith("aim: paused", StringComparison.Ordinal), notes[^1]);
        Check.True(aim.Enabled, "paused by its breaker, never off");
    }

    [Test]
    public static void AFailingFeature_PausesAlone_AndComesBackByItself()
    {
        var (host, errors, _, set) = Make();
        var bad = host.Add(new Probe("bad") { ThrowOnRun = true });
        var good = host.Add(new Probe("good"));
        host.Sync(new ModSettings());
        double now = 0;
        for (int i = 0; i < 200; i++)
        {
            host.Run(bad, 0, static (f, _) => f.Run());
            host.Run(good, 0, static (f, _) => f.Run());
            now += CircuitBreaker.CooldownSeconds / 4;
            set(now);
        }
        Check.True(bad.Enabled && bad.DisabledReason is null, "paused, never off for good");
        Check.True(bad.Runs < 40, $"its pauses grow: it ran {bad.Runs} times in 200 ticks");
        Check.True(good.Enabled && good.Runs == 200, "the other kept running");
        Check.True(errors.Count > 0);
        bad.ThrowOnRun = false;
        host.RoundChanged();
        int before = bad.Runs;
        host.Run(bad, 0, static (f, _) => f.Run());
        Check.Equal(before + 1, bad.Runs, "a new round starts it with a clean slate");
    }

    [Test]
    public static void AnOpenedBreaker_TellsTheFeature_SoItCanGiveTheGameBackWhatItHolds()
    {
        var (host, _, _, _) = Make();
        var bad = host.Add(new Probe("bad") { ThrowOnRun = true });
        host.Sync(new ModSettings());
        for (int i = 0; i < CircuitBreaker.FailuresToOpen - 1; i++)
        {
            host.Run(bad, 0, static (f, _) => f.Run());
        }
        Check.Equal(0, bad.Pauses, "a failure or two: still running");
        host.Run(bad, 0, static (f, _) => f.Run());
        Check.Equal(1, bad.Pauses, "paused by its breaker");
        Check.True(bad.Enabled, "paused, not off");
    }

    [Test]
    public static void AThrowingStartOrRelease_IsContained()
    {
        var (host, errors, _, _) = Make();
        var broken = host.Add(new Probe("broken") { ThrowOnEnable = true });
        var stuck = host.Add(new Probe("stuck") { ThrowOnDisable = true });
        host.Sync(new ModSettings());
        Check.False(broken.Enabled);
        Check.True(broken.DisabledReason!.Contains("no device"));
        broken.ThrowOnEnable = false;
        host.RoundChanged();
        host.Sync(new ModSettings());
        Check.True(broken.Enabled, "a new round tries again what could not start");
        Check.True(stuck.Enabled);
        host.DisableAll();
        Check.False(stuck.Enabled, "off even though its release threw");
        Check.True(errors.Any(e => e.Contains("stuck")));
    }

    [Test]
    public static void AClosedGate_KeepsGatedFeaturesOff()
    {
        var (host, _, _, _) = Make();
        var gated = host.Add(new Probe("vision"), gated: true);
        var free = host.Add(new Probe("console"));
        host.Sync(new ModSettings(), gateOpen: false);
        Check.False(gated.Enabled);
        Check.True(free.Enabled);
        host.Sync(new ModSettings(), gateOpen: true);
        Check.True(gated.Enabled);
        host.Sync(new ModSettings(), gateOpen: false);
        Check.False(gated.Enabled);
        Check.Equal(1, gated.Disables);
    }

    [Test]
    public static void ARoundChange_ReachesAPausedFeature_AndAFreshEnable()
    {
        var (host, _, _, _) = Make();
        var paused = host.Add(new Probe("paused") { ThrowOnRun = true });
        host.Sync(new ModSettings());
        Check.Equal(1, paused.RoundChanges, "enabling starts from a clean round");
        for (int i = 0; i < CircuitBreaker.FailuresToOpen; i++)
        {
            host.Run(paused, 0, static (f, _) => f.Run());
        }
        host.Run(paused, 0, static (f, _) => f.Run());
        Check.Equal(CircuitBreaker.FailuresToOpen, paused.Runs, "its breaker holds it");
        host.RoundChanged();
        Check.Equal(2, paused.RoundChanges, "the round still reaches it");
    }

    [Test]
    public static void Ask_GivesTheAnswer_AndFalseWhenOff_WithoutAllocating()
    {
        var (host, _, _, _) = Make();
        var on = host.Add(new Probe("on"));
        var off = host.Add(new Probe("off", wanted: false));
        host.Sync(new ModSettings());
        Check.True(host.Ask(on, 3, static (_, n) => n == 3));
        Check.False(host.Ask(off, 3, static (_, n) => n == 3), "an off feature answers no");
        Func<Probe, int, bool> question = static (_, n) => n > 50;
        host.Ask(on, 0, question);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            host.Ask(on, i, question);
        }
        Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Test]
    public static void Shutdown_RunsEveryStep_EvenAfterAFailure()
    {
        var done = new List<string>();
        var failed = new List<string>();
        Shutdown.Run((step, e) => failed.Add(step),
            ("features", () => done.Add("features")),
            ("patches", () => throw new InvalidOperationException("x")),
            ("command", () => done.Add("command")));
        Check.Equal("features,command", string.Join(",", done));
        Check.Equal("patches", string.Join(",", failed));
    }
}
