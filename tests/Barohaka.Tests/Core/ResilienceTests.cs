using Barohaka.Core.Resilience;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class ResilienceTests
{
    [Test]
    public static void Breaker_OpensThenTripsForTheSession()
    {
        var breaker = new CircuitBreaker();
        double now = 0;
        for (int open = 1; open <= CircuitBreaker.OpensToTrip; open++)
        {
            for (int failure = 0; failure < CircuitBreaker.FailuresToOpen; failure++)
            {
                Check.True(breaker.Allows(now));
                breaker.RecordFailure(now, "boom");
            }
            Check.False(breaker.Allows(now));
            now += CircuitBreaker.CooldownSeconds + 0.1;
        }
        Check.Equal(BreakerState.Tripped, breaker.State);
        Check.False(breaker.Allows(now + 1000));
        breaker.Reset();
        Check.True(breaker.Allows(now));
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
