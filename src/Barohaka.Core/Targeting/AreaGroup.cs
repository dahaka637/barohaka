using System.Numerics;

namespace Barohaka.Core.Targeting;

/// <summary>
/// Which targets one blast can take together with the one in focus (an explosive round, a flak burst): the targets'
/// positions at the moment of impact, a blast radius, and the group whose centre the blast is aimed at. Pure and
/// allocation-free.
/// </summary>
public static class AreaGroup
{
    /// <summary>
    /// Gathers the targets within two radii of the focus, then drops the one farthest from the group's centre (never the
    /// focus) until every one left is within <paramref name="radius"/> of it.
    /// </summary>
    /// <param name="at">Every target's position at the moment of impact.</param>
    /// <param name="focus">Index of the target in focus, always in the group.</param>
    /// <param name="radius">The blast's reach.</param>
    /// <param name="members">Receives the group's indices (the focus included); its length caps the group.</param>
    /// <param name="center">The group's centre, where the blast is aimed.</param>
    /// <returns>How many targets the group holds (1 when the focus stands alone).</returns>
    public static int Gather(ReadOnlySpan<Vector2> at, int focus, float radius, Span<int> members, out Vector2 center)
    {
        center = focus >= 0 && focus < at.Length ? at[focus] : Vector2.Zero;
        if (focus < 0 || focus >= at.Length || members.IsEmpty || !(radius > 0f))
        {
            return 0;
        }
        int count = 0;
        members[count++] = focus;
        for (int i = 0; i < at.Length && count < members.Length; i++)
        {
            if (i != focus && Vector2.Distance(at[i], at[focus]) <= 2f * radius)
            {
                members[count++] = i;
            }
        }
        while (true)
        {
            Vector2 sum = Vector2.Zero;
            for (int k = 0; k < count; k++)
            {
                sum += at[members[k]];
            }
            center = sum / count;
            int farthest = -1;
            float farthestDistance = radius;
            bool focusOut = Vector2.Distance(at[focus], center) > radius;
            for (int k = 1; k < count; k++)
            {
                float distance = Vector2.Distance(at[members[k]], center);
                if (distance > farthestDistance || focusOut && farthest < 0)
                {
                    farthest = k;
                    farthestDistance = MathF.Max(distance, farthestDistance);
                }
            }
            if (farthest < 0)
            {
                return count;
            }
            members[farthest] = members[--count];
        }
    }

    /// <summary>How many of <paramref name="at"/> lie within <paramref name="radius"/> of <paramref name="center"/>.</summary>
    public static int Count(ReadOnlySpan<Vector2> at, Vector2 center, float radius)
    {
        int count = 0;
        foreach (Vector2 point in at)
        {
            count += Vector2.Distance(point, center) <= radius ? 1 : 0;
        }
        return count;
    }
}
