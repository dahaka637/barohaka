using System.Numerics;

namespace Barohaka.Tests.Simulation;

/// <summary>What a turret meets: creatures (1 m across the body unless said) still, crossing, closing, circling, zigzagging.</summary>
internal static class Targets
{
    /// <summary>Hanging still at 30 m.</summary>
    public static readonly Scenario Still = new("still", _ => new Vector2(30f, 4f));

    /// <summary>Crossing the turret's line at 30 m, 6 m/s.</summary>
    public static readonly Scenario Crossing = new("crossing", t => new Vector2(30f, -18f + 6f * t));

    /// <summary>Crossing faster and closer: 20 m, 10 m/s.</summary>
    public static readonly Scenario FastCrossing = new("fast crossing", t => new Vector2(20f, -30f + 10f * t), Seconds: 6f);

    /// <summary>Coming straight in from 45 m at 5 m/s, stopping at 12 m.</summary>
    public static readonly Scenario Closing = new("closing", t => new Vector2(MathF.Max(45f - 5f * t, 12f), 6f));

    /// <summary>Circling 8 m around a point 32 m out, 6 m/s.</summary>
    public static readonly Scenario Circling = new("circling", t => new Vector2(32f, 0f) + 8f * new Vector2(MathF.Cos(0.75f * t), MathF.Sin(0.75f * t)));

    /// <summary>Zigzagging across at 30 m: 6 m/s, turning back every 1.2 s.</summary>
    public static readonly Scenario Zigzag = new("zigzag", t => new Vector2(30f, Triangle(t, 1.2f) * 6f));

    /// <summary>Crossing at 48 m: past the turret's own AI range (35 m), inside the visor's (52.5 m).</summary>
    public static readonly Scenario FarCrossing = new("far crossing", t => new Vector2(48f, -18f + 6f * t), HitRadius: 1.5f);

    /// <summary>Crossing at 30 m while the own submarine moves across at 3 m/s.</summary>
    public static readonly Scenario FromAMovingSub = new("from a moving sub", t => new Vector2(30f, -18f + 6f * t), Carrier: new Vector2(0f, -3f));

    /// <summary>Crossing at 30 m, its limb swinging as hard as the roughest tenth of real creatures.</summary>
    public static readonly Scenario RoughCrossing = new("rough crossing", t => new Vector2(30f, -18f + 6f * t), Wiggle: Scenario.RoughWiggle);

    /// <summary>Hanging still at 30 m, swinging as hard.</summary>
    public static readonly Scenario RoughStill = new("rough still", _ => new Vector2(30f, 4f), Wiggle: Scenario.RoughWiggle);

    public static readonly Scenario[] All = [Still, Crossing, FastCrossing, Closing, Circling, Zigzag, FarCrossing, FromAMovingSub, RoughCrossing, RoughStill];

    /// <summary>Distance travelled back and forth, turning every <paramref name="half"/> seconds (unit speed).</summary>
    private static float Triangle(float t, float half)
    {
        float phase = t % (2f * half);
        return phase < half ? phase - half / 2f : 1.5f * half - phase;
    }
}
