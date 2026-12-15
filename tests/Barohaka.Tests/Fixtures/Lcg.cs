namespace Barohaka.Tests.Fixtures;

/// <summary>Deterministic pseudo-random numbers, so property tests repeat exactly.</summary>
public struct Lcg(uint seed)
{
    private uint state = seed == 0 ? 1u : seed;

    public float Next()
    {
        state = state * 1664525u + 1013904223u;
        return (state >> 8) / (float)(1 << 24);
    }

    public float Range(float min, float max) => min + (max - min) * Next();
}
