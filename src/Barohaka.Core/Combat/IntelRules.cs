namespace Barohaka.Core.Combat;

/// <summary>The visor's intelligence on armed detonators: their battery is the timer (it drains a unit a second; at zero the detonator fires).</summary>
public static class IntelRules
{
    /// <summary>A battery past this is no timer (a plain detonator holds the float's maximum until armed), seconds.</summary>
    public const float MaxTimerSeconds = 3600f;

    /// <summary>Seconds left on an armed detonator, or null when its battery is no timer.</summary>
    public static float? TimerSeconds(float charge) => charge < MaxTimerSeconds ? MathF.Max(charge, 0f) : null;

    /// <summary>How fast the blast's ring beats: once a second, twice under ten seconds, four times under three; armed with no timer, once.</summary>
    public static float BeatsPerSecond(float? secondsLeft) => (secondsLeft ?? 10f) switch
    {
        < 3f => 4f,
        < 10f => 2f,
        _ => 1f,
    };
}
