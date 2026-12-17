namespace Barohaka.Core.Combat;

/// <summary>
/// A fused explosive (a hand grenade): once armed, an effect on the item burns its condition at a rate a second until it
/// breaks, and breaking sets off its explosion. A frag grenade burns 24 a second from 99: about four seconds.
/// </summary>
public static class FuseRules
{
    /// <summary>A fuse this long or longer pulses slowest, seconds.</summary>
    public const float CalmSeconds = 4f;

    /// <summary>Seconds until it bursts.</summary>
    public static float Remaining(float condition, float rate) => MathF.Max(condition, 0f) / rate;

    /// <summary>How far the burst reaches: its quality and the thrower's talents widen it (Explosion.Explode).</summary>
    public static float Reach(float baseReach, float quality, float thrower) => baseReach * (1f + quality) * (1f + thrower);

    /// <summary>How fast the warning pulses, radians a second: calm at four seconds and up, three times faster at the end.</summary>
    public static float PulseRate(float secondsLeft) => 5f + 10f * Math.Clamp(1f - secondsLeft / CalmSeconds, 0f, 1f);
}
