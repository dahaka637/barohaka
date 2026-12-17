using System.Numerics;
using Barohaka.Core.Targeting;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class AreaGroupTests
{
    [Test]
    public static void Gather_TakesTheClusterAroundTheFocus()
    {
        Vector2[] at = [new(0f, 0f), new(1f, 0f), new(0f, 1f), new(20f, 0f)];
        Span<int> members = stackalloc int[8];
        int count = AreaGroup.Gather(at, 0, 1.5f, members, out Vector2 center);
        Check.Equal(3, count, "the three close ones, not the far one");
        Check.True(Vector2.Distance(center, new Vector2(1f / 3f, 1f / 3f)) < 1e-4f, "aimed at their centre");
        foreach (int member in members[..count])
        {
            Check.True(Vector2.Distance(at[member], center) <= 1.5f, "every member is in the blast around the centre");
        }
    }

    [Test]
    public static void Gather_KeepsTheFocusAndDropsTheStraggler()
    {
        // In reach of the focus alone, but not of a blast that also takes the other side.
        Vector2[] at = [new(0f, 0f), new(2.5f, 0f), new(-1f, 0f)];
        Span<int> members = stackalloc int[8];
        int count = AreaGroup.Gather(at, 0, 1.5f, members, out Vector2 center);
        Check.Equal(2, count);
        Check.True(members[..count].Contains(0), "the focus stays");
        Check.True(Vector2.Distance(at[0], center) <= 1.5f, "and stays in the blast");
    }

    [Test]
    public static void Gather_AloneOrWithoutABlast()
    {
        Vector2[] at = [new(0f, 0f), new(10f, 0f)];
        Span<int> members = stackalloc int[8];
        Check.Equal(1, AreaGroup.Gather(at, 0, 1.5f, members, out Vector2 center));
        Check.Equal(Vector2.Zero, center);
        Check.Equal(0, AreaGroup.Gather(at, 0, 0f, members, out _), "no blast, no group");
        Check.Equal(0, AreaGroup.Gather(at, 5, 1.5f, members, out _), "no focus");
    }
}
