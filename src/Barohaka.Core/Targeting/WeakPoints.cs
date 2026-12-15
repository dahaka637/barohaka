using System.Numerics;
using Barohaka.Core.Mathematics;

namespace Barohaka.Core.Targeting;

/// <summary>
/// One collidable part of a creature as a capsule (a segment swept by a radius), sim units, with the damage a round does
/// when it strikes this part first, relative to a plain hit (armor, weak spots and vitality already folded in).
/// <c>Id</c> is a stable identity chosen by the caller (the limb's index), so a choice survives between evaluations;
/// <c>Axis</c> is the unit direction of the capsule's segment (any unit vector when <c>HalfLength</c> is 0).
/// </summary>
public readonly record struct BodyPart(int Id, Vector2 Center, Vector2 Axis, float HalfLength, float Radius, float Multiplier);

/// <summary>
/// Where shots aimed at one point land across the path, at the target's distance, sim units: the weapon's spread and the
/// round's, each uniform as the game draws them (a fixed pool of values evenly spread over ±½ the spread angle,
/// <c>Projectile.GetSpreadFromPool</c>), plus a normal error for what the prediction cannot know (the target's
/// manoeuvres and animation, the aim's own jitter).
/// </summary>
/// <param name="LauncherHalf">Half the width the weapon's spread covers there.</param>
/// <param name="RoundHalf">Half the width the round's own spread covers there.</param>
/// <param name="Sigma">Standard deviation of the normal error.</param>
public readonly record struct Scatter(float LauncherHalf, float RoundHalf, float Sigma)
{
    /// <summary>
    /// The scatter at <paramref name="distance"/> (sim units) of a weapon and a round spreading over the given full
    /// angles (radians), with the error of a prediction <paramref name="flightTime"/> seconds ahead of a target moving at
    /// <paramref name="targetSpeed"/> (sim/s): a floor for animation and noise, a little angular jitter, and a share of
    /// the target's travel while the round flies.
    /// </summary>
    public static Scatter At(float distance, float launcherSpread, float roundSpread, float flightTime, float targetSpeed)
    {
        distance = float.IsFinite(distance) ? MathF.Max(distance, 0f) : 0f;
        float sigma = 0.08f + 0.003f * distance + 0.1f * MathF.Max(flightTime, 0f) * MathF.Max(targetSpeed, 0f);
        return new Scatter(Half(launcherSpread), Half(roundSpread), float.IsFinite(sigma) ? sigma : 0.08f);

        float Half(float spread) => float.IsFinite(spread) ? distance * MathF.Tan(Math.Clamp(spread, 0f, 3f) / 2f) : 0f;
    }
}

/// <summary>
/// Where to aim on a body: the centre of part <see cref="Part"/> moved <see cref="Offset"/> sim units across the path
/// (along its left normal), the expected damage multiplier of a round aimed there, and the chance it strikes the body at
/// all.
/// </summary>
public readonly record struct AimChoice(int Part, float Offset, float Expected, float HitChance);

/// <summary>
/// Chooses where on a creature to aim (docs/03-aim-model.md §10), as a point anywhere across the body, not only a part's
/// centre. Every round crosses the target along nearly the same direction, so what matters is where across that path it
/// passes: the body is read as a profile (at each offset across the path, the part a round meets first and what it does
/// there, armor and parts covering others included), and the scatter of rounds aimed at a point is laid over it. The
/// point chosen gives the most expected damage, each share of rounds that misses the body costing a little more (see
/// <see cref="MissCost"/>). A precise shot goes for the weak spot (a person's head, x2); as the spread or the distance
/// grows the aim slides to where more rounds land (the neck and upper chest catch the head and the torso), and with a
/// wild weapon to the centre of mass. The choice is sticky: elsewhere on the body must be clearly better to take over,
/// while the best point near the current one is followed as the body moves.
/// </summary>
public sealed class WeakPointSelector
{
    /// <summary>
    /// Each share of rounds that misses the body costs this much of the expected damage, on top of the damage it does not
    /// do: misses waste ammunition and time, so between two points of nearly equal damage the one that hits more wins.
    /// </summary>
    public const float MissCost = 0.3f;

    /// <summary>How much better (ratio) a point elsewhere on the body must score to take over.</summary>
    public const float SwitchMargin = 1.1f;

    /// <summary>How far across the path (sim units) the aim follows the best point near it without a switch.</summary>
    public const float FollowReach = 0.15f;

    /// <summary>A point near the current one is taken only when this much better (ratio): no drifting on noise.</summary>
    private const float FollowGain = 1.01f;

    /// <summary>The current anchor part is kept while the aim point lies within its reach plus this (sim units).</summary>
    private const float AnchorSlack = 0.05f;

    /// <summary>Cells across the profile at most, and the finest cell, sim units.</summary>
    private const int MaxCells = 256;
    private const float MinCell = 0.005f;

    /// <summary>The current choice; <c>Part</c> is -1 before the first one.</summary>
    public AimChoice Current { get; private set; } = new(-1, 0f, 0f, 0f);

    /// <summary>Forgets the choice (new target, lock released).</summary>
    public void Reset() => Current = new AimChoice(-1, 0f, 0f, 0f);

    /// <summary>
    /// Chooses where to aim for rounds travelling along <paramref name="direction"/> with <paramref name="scatter"/>.
    /// <paramref name="fallback"/> is the body's main part: the profile's origin, and the answer (its centre) when nothing
    /// can be scored.
    /// </summary>
    public AimChoice Choose(ReadOnlySpan<BodyPart> parts, Vector2 direction, in Scatter scatter, int fallback)
    {
        int main = IndexOf(parts, fallback);
        if (parts.IsEmpty || main < 0 || !Vectors.IsFinite(direction) || direction.LengthSquared() < 1e-12f
            || !float.IsFinite(scatter.LauncherHalf + scatter.RoundHalf + scatter.Sigma))
        {
            Reset();
            return new AimChoice(fallback, 0f, 0f, 0f);
        }
        direction = Vector2.Normalize(direction);
        var across = new Vector2(-direction.Y, direction.X);
        Vector2 origin = parts[main].Center;

        // The body's extent across the path.
        float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
        foreach (BodyPart part in parts)
        {
            float centre = Vector2.Dot(part.Center - origin, across), half = Reach(part, across);
            lo = MathF.Min(lo, centre - half);
            hi = MathF.Max(hi, centre + half);
        }
        float spread = MathF.Max(scatter.LauncherHalf, 0f) + MathF.Max(scatter.RoundHalf, 0f) + 3f * MathF.Max(scatter.Sigma, 0f);
        float span = hi - lo + 2f * spread;
        if (!(hi > lo) || !float.IsFinite(span))
        {
            Reset();
            return new AimChoice(fallback, 0f, 0f, 0f);
        }
        float cell = MathF.Max(span / (MaxCells - 1), MinCell);
        int cells = Math.Min((int)MathF.Ceiling(span / cell) + 1, MaxCells);
        float start = lo - spread;

        // The profile: what a round crossing the path's line at each offset strikes first, and what it does there.
        Span<float> damage = stackalloc float[MaxCells];
        Span<float> struck = stackalloc float[MaxCells];
        Span<short> partAt = stackalloc short[MaxCells];
        for (int c = 0; c < cells; c++)
        {
            int hit = FirstHit(parts, origin + across * (start + c * cell), direction);
            partAt[c] = (short)hit;
            damage[c] = hit >= 0 ? MathF.Max(parts[hit].Multiplier, 0f) : 0f;
            struck[c] = hit >= 0 ? 1f : 0f;
        }

        // The scatter laid over the profile at every aim point on the body: expected damage and hit chance.
        Span<float> kernel = stackalloc float[2 * MaxCells + 1];
        int centre0 = Kernel(scatter, cell, kernel, out int length);
        int first = Math.Clamp((int)MathF.Ceiling((lo - start) / cell), 0, cells - 1);
        int last = Math.Clamp((int)MathF.Floor((hi - start) / cell), first, cells - 1);
        Span<float> expected = stackalloc float[MaxCells];
        Span<float> chance = stackalloc float[MaxCells];
        Span<float> score = stackalloc float[MaxCells];
        int best = first;
        for (int c = first; c <= last; c++)
        {
            float e = 0f, h = 0f;
            for (int k = 0; k < length; k++)
            {
                int at = c + k - centre0;
                if (at >= 0 && at < cells)
                {
                    e += kernel[k] * damage[at];
                    h += kernel[k] * struck[at];
                }
            }
            expected[c] = e;
            chance[c] = h;
            score[c] = e * (1f - MissCost * (1f - h));
            if (score[c] > score[best])
            {
                best = c;
            }
        }

        // Sticky: the current point stays unless elsewhere is clearly better, following the best point near it.
        int chosen = best;
        int anchorIndex = Current.Part >= 0 ? IndexOf(parts, Current.Part) : -1;
        if (anchorIndex >= 0)
        {
            float was = Vector2.Dot(parts[anchorIndex].Center - origin, across) + Current.Offset;
            int stay = Math.Clamp((int)MathF.Round((was - start) / cell), first, last);
            if (!(score[best] > score[stay] * SwitchMargin))
            {
                chosen = stay;
                int near = (int)(FollowReach / cell);
                for (int c = Math.Max(first, stay - near); c <= Math.Min(last, stay + near); c++)
                {
                    if (score[c] > score[chosen] * FollowGain)
                    {
                        chosen = c;
                    }
                }
            }
        }

        // The point is held by the part it lies on (the one a round aimed there meets first), kept while still on it.
        float point = start + chosen * cell;
        int anchor = anchorIndex >= 0 && MathF.Abs(point - Vector2.Dot(parts[anchorIndex].Center - origin, across)) <= Reach(parts[anchorIndex], across) + AnchorSlack
            ? anchorIndex
            : partAt[chosen] >= 0 ? partAt[chosen] : Nearest(parts, origin, across, point);
        float offset = point - Vector2.Dot(parts[anchor].Center - origin, across);
        Current = new AimChoice(parts[anchor].Id, offset, expected[chosen], chance[chosen]);
        return Current;
    }

    /// <summary>How far a part reaches across the path from its centre.</summary>
    private static float Reach(in BodyPart part, Vector2 across) => MathF.Abs(Vector2.Dot(part.Axis, across)) * part.HalfLength + part.Radius;

    /// <summary>The part whose centre lies nearest <paramref name="point"/> across the path.</summary>
    private static int Nearest(ReadOnlySpan<BodyPart> parts, Vector2 origin, Vector2 across, float point)
    {
        int nearest = 0;
        float distance = float.PositiveInfinity;
        for (int i = 0; i < parts.Length; i++)
        {
            float d = MathF.Abs(Vector2.Dot(parts[i].Center - origin, across) - point);
            if (d < distance)
            {
                distance = d;
                nearest = i;
            }
        }
        return nearest;
    }

    /// <summary>
    /// The scatter as the share of rounds landing in each cell of width <paramref name="cell"/> (sums to 1): the two
    /// uniform spreads' sum (a trapezoid; a box when one is nil, a point when both are) smoothed by the normal error.
    /// Writes <paramref name="length"/> cells and returns the index of the one centred on the aim point.
    /// </summary>
    public static int Kernel(in Scatter scatter, float cell, Span<float> kernel, out int length)
    {
        float a = MathF.Max(MathF.Max(scatter.LauncherHalf, scatter.RoundHalf), 0f), b = MathF.Max(MathF.Min(scatter.LauncherHalf, scatter.RoundHalf), 0f);
        float sigma = MathF.Max(scatter.Sigma, 0f);
        int boxHalf = a + b < cell * 0.5f ? 0 : Math.Min((int)MathF.Ceiling((a + b) / cell), MaxCells);
        int bellHalf = Math.Min(sigma > 0f ? (int)MathF.Ceiling(3f * sigma / cell) : 0, MaxCells);
        int half = Math.Min(boxHalf + bellHalf, (kernel.Length - 1) / 2);
        length = 2 * half + 1;
        kernel[..length].Clear();

        Span<float> box = stackalloc float[2 * MaxCells + 1];
        Span<float> bell = stackalloc float[2 * MaxCells + 1];
        for (int i = -boxHalf; i <= boxHalf; i++)
        {
            // The trapezoid's density averaged over the cell (eight samples).
            float sum = 0f;
            for (int k = 0; k < 8; k++)
            {
                sum += Trapezoid(MathF.Abs((i + (k + 0.5f) / 8f - 0.5f) * cell), a, b);
            }
            box[i + boxHalf] = a + b < cell * 0.5f ? (i == 0 ? 1f : 0f) : sum / 8f; // narrower than a cell: a point
        }
        for (int j = -bellHalf; j <= bellHalf; j++)
        {
            bell[j + bellHalf] = bellHalf == 0 ? 1f : MathF.Exp(-0.5f * (j * cell / sigma) * (j * cell / sigma));
        }
        for (int i = 0; i <= 2 * boxHalf; i++)
        {
            for (int j = 0; j <= 2 * bellHalf; j++)
            {
                int at = i - boxHalf + j - bellHalf + half;
                if (at >= 0 && at < length)
                {
                    kernel[at] += box[i] * bell[j];
                }
            }
        }
        float total = 0f;
        for (int k = 0; k < length; k++)
        {
            total += kernel[k];
        }
        if (total > 0f)
        {
            for (int k = 0; k < length; k++)
            {
                kernel[k] /= total;
            }
        }
        else
        {
            kernel[..length].Clear();
            kernel[half] = 1f;
        }
        return half;

        // The density of the sum of uniforms over ±a and ±b (a ≥ b) at distance x from the centre.
        static float Trapezoid(float x, float a, float b)
        {
            if (b < 1e-6f)
            {
                return x <= a ? 1f / (2f * a) : 0f;
            }
            if (x <= a - b)
            {
                return 1f / (2f * a);
            }
            return x <= a + b ? (a + b - x) / (4f * a * b) : 0f;
        }
    }

    /// <summary>
    /// Index of the part a straight path through <paramref name="point"/> along <paramref name="direction"/> (unit) strikes
    /// first, coming from far behind; -1 when it misses every part.
    /// </summary>
    public static int FirstHit(ReadOnlySpan<BodyPart> parts, Vector2 point, Vector2 direction)
    {
        int first = -1;
        float firstEntry = float.PositiveInfinity;
        for (int i = 0; i < parts.Length; i++)
        {
            if (Entry(parts[i], point, direction, out float entry) && entry < firstEntry)
            {
                first = i;
                firstEntry = entry;
            }
        }
        return first;
    }

    /// <summary>
    /// Where along the path (signed distance from <paramref name="point"/>) the path enters the capsule. Exact for circles;
    /// for long capsules the entry is taken at the clipped segment's ends and its crossing, which orders overlapping parts
    /// correctly to within a radius.
    /// </summary>
    private static bool Entry(in BodyPart part, Vector2 point, Vector2 direction, out float entry)
    {
        entry = float.PositiveInfinity;
        float r = part.Radius;
        if (!(r > 0f))
        {
            return false;
        }
        Vector2 a = part.Center - part.Axis * part.HalfLength - point;
        Vector2 b = part.Center + part.Axis * part.HalfLength - point;
        // Coordinates in the path's frame: t along the path, s across it.
        float ta = Vector2.Dot(a, direction), sa = Vectors.Cross(direction, a);
        float tb = Vector2.Dot(b, direction), sb = Vectors.Cross(direction, b);
        float ds = sb - sa;
        float u0 = 0f, u1 = 1f;
        if (MathF.Abs(ds) < 1e-9f)
        {
            if (MathF.Abs(sa) > r)
            {
                return false;
            }
        }
        else
        {
            // The part of the segment within the band |s| <= r.
            float lo = (-r - sa) / ds, hi = (r - sa) / ds;
            u0 = MathF.Max(0f, MathF.Min(lo, hi));
            u1 = MathF.Min(1f, MathF.Max(lo, hi));
            if (u0 > u1)
            {
                return false;
            }
            float crossing = -sa / ds;
            if (crossing >= u0 && crossing <= u1)
            {
                entry = ta + (tb - ta) * crossing - r;
            }
        }
        entry = MathF.Min(entry, EntryAt(u0));
        entry = MathF.Min(entry, EntryAt(u1));
        return true;

        float EntryAt(float u)
        {
            float s = sa + ds * u;
            return ta + (tb - ta) * u - MathF.Sqrt(MathF.Max(r * r - s * s, 0f));
        }
    }

    private static int IndexOf(ReadOnlySpan<BodyPart> parts, int id)
    {
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Id == id)
            {
                return i;
            }
        }
        return -1;
    }
}
