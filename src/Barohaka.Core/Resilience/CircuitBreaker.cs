namespace Barohaka.Core.Resilience;

/// <summary>State of a <see cref="CircuitBreaker"/>.</summary>
public enum BreakerState : byte
{
    /// <summary>Working normally.</summary>
    Closed,

    /// <summary>Paused after repeated failures; retried after the cooldown.</summary>
    Open,

    /// <summary>Failed too often this session; stays off until the game restarts.</summary>
    Tripped,
}

/// <summary>
/// Stops a feature that keeps throwing, so one broken path cannot spam errors or cost frames every tick.
/// <see cref="FailuresToOpen"/> failures inside <see cref="WindowSeconds"/> open it for <see cref="CooldownSeconds"/>;
/// opening <see cref="OpensToTrip"/> times trips it for the session. Time is passed in, never read from a clock.
/// </summary>
public sealed class CircuitBreaker
{
    /// <summary>Failures within the window that open the breaker.</summary>
    public const int FailuresToOpen = 3;

    /// <summary>Window in which failures are counted, seconds.</summary>
    public const double WindowSeconds = 10.0;

    /// <summary>Pause after opening, seconds.</summary>
    public const double CooldownSeconds = 5.0;

    /// <summary>Openings that trip the breaker for the session.</summary>
    public const int OpensToTrip = 3;

    private int failuresInWindow;
    private double windowStart = double.NegativeInfinity;
    private double openUntil;
    private int opens;

    /// <summary>Current state.</summary>
    public BreakerState State { get; private set; }

    /// <summary>The last failure message, for diagnostics.</summary>
    public string? LastFailure { get; private set; }

    /// <summary>True when the guarded work may run at <paramref name="now"/>.</summary>
    public bool Allows(double now)
    {
        if (State == BreakerState.Open && now >= openUntil)
        {
            State = BreakerState.Closed;
            failuresInWindow = 0;
        }
        return State == BreakerState.Closed;
    }

    /// <summary>Records a failure at <paramref name="now"/>. Returns true when this failure changed the state.</summary>
    public bool RecordFailure(double now, string message)
    {
        LastFailure = message;
        if (State != BreakerState.Closed)
        {
            return false;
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
        opens++;
        State = opens >= OpensToTrip ? BreakerState.Tripped : BreakerState.Open;
        openUntil = now + CooldownSeconds;
        return true;
    }

    /// <summary>Forgets every failure (new session or explicit reset by the player).</summary>
    public void Reset()
    {
        State = BreakerState.Closed;
        failuresInWindow = 0;
        opens = 0;
        windowStart = double.NegativeInfinity;
        LastFailure = null;
    }
}
