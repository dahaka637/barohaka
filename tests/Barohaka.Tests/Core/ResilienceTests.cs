using Barohaka.Core.Resilience;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class ResilienceTests
{
    [Test]
    public static void Breaker_PausesLongerEachTime_AndNeverForGood()
    {
        var breaker = new CircuitBreaker();
        double now = 0, pause = CircuitBreaker.CooldownSeconds;
        for (int open = 1; open <= 10; open++)
        {
            Fail(breaker, now);
            Check.Equal(BreakerState.Open, breaker.State);
            Check.False(breaker.Allows(now + pause - 0.01), $"pause {open} lasts {pause} s");
            now += pause;
            Check.True(breaker.Allows(now), $"back by itself after pause {open}");
            pause = Math.Min(pause * 2, CircuitBreaker.MaxCooldownSeconds);
        }
        Check.Equal(CircuitBreaker.MaxCooldownSeconds, pause, "the pause stops growing at its longest");
    }

    [Test]
    public static void Breaker_AQuietSpell_ForgivesThePast()
    {
        var breaker = new CircuitBreaker();
        Fail(breaker, 0);
        Check.True(breaker.Allows(CircuitBreaker.CooldownSeconds));
        Fail(breaker, CircuitBreaker.CooldownSeconds);
        Check.False(breaker.Allows(CircuitBreaker.CooldownSeconds * 3 - 0.01), "the second pause is twice the first");
        double later = CircuitBreaker.CooldownSeconds * 3 + CircuitBreaker.QuietSeconds;
        Check.True(breaker.Allows(later));
        Fail(breaker, later);
        Check.True(breaker.Allows(later + CircuitBreaker.CooldownSeconds), "after a quiet spell the pause is short again");
    }

    private static void Fail(CircuitBreaker breaker, double now)
    {
        for (int failure = 0; failure < CircuitBreaker.FailuresToOpen; failure++)
        {
            Check.True(breaker.Allows(now));
            breaker.RecordFailure(now, "boom");
        }
    }

    [Test]
    public static void RateLimiter_CountsWhatItHolds()
    {
        var limiter = new RateLimiter(5);
        Check.True(limiter.TryPass(0, out _));
        Check.False(limiter.TryPass(1, out _));
        Check.False(limiter.TryPass(2, out _));
        Check.True(limiter.TryPass(6, out int suppressed));
        Check.Equal(2, suppressed);
    }
}
