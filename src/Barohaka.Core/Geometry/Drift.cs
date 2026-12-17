using System.Numerics;

namespace Barohaka.Core.Geometry;

/// <summary>A drifting speck inside a unit disc: where it is (screen orientation, Y down), how visible, and its size, 0–1.</summary>
public readonly record struct Speck(Vector2 Offset, float Alpha, float Size);

/// <summary>A ripple of a current: where it is in the current's frame (along the flow, across it) and how visible.</summary>
public readonly record struct Ripple(float Along, float Across, float Alpha);

/// <summary>
/// The quiet motion that fills a zone on the maps: specks of spores that drift up and fade, and ripples that run with a
/// current. Pure functions of the index and the time, so a zone looks the same from frame to frame without state, and
/// each speck or ripple moves without jumps (each appears and leaves at zero visibility).
/// </summary>
public static class Drift
{
    /// <summary>Shortest and longest life of a speck, seconds.</summary>
    public const float SpeckLifeMin = 5f, SpeckLifeMax = 9f;

    /// <summary>How far a speck drifts over its life, in zone radii.</summary>
    public const float SpeckTravel = 0.12f;

    /// <summary>Specks start within this fraction of the radius, so their drift stays inside the zone.</summary>
    public const float SpeckReach = 1f - SpeckTravel;

    /// <summary>A value in [0, 1) from two integers, the same for the same pair.</summary>
    public static float Hash(int a, int b)
    {
        unchecked
        {
            uint h = (uint)a * 0x9E3779B1u ^ (uint)b * 0x85EBCA77u;
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            h *= 0x297A2D39u;
            h ^= h >> 15;
            return (h >> 8) / 16777216f;
        }
    }

    /// <summary>
    /// Speck <paramref name="index"/> of a zone at <paramref name="time"/> seconds: it appears at a place of its own in the
    /// disc, drifts mostly upward by <see cref="SpeckTravel"/> radii while it fades in and out, then appears elsewhere.
    /// </summary>
    public static Speck Spore(int index, double time)
    {
        float life = SpeckLifeMin + (SpeckLifeMax - SpeckLifeMin) * Hash(index, 1);
        double age = time / life + Hash(index, 2);
        int cycle = (int)Math.Floor(age);
        float phase = (float)(age - cycle);
        int seed = index * 7919 + cycle;
        float angle = MathF.Tau * Hash(seed, 3);
        float reach = SpeckReach * MathF.Sqrt(Hash(seed, 4));
        Vector2 start = new(MathF.Cos(angle) * reach, MathF.Sin(angle) * reach);
        float heading = MathF.PI * (1.25f + 0.5f * Hash(seed, 5)); // between up-left and up-right on screen
        Vector2 drift = new Vector2(MathF.Cos(heading), MathF.Sin(heading)) * SpeckTravel;
        return new Speck(start + drift * phase, MathF.Sin(MathF.PI * phase), Hash(seed, 6));
    }

    /// <summary>How many specks a zone of <paramref name="areaPixels"/> on screen gets: sparse, and never more than 70.</summary>
    public static int SporeCount(float areaPixels) => Math.Clamp((int)(areaPixels / 1100f), 6, 70);

    /// <summary>
    /// Ripple <paramref name="column"/>, <paramref name="row"/> of a current: rows <paramref name="spacing"/> apart along the
    /// flow, shifted half a step on odd rows, all running with it by <paramref name="travel"/> spacings. Its visibility
    /// falls to nothing at the zone's edge (<paramref name="radius"/>, same units) and twinkles slowly by the ripple's
    /// own identity, which stays the same while it runs.
    /// </summary>
    public static Ripple Wave(int column, int row, float spacing, float rowSpacing, float radius, double travel)
    {
        double shift = travel + ((row & 1) == 0 ? 0.0 : 0.5);
        int passed = (int)Math.Floor(shift);
        float phase = (float)(shift - passed);
        float along = (column + phase) * spacing;
        float across = row * rowSpacing;
        float rho = MathF.Sqrt(along * along + across * across) / radius;
        if (rho >= 0.95f)
        {
            return new Ripple(along, across, 0f);
        }
        float edge = 1f - rho * rho / (0.95f * 0.95f);
        int identity = column - passed;
        float twinkle = 0.65f + 0.35f * MathF.Sin((float)(travel * 0.9) + MathF.Tau * Hash(identity, row + 101));
        return new Ripple(along, across, edge * twinkle);
    }
}
