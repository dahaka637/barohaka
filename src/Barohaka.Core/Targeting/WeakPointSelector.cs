using System.Numerics;
using Barohaka.Core.Mathematics;

namespace Barohaka.Core.Targeting;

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

    /// <summary>
    /// How much the head weighs over its damage in the choice: it is taken whenever a round there does at least 80 % of what
    /// the best part takes. The damage the model reads for a part hangs on armor facing the round and on rolls, and a head
    /// a helmet halves was losing to an unarmored waist by a tenth (2026-12-16: waist 1.10, head 0.96); a head armor makes
    /// far worse still gives way.
    /// </summary>
    public const float HeadPreference = 1.25f;

    /// <summary>Scores within this ratio of each other are alike: the one nearer the main part's centre is chosen.</summary>
    private const float TieMargin = 1.001f;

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
        int main = BodyGeometry.IndexOf(parts, fallback);
        if (parts.IsEmpty || main < 0 || !Vectors.IsFinite(direction) || direction.LengthSquared() < 1e-12f
            || !float.IsFinite(scatter.LauncherHalf + scatter.RoundHalf + scatter.Sigma))
        {
            Reset();
            return new AimChoice(fallback, 0f, 0f, 0f);
        }
        direction = Vector2.Normalize(direction);
        var across = new Vector2(-direction.Y, direction.X);
        Vector2 origin = parts[main].Center;
        BodyGeometry.Extent(parts, origin, across, out float lo, out float hi);
        float spread = MathF.Max(scatter.LauncherHalf, 0f) + MathF.Max(scatter.RoundHalf, 0f) + 3f * MathF.Max(scatter.Sigma, 0f);
        float span = hi - lo + 2f * spread;
        if (!(hi > lo) || !float.IsFinite(span))
        {
            Reset();
            return new AimChoice(fallback, 0f, 0f, 0f);
        }
        float cell = MathF.Max(span / (BodyGeometry.MaxCells - 1), MinCell);
        int cells = Math.Min((int)MathF.Ceiling(span / cell) + 1, BodyGeometry.MaxCells);
        float start = lo - spread;

        // The profile: what a round crossing the path's line at each offset strikes first, and where along the path.
        Span<short> partAt = stackalloc short[BodyGeometry.MaxCells];
        Span<float> entry = stackalloc float[BodyGeometry.MaxCells];
        for (int c = 0; c < cells; c++)
        {
            partAt[c] = (short)BodyGeometry.FirstHit(parts, origin + across * (start + c * cell), direction, out entry[c]);
        }

        Span<float> kernel = stackalloc float[2 * BodyGeometry.MaxCells + 1];
        int centre0 = BodyGeometry.Kernel(scatter, cell, kernel, out int length);
        int first = Math.Clamp((int)MathF.Ceiling((lo - start) / cell), 0, cells - 1);
        int last = Math.Clamp((int)MathF.Floor((hi - start) / cell), first, cells - 1);

        // The line of fire, tested where rounds strike the body, spread evenly over it, and at the point aimed at now: that
        // one stays only while it shows itself (the tests move with the body; a neighbour's verdict would flip the choice).
        Span<short> tested = stackalloc short[SightSamples + 1 + SightChecks + GlideChecks];
        Span<bool> clear = stackalloc bool[SightSamples + 1 + SightChecks + GlideChecks];
        int tests = 0;
        int anchorIndex = Current.Part >= 0 ? BodyGeometry.IndexOf(parts, Current.Part) : -1;
        int stay = anchorIndex < 0 ? -1
            : Math.Clamp((int)MathF.Round((Vector2.Dot(parts[anchorIndex].Center - origin, across) + Current.Offset - start) / cell), first, last);
        if (inSight is not null)
        {
            Span<short> struckCells = stackalloc short[BodyGeometry.MaxCells];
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
                int c = struckCells[BodyGeometry.Pick(k, samples, struckCount)];
                SightCells.Test(inSight, Aim(parts, origin, across, direction, anchorIndex, partAt[c], start + c * cell, entry[c], out _), tested, clear, ref tests, c);
            }
            if (stay >= 0 && SightCells.Verdict(tested[..tests], clear[..tests], stay) < 0)
            {
                SightCells.Test(inSight, Aim(parts, origin, across, direction, anchorIndex, partAt[stay], start + stay * cell, entry[stay], out _), tested, clear, ref tests, stay);
            }
        }

        Span<bool> eligible = stackalloc bool[BodyGeometry.MaxCells];
        Span<float> damage = stackalloc float[BodyGeometry.MaxCells];
        Span<float> struck = stackalloc float[BodyGeometry.MaxCells];
        Span<float> expected = stackalloc float[BodyGeometry.MaxCells];
        Span<float> chance = stackalloc float[BodyGeometry.MaxCells];
        Span<float> score = stackalloc float[BodyGeometry.MaxCells];
        for (int check = 0; ; check++)
        {
            // After the last test of a chosen point, only a point tested in sight itself is taken.
            bool testedOnly = inSight is not null && check == SightChecks;
            for (int c = 0; c < cells; c++)
            {
                bool open = tests == 0 || SightCells.NearestClear(tested[..tests], clear[..tests], c);
                eligible[c] = open && (!testedOnly || SightCells.Verdict(tested[..tests], clear[..tests], c) > 0);
                bool lands = partAt[c] >= 0 && open;
                damage[c] = lands ? MathF.Max(parts[partAt[c]].Multiplier, 0f) * parts[partAt[c]].Preference : 0f;
                struck[c] = lands ? 1f : 0f;
            }

            // The scatter laid over the profile at every aim point on the body: expected damage and hit chance. Points that
            // score alike (a body all x1: armor an armor-piercing round ignores) go to the one nearest the main part's
            // centre, not the first found, which is an edge (a tail's tip, where a moving body is missed first).
            int best = -1;
            float middle = -start / cell;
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
                if (eligible[c] && (best < 0 || score[c] > score[best] * TieMargin
                    || score[c] * TieMargin >= score[best] && MathF.Abs(c - middle) < MathF.Abs(best - middle)))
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
            if (inSight is null || testedOnly || SightCells.Verdict(tested[..tests], clear[..tests], chosen) > 0
                || SightCells.Test(inSight, aimed, tested, clear, ref tests, chosen))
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
                if (partAt[c] >= 0 && SightCells.Verdict(tested[..tests], clear[..tests], c) < 0)
                {
                    SightCells.Test(inSight, Aim(parts, origin, across, direction, current, partAt[c], start + c * cell, entry[c], out _), tested, clear, ref tests, c);
                }
            }
        }
        for (int c = Math.Min(from, to); c <= Math.Max(from, to); c++)
        {
            if (partAt[c] < 0 || tests > 0 && !SightCells.NearestClear(tested[..tests], clear[..tests], c))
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
            Vector2 point = line + direction * (depth + BodyGeometry.Inset(parts[struck]));
            anchor = current >= 0 && OnPart(parts[current], point) ? current : struck;
            return point;
        }
        anchor = current >= 0 && MathF.Abs(offset - Vector2.Dot(parts[current].Center - origin, across)) <= BodyGeometry.Reach(parts[current], across) + AnchorSlack
            ? current
            : BodyGeometry.Nearest(parts, origin, across, offset);
        return line + direction * Vector2.Dot(parts[anchor].Center - origin, direction);
    }

    /// <summary>Whether <paramref name="point"/> lies on the part, within <see cref="AnchorSlack"/> of its surface.</summary>
    private static bool OnPart(in BodyPart part, Vector2 point)
    {
        float along = Math.Clamp(Vector2.Dot(point - part.Center, part.Axis), -part.HalfLength, part.HalfLength);
        return Vector2.Distance(point, part.Center + part.Axis * along) <= part.Radius + AnchorSlack;
    }

}
