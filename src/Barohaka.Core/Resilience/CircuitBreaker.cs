namespace Barohaka.Core.Resilience;

/// <summary>State of a <see cref="CircuitBreaker"/>.</summary>
public enum BreakerState : byte
{
    /// <summary>Working normally.</summary>
    Closed,

    /// <summary>Paused after repeated failures; working again by itself after the pause.</summary>
    Open,
}

/// <summary>
/// Stops a feature that keeps throwing, so one broken path cannot spam errors or cost frames every tick, and brings it
/// back by itself: <see cref="FailuresToOpen"/> failures inside <see cref="WindowSeconds"/> pause it, for
/// <see cref="CooldownSeconds"/> the first time and twice as long each time after, up to <see cref="MaxCooldownSeconds"/>;
/// <see cref="QuietSeconds"/> working without a pause forgive the past. Never off for good: nothing for the player to
/// reset. Time is passed in, never read from a clock.
/// </summary>
public sealed class CircuitBreaker
{
    /// <summary>Failures within the window that pause it.</summary>
    public const int FailuresToOpen = 3;

    /// <summary>Window in which failures are counted, seconds.</summary>
    public const double WindowSeconds = 10.0;

    /// <summary>The first pause, and the longest any grows to, seconds.</summary>
    public const double CooldownSeconds = 5.0, MaxCooldownSeconds = 300.0;

    /// <summary>Working this long since its last pause, the breaker forgets its pauses: the next is short again.</summary>
    public const double QuietSeconds = 120.0;

    private int failuresInWindow;
    private double windowStart = double.NegativeInfinity;
    private double openUntil, closedAt;
    private int opens;

    /// <summary>Current state.</summary>
    public BreakerState State { get; private set; }

    /// <summary>The last failure message, for diagnostics.</summary>
    public string? LastFailure { get; private set; }

    /// <summary>How long the current (or last) pause lasts, seconds.</summary>
    public double Pause { get; private set; }

    /// <summary>True when the guarded work may run at <paramref name="now"/>.</summary>
    public bool Allows(double now)
    {
        if (State == BreakerState.Open && now >= openUntil)
        {
            State = BreakerState.Closed;
            failuresInWindow = 0;
            closedAt = openUntil; // the quiet spell counts from the pause's end, however late it was asked
        }
        return State == BreakerState.Closed;
    }

    /// <summary>Records a failure at <paramref name="now"/>. Returns true when this failure paused it.</summary>
    public bool RecordFailure(double now, string message)
    {
        LastFailure = message;
        if (State != BreakerState.Closed)
        {
            return false;
        }
        if (opens > 0 && now - closedAt >= QuietSeconds)
        {
            opens = 0;
        }
        if (now - windowStart > WindowSeconds)
        {
            windowStart = now;
            failuresInWindow = 0;
        }
        if (++failuresInWindow < FailuresToOpen)
        {
            return false;
        }
        Pause = Math.Min(CooldownSeconds * Math.Pow(2, opens), MaxCooldownSeconds);
        opens++;
        State = BreakerState.Open;
        openUntil = now + Pause;
        return true;
    }

    /// <summary>Forgets every failure (a new round, or the console's reset).</summary>
    public void Reset()
    {
        State = BreakerState.Closed;
        failuresInWindow = 0;
        opens = 0;
        windowStart = double.NegativeInfinity;
        LastFailure = null;
    }
}
