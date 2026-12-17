using System.Numerics;

namespace Barohaka.Core.Layout;

/// <summary>
/// Arrows at the screen's edge toward what lies off screen, joined where they would cover one another, so a pack off to
/// one side is one arrow with how many instead of a smear. Arrows whose boxes (their size about the tip) overlap join, and
/// stay joined until <see cref="StayGap"/> apart, as labels do (<see cref="LabelGroups"/>); each group is drawn as its
/// strongest arrow. Allocates nothing once warm.
/// </summary>
public sealed class EdgeArrows
{
    /// <summary>Joined arrows part only this far apart (pixels).</summary>
    public const float StayGap = 12f;

    private readonly LabelGroups groups = new();
    private ScreenLabel[] boxes = new ScreenLabel[16];
    private float[] strengths = new float[16];
    private int[] group = new int[16], lead = new int[16], members = new int[16];

    /// <summary>Arrows added since the last <see cref="Clear"/>.</summary>
    public int Count { get; private set; }

    /// <summary>Starts a frame: no arrows.</summary>
    public void Clear() => Count = 0;

    /// <summary>Forgets the groups held between frames (another round).</summary>
    public void Forget() => groups.Clear();

    /// <summary>
    /// An arrow for <paramref name="id"/> (what it points at, stable between frames) with its tip at <paramref name="tip"/>,
    /// <paramref name="size"/> pixels about it; the <paramref name="strength"/> picks the one a group is drawn as. Returns its index.
    /// </summary>
    public int Add(int id, Vector2 tip, float size, float strength)
    {
        if (Count == boxes.Length)
        {
            Array.Resize(ref boxes, Count * 2);
            Array.Resize(ref strengths, Count * 2);
            Array.Resize(ref group, Count * 2);
            Array.Resize(ref lead, Count * 2);
            Array.Resize(ref members, Count * 2);
        }
        boxes[Count] = new ScreenLabel(id, 0, tip - new Vector2(size), tip + new Vector2(size));
        strengths[Count] = strength;
        return Count++;
    }

    /// <summary>Joins the arrows added this frame.</summary>
    public void Join()
    {
        groups.Join(boxes.AsSpan(0, Count), group.AsSpan(0, Count), 0f, StayGap);
        for (int i = 0; i < Count; i++)
        {
            lead[i] = i;
            members[i] = 0;
        }
        for (int i = 0; i < Count; i++)
        {
            int root = group[i];
            members[root]++;
            if (strengths[i] > strengths[lead[root]])
            {
                lead[root] = i;
            }
        }
    }

    /// <summary>The arrow drawn for <paramref name="arrow"/>'s group (after <see cref="Join"/>): draw an arrow only when it is its own lead.</summary>
    public int LeadOf(int arrow) => lead[group[arrow]];

    /// <summary>How many arrows <paramref name="arrow"/>'s group stands for (after <see cref="Join"/>).</summary>
    public int Members(int arrow) => members[group[arrow]];
}
