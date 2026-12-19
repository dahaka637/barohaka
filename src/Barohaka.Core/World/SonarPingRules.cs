using System.Numerics;

namespace Barohaka.Core.World;

/// <summary>
/// An opening to the sea met walking a swimmer's rooms (joined by open passages), as Real Sonar reads it, heights in the
/// submarine's frame: its lower edge (the gap's top less its size), how open it is (0 to 1), the water surface of the
/// room it opens from, and whether the rooms walked so far were flooded enough (<see cref="SonarPingRules.FloodedSoFar"/>).
/// </summary>
public readonly record struct SeaOpening(float Bottom, float Open, float Surface, bool Flooded);

/// <summary>
/// An active sonar's ping as the Real Sonar mod makes it hurt, with its default settings (its pathToBreach, sonarPing and
/// inDirectionalSector): it hits whoever is in the water within the sonar's range, harder the nearer; inside a submarine
/// only water reaching the sea through an open breach. Also how the map draws it: a wave moving evenly out to the range,
/// exposed water glowing as the wave passes.
/// </summary>
public static class SonarPingRules
{
    /// <summary>A breach lets the ping in from this much open.</summary>
    public const float BreachOpen = 0.4f;

    /// <summary>A directional ping's cone, degrees to each side, and its weight within and outside it.</summary>
    public const float ConeDegrees = 15f, InCone = 1.5f, OutOfCone = 0.6f;

    /// <summary>How long the drawn wave takes to reach the range, and how long exposed water glows after it passed, seconds.</summary>
    public const float WaveSeconds = 1.6f, GlowSeconds = 0.9f;

    /// <summary>
    /// The height above which a swimmer's water is hit, from the openings met walking from its room: null when it is
    /// sealed from the sea (no breach at least <see cref="BreachOpen"/> open with the water above its lower edge), all of
    /// it when such a breach was met with the rooms so far flooded, else the water above the lowest such breach.
    /// </summary>
    public static float? HitAbove(ReadOnlySpan<SeaOpening> openings)
    {
        float lowest = float.PositiveInfinity;
        foreach (SeaOpening opening in openings)
        {
            if (opening.Open >= BreachOpen && opening.Surface > opening.Bottom)
            {
                lowest = MathF.Min(lowest, opening.Flooded ? float.NegativeInfinity : opening.Bottom);
            }
        }
        return float.IsPositiveInfinity(lowest) ? null : lowest;
    }

    /// <summary>
    /// Real Sonar's "most rooms flooded" as it walks: all but one of the rooms walked so far (the swimmer's first) are at
    /// least half full; in the swimmer's own room it always holds.
    /// </summary>
    public static bool FloodedSoFar(int flooded, int walked) => flooded >= walked - 1;

    /// <summary>
    /// Water a human is in, display units: deeper than this over the floor (the game's Ragdoll: 0.8 of the head's height,
    /// 1.5 m for a human), or a room nearly full of it; shallower, one stands in it and the ping passes by.
    /// </summary>
    public const float SwimDepth = 120f;

    /// <summary>Whether water this deep in a room this high is water one is in (<see cref="SwimDepth"/>).</summary>
    public static bool Swims(float depth, float height) => depth >= SwimDepth || depth >= height * 0.95f;

    /// <summary>How hard the ping hits at a distance from the sonar, 1 at it to 0 at its range.</summary>
    public static float Strength(float distance, float range) => range <= 0f ? 0f : Math.Clamp(1f - distance / range, 0f, 1f);

    /// <summary>
    /// A directional ping's weight toward <paramref name="offset"/> from the pinging submarine's centre, Real Sonar's way
    /// (Y up): the offset's angle in [0, 360) against the direction's in (-180, 180], within <see cref="ConeDegrees"/> of
    /// it or of it plus 360. Pointing below the horizon that wedge is wider than the cone the game draws; it is what hurts.
    /// </summary>
    public static float Cone(Vector2 offset, Vector2 direction)
    {
        float theta = MathF.Atan2(direction.Y, direction.X) * 180f / MathF.PI, angle = MathF.Atan2(offset.Y, offset.X) * 180f / MathF.PI;
        if (angle < 0f)
        {
            angle += 360f;
        }
        float difference = MathF.Abs(angle - theta);
        return difference <= ConeDegrees || difference >= 360f - ConeDegrees ? InCone : OutOfCone;
    }

    /// <summary>How far the drawn wave has gone at an age, seconds.</summary>
    public static float Front(float age, float range) => range * Math.Clamp(age / WaveSeconds, 0f, 1f);

    /// <summary>How bright exposed water at a distance glows at an age: nothing until the wave reaches it, then the ping's strength there, fading.</summary>
    public static float Glow(float distance, float range, float age)
    {
        if (range <= 0f)
        {
            return 0f;
        }
        float since = age - distance / range * WaveSeconds;
        return since < 0f || since > GlowSeconds ? 0f : Strength(distance, range) * (1f - since / GlowSeconds);
    }
}
