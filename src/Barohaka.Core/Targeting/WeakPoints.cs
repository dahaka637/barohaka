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
/// (along its left normal) and <see cref="Depth"/> along it, to where a round aimed there meets the body; the expected
/// damage multiplier of such a round, and the chance it strikes the body at all. <see cref="Glides"/>: the aim came here
/// from a point still in sight and a round aimed anywhere between strikes the body in sight, so it may ease across (see
/// <see cref="AimGlide"/>) instead of stepping.
/// </summary>
public readonly record struct AimChoice(int Part, float Offset, float Expected, float HitChance, float Depth = 0f, bool Glides = false);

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

    /// <summary>The current anchor part is kept while the aim point lies on it, within this of its surface (sim units).</summary>
    private const float AnchorSlack = 0.05f;

    /// <summary>Points across the body whose line of fire is tested per choice, and tests of a chosen point between them at most.</summary>
    public const int SightSamples = 16;
    private const int SightChecks = 3;

    /// <summary>Points on the way from the last point to a new one beyond <see cref="FollowReach"/> tested themselves (quarters).</summary>
    private const int GlideChecks = 3;

    /// <summary>How far inside a part's surface its line of fire is tested, sim units (at most half its radius).</summary>
    private const float Inside = 0.05f;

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
    /// can be scored. <paramref name="inSight"/>, when given, tells whether a round reaches a point of the body (a wall, a
    /// door, terrain or someone else in the way): the line of fire is tested where rounds strike the body, spread evenly
    /// over it (<see cref="SightSamples"/>), each offset taking the verdict of the nearest test; rounds landing where a
    /// wall stands count as misses, and only a point in sight is chosen, so a hidden weak spot gives way to whatever part
    /// shows, its edge included when its centre is hidden. The point chosen is tested itself (a narrow obstacle between
    /// two tests); every test is of the very point the lock would steer at (see <see cref="Aim"/>), and the current point
    /// stays only while it shows itself. With none in sight the answer's <c>Part</c> is -1.
    /// </summary>
    public AimChoice Choose(ReadOnlySpan<BodyPart> parts, Vector2 direction, in Scatter scatter, int fallback, Func<Vector2, bool>? inSight = null)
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
        Extent(parts, origin, across, out float lo, out float hi);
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

        // The profile: what a round crossing the path's line at each offset strikes first, and where along the path.
        Span<short> partAt = stackalloc short[MaxCells];
        Span<float> entry = stackalloc float[MaxCells];
        for (int c = 0; c < cells; c++)
        {
            partAt[c] = (short)FirstHit(parts, origin + across * (start + c * cell), direction, out entry[c]);
        }

        Span<float> kernel = stackalloc float[2 * MaxCells + 1];
        int centre0 = Kernel(scatter, cell, kernel, out int length);
        int first = Math.Clamp((int)MathF.Ceiling((lo - start) / cell), 0, cells - 1);
        int last = Math.Clamp((int)MathF.Floor((hi - start) / cell), first, cells - 1);

        // The line of fire, tested where rounds strike the body, spread evenly over it, and at the point aimed at now: that
        // one stays only while it shows itself (the tests move with the body; a neighbour's verdict would flip the choice).
        Span<short> tested = stackalloc short[SightSamples + 1 + SightChecks + GlideChecks];
        Span<bool> clear = stackalloc bool[SightSamples + 1 + SightChecks + GlideChecks];
        int tests = 0;
        int anchorIndex = Current.Part >= 0 ? IndexOf(parts, Current.Part) : -1;
        int stay = anchorIndex < 0 ? -1
            : Math.Clamp((int)MathF.Round((Vector2.Dot(parts[anchorIndex].Center - origin, across) + Current.Offset - start) / cell), first, last);
        if (inSight is not null)
        {
            Span<short> struckCells = stackalloc short[MaxCells];
            int struckCount = 0;
            for (int c = 0; c < cells; c++)
            {
                if (partAt[c] >= 0)
                {
                    struckCells[struckCount++] = (short)c;
                }
            }
            int samples = Math.Min(SightSamples, struckCount);
            for (int k = 0; k < samples; k++)
            {
                int c = struckCells[Pick(k, samples, struckCount)];
                Test(inSight, Aim(parts, origin, across, direction, anchorIndex, partAt[c], start + c * cell, entry[c], out _), tested, clear, ref tests, c);
            }
            if (stay >= 0 && Verdict(tested[..tests], clear[..tests], stay) < 0)
            {
                Test(inSight, Aim(parts, origin, across, direction, anchorIndex, partAt[stay], start + stay * cell, entry[stay], out _), tested, clear, ref tests, stay);
            }
        }

        Span<bool> eligible = stackalloc bool[MaxCells];
        Span<float> damage = stackalloc float[MaxCells];
        Span<float> struck = stackalloc float[MaxCells];
        Span<float> expected = stackalloc float[MaxCells];
        Span<float> chance = stackalloc float[MaxCells];
        Span<float> score = stackalloc float[MaxCells];
        for (int check = 0; ; check++)
        {
            // After the last test of a chosen point, only a point tested in sight itself is taken.
            bool testedOnly = inSight is not null && check == SightChecks;
            for (int c = 0; c < cells; c++)
            {
                bool open = tests == 0 || NearestClear(tested[..tests], clear[..tests], c);
                eligible[c] = open && (!testedOnly || Verdict(tested[..tests], clear[..tests], c) > 0);
                bool lands = partAt[c] >= 0 && open;
                damage[c] = lands ? MathF.Max(parts[partAt[c]].Multiplier, 0f) : 0f;
                struck[c] = lands ? 1f : 0f;
            }

            // The scatter laid over the profile at every aim point on the body: expected damage and hit chance.
            int best = -1;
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
                if (eligible[c] && (best < 0 || score[c] > score[best]))
                {
                    best = c;
                }
            }
            if (best < 0)
            {
                Reset(); // nothing of the body in sight
                return new AimChoice(-1, 0f, 0f, 0f);
            }

            // Sticky: the current point stays unless elsewhere is clearly better, following the best point near it.
            int chosen = best;
            if (stay >= 0 && eligible[stay] && !(score[best] > score[stay] * SwitchMargin))
            {
                chosen = stay;
                int near = (int)(FollowReach / cell);
                for (int c = Math.Max(first, stay - near); c <= Math.Min(last, stay + near); c++)
                {
                    if (eligible[c] && score[c] > score[chosen] * FollowGain)
                    {
                        chosen = c;
                    }
                }
            }

            // The point the lock steers at, and the part holding it; tested itself before it is taken.
            Vector2 aimed = Aim(parts, origin, across, direction, anchorIndex, partAt[chosen], start + chosen * cell, entry[chosen], out int anchor);
            if (inSight is null || testedOnly || Verdict(tested[..tests], clear[..tests], chosen) > 0
                || Test(inSight, aimed, tested, clear, ref tests, chosen))
            {
                bool glides = stay >= 0 && ClearWay(parts, origin, across, direction, anchorIndex, partAt, entry, start, cell,
                    stay, chosen, inSight, tested, clear, ref tests);
                Vector2 fromCentre = aimed - parts[anchor].Center;
                Current = new AimChoice(parts[anchor].Id, Vector2.Dot(fromCentre, across), expected[chosen], chance[chosen], Vector2.Dot(fromCentre, direction), glides);
                return Current;
            }
        }
    }

    /// <summary>
    /// Whether a round aimed anywhere between the cells <paramref name="from"/> and <paramref name="to"/> strikes the body in
    /// sight (each cell by the nearest test, as the choice reads them). On a way longer than <see cref="FollowReach"/> its
    /// quarters are tested themselves first, so a narrow obstacle between the tests is not glided across.
    /// </summary>
    private static bool ClearWay(ReadOnlySpan<BodyPart> parts, Vector2 origin, Vector2 across, Vector2 direction, int current,
        ReadOnlySpan<short> partAt, ReadOnlySpan<float> entry, float start, float cell, int from, int to,
        Func<Vector2, bool>? inSight, Span<short> tested, Span<bool> clear, ref int tests)
    {
        if (inSight is not null && Math.Abs(to - from) * cell > FollowReach)
        {
            for (int k = 1; k <= GlideChecks; k++)
            {
                int c = from + (to - from) * k / (GlideChecks + 1);
                if (partAt[c] >= 0 && Verdict(tested[..tests], clear[..tests], c) < 0)
                {
                    Test(inSight, Aim(parts, origin, across, direction, current, partAt[c], start + c * cell, entry[c], out _), tested, clear, ref tests, c);
                }
            }
        }
        for (int c = Math.Min(from, to); c <= Math.Max(from, to); c++)
        {
            if (partAt[c] < 0 || tests > 0 && !NearestClear(tested[..tests], clear[..tests], c))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Where the lock steers for the aim point <paramref name="offset"/> across the path, and the part holding it
    /// (<paramref name="anchor"/>). Where a round there strikes the body (<paramref name="struck"/>, entered
    /// <paramref name="depth"/> along the path) the point is that spot, a little inside: the round is aimed where it meets
    /// the body, not at a centre behind it, which a close or steep shot sees in another direction (past a ceiling's edge
    /// while the foot shows through the hatch). It is held by the current part while it lies on it, else by the part
    /// struck. Between parts it is held by the current part while within its reach across, else by the nearest, at that
    /// part's centre's depth.
    /// </summary>
    private static Vector2 Aim(ReadOnlySpan<BodyPart> parts, Vector2 origin, Vector2 across, Vector2 direction, int current, int struck,
        float offset, float depth, out int anchor)
    {
        Vector2 line = origin + across * offset;
        if (struck >= 0)
        {
            Vector2 point = line + direction * (depth + Inset(parts[struck]));
            anchor = current >= 0 && OnPart(parts[current], point) ? current : struck;
            return point;
        }
        anchor = current >= 0 && MathF.Abs(offset - Vector2.Dot(parts[current].Center - origin, across)) <= Reach(parts[current], across) + AnchorSlack
            ? current
            : Nearest(parts, origin, across, offset);
        return line + direction * Vector2.Dot(parts[anchor].Center - origin, direction);
    }

    /// <summary>Whether <paramref name="point"/> lies on the part, within <see cref="AnchorSlack"/> of its surface.</summary>
    private static bool OnPart(in BodyPart part, Vector2 point)
    {
        float along = Math.Clamp(Vector2.Dot(point - part.Center, part.Axis), -part.HalfLength, part.HalfLength);
        return Vector2.Distance(point, part.Center + part.Axis * along) <= part.Radius + AnchorSlack;
    }

    /// <summary>Tests the line of fire to a cell's aim point and records the verdict; true when in sight.</summary>
    private static bool Test(Func<Vector2, bool> inSight, Vector2 point, Span<short> tested, Span<bool> clear, ref int tests, int cell)
    {
        bool ok = inSight(point);
        tested[tests] = (short)cell;
        clear[tests++] = ok;
        return ok;
    }

    /// <summary>The verdict of the nearest test to <paramref name="cell"/> (a hidden one on ties).</summary>
    private static bool NearestClear(ReadOnlySpan<short> tested, ReadOnlySpan<bool> clear, int cell)
    {
        int nearest = int.MaxValue;
        bool verdict = false;
        for (int t = 0; t < tested.Length; t++)
        {
            int distance = Math.Abs(tested[t] - cell);
            if (distance < nearest || distance == nearest && !clear[t])
            {
                nearest = distance;
                verdict = clear[t];
            }
        }
        return verdict;
    }

    /// <summary>1 when <paramref name="cell"/> itself was tested in sight, 0 when any test of it was hidden, -1 when not tested.</summary>
    private static int Verdict(ReadOnlySpan<short> tested, ReadOnlySpan<bool> clear, int cell)
    {
        int verdict = -1;
        for (int t = 0; t < tested.Length; t++)
        {
            if (tested[t] == cell)
            {
                if (!clear[t])
                {
                    return 0;
                }
                verdict = 1;
            }
        }
        return verdict;
    }

    /// <summary>
    /// Up to <paramref name="points"/>.Length points where rounds flying along <paramref name="direction"/> strike the body
    /// first, spread evenly across it, a little inside its surface (sim units): where a line of fire to the body is tested,
    /// so a part showing past a wall's edge counts even when its centre is hidden. Returns how many were written.
    /// </summary>
    public static int Surface(ReadOnlySpan<BodyPart> parts, Vector2 direction, Span<Vector2> points)
    {
        if (parts.IsEmpty || points.IsEmpty || !Vectors.IsFinite(direction) || direction.LengthSquared() < 1e-12f)
        {
            return 0;
        }
        direction = Vector2.Normalize(direction);
        var across = new Vector2(-direction.Y, direction.X);
        Vector2 origin = parts[0].Center;
        Extent(parts, origin, across, out float lo, out float hi);
        if (!(hi > lo) || !float.IsFinite(hi - lo))
        {
            return 0;
        }
        int probes = Math.Min(points.Length * 4, MaxCells);
        Span<Vector2> found = stackalloc Vector2[MaxCells];
        int count = 0;
        for (int i = 0; i < probes; i++)
        {
            Vector2 line = origin + across * (lo + (hi - lo) * (i + 0.5f) / probes);
            int hit = FirstHit(parts, line, direction, out float entry);
            if (hit >= 0)
            {
                found[count++] = line + direction * (entry + Inset(parts[hit]));
            }
        }
        int written = Math.Min(points.Length, count);
        for (int k = 0; k < written; k++)
        {
            points[k] = found[Pick(k, written, count)];
        }
        return written;
    }

    /// <summary>The body's extent across the path, from <paramref name="origin"/>.</summary>
    private static void Extent(ReadOnlySpan<BodyPart> parts, Vector2 origin, Vector2 across, out float lo, out float hi)
    {
        lo = float.PositiveInfinity;
        hi = float.NegativeInfinity;
        foreach (BodyPart part in parts)
        {
            float centre = Vector2.Dot(part.Center - origin, across), half = Reach(part, across);
            lo = MathF.Min(lo, centre - half);
            hi = MathF.Max(hi, centre + half);
        }
    }

    /// <summary>The <paramref name="k"/>-th of <paramref name="n"/> picks spread evenly over <paramref name="m"/> items (ends included).</summary>
    private static int Pick(int k, int n, int m) => n == 1 ? m / 2 : (int)((long)k * (m - 1) / (n - 1));

    /// <summary>How far inside a part's surface its line of fire is tested.</summary>
    private static float Inset(in BodyPart part) => MathF.Min(Inside, part.Radius * 0.5f);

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
    public static int FirstHit(ReadOnlySpan<BodyPart> parts, Vector2 point, Vector2 direction) => FirstHit(parts, point, direction, out _);

    /// <summary>As <see cref="FirstHit(ReadOnlySpan{BodyPart}, Vector2, Vector2)"/>, with where along the path (from <paramref name="point"/>) it enters.</summary>
    private static int FirstHit(ReadOnlySpan<BodyPart> parts, Vector2 point, Vector2 direction, out float firstEntry)
    {
        int first = -1;
        firstEntry = float.PositiveInfinity;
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
