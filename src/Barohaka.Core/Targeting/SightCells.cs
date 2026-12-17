using System.Numerics;
using Barohaka.Core.Mathematics;

namespace Barohaka.Core.Targeting;

/// <summary>
/// The sight tests of the cells across a body: each tested at most once per choice, the nearest clear one found from
/// what was tested, and a cell's verdict (clear, hidden, untested).
/// </summary>
internal static class SightCells
{
    /// <summary>Tests the line of fire to a cell's aim point and records the verdict; true when in sight.</summary>
    internal static bool Test(Func<Vector2, bool> inSight, Vector2 point, Span<short> tested, Span<bool> clear, ref int tests, int cell)
    {
        bool ok = inSight(point);
        tested[tests] = (short)cell;
        clear[tests++] = ok;
        return ok;
    }

    /// <summary>The verdict of the nearest test to <paramref name="cell"/> (a hidden one on ties).</summary>
    internal static bool NearestClear(ReadOnlySpan<short> tested, ReadOnlySpan<bool> clear, int cell)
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
    internal static int Verdict(ReadOnlySpan<short> tested, ReadOnlySpan<bool> clear, int cell)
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
}
