namespace Barohaka.Core.Resilience;

/// <summary>Lets one event through per interval and counts the ones it held back.</summary>
public sealed class RateLimiter(double intervalSeconds)
{
    private double next = double.NegativeInfinity;

    /// <summary>Events dropped since the last one let through.</summary>
    public int Suppressed { get; private set; }

    /// <summary>True when an event at <paramref name="now"/> may pass. Resets <see cref="Suppressed"/> when it does.</summary>
    public bool TryPass(double now, out int suppressedBefore)
    {
        suppressedBefore = 0;
        if (now < next)
        {
            Suppressed++;
            return false;
        }
        suppressedBefore = Suppressed;
        Suppressed = 0;
        next = now + intervalSeconds;
        return true;
    }
}
