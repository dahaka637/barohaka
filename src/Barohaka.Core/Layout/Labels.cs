using System.Numerics;

namespace Barohaka.Core.Layout;

/// <summary>A label pinned to something on the screen: a stable id (what it marks), the key of what it says, and its box (pixels, y down).</summary>
public readonly record struct ScreenLabel(int Id, int Key, Vector2 Min, Vector2 Max);

/// <summary>
/// Joins labels that say the same thing and would cover one another into one: two labels with the same key join when
/// their boxes come within <c>join</c> pixels of each other, and once joined stay so until they are more than <c>stay</c>
/// apart, so a group does not flicker as its members move about the edge. Labels joined through a third are one group.
/// The groups are remembered between calls by the labels' ids.
/// </summary>
public sealed class LabelGroups
{
    private Dictionary<int, int> last = [], next = [];

    /// <summary>
    /// Groups <paramref name="labels"/>: <paramref name="group"/> receives, for each label, the index of its group's first
    /// label (its own when it stands alone). <paramref name="stay"/> is at least <paramref name="join"/>.
    /// </summary>
    public void Join(ReadOnlySpan<ScreenLabel> labels, Span<int> group, float join, float stay)
    {
        int count = labels.Length;
        for (int i = 0; i < count; i++)
        {
            group[i] = i;
        }
        for (int i = 0; i < count; i++)
        {
            for (int j = i + 1; j < count; j++)
            {
                if (labels[i].Key == labels[j].Key && Near(labels[i], labels[j], Together(labels[i].Id, labels[j].Id) ? MathF.Max(stay, join) : join))
                {
                    int a = Root(group, i), b = Root(group, j);
                    group[Math.Max(a, b)] = Math.Min(a, b); // the first label of a group is its root
                }
            }
        }
        next.Clear();
        for (int i = 0; i < count; i++)
        {
            group[i] = Root(group, i);
            next[labels[i].Id] = labels[group[i]].Id;
        }
        (last, next) = (next, last);
    }

    /// <summary>Forgets the groups (another scene).</summary>
    public void Clear() => last.Clear();

    private bool Together(int a, int b) => last.TryGetValue(a, out int ga) && last.TryGetValue(b, out int gb) && ga == gb;

    private static bool Near(in ScreenLabel a, in ScreenLabel b, float gap) =>
        a.Min.X < b.Max.X + gap && b.Min.X < a.Max.X + gap && a.Min.Y < b.Max.Y + gap && b.Min.Y < a.Max.Y + gap;

    private static int Root(Span<int> group, int i)
    {
        while (group[i] != i)
        {
            group[i] = group[group[i]];
            i = group[i];
        }
        return i;
    }
}

/// <summary>
/// One kind of label for a frame, ready to lay out (pixels, y down): each added with what it marks, what it says and where
/// it meets its mark; joined where the same would meet (<see cref="LabelGroups"/>); and the groups gathered (how many, the
/// span of their points, the nearest and farthest) and ordered to lay out on a <see cref="LabelBoard"/>.
/// </summary>
public sealed class LabelSet
{
    /// <summary>Which groups are laid out first.</summary>
    public enum Order
    {
        /// <summary>Labels over their marks: the lowest first, so a label moved up clear of another goes the way its mark lies.</summary>
        LowestFirst,

        /// <summary>Labels under their marks: the highest first.</summary>
        HighestFirst,

        /// <summary>The nearest first (arrows to what lies off screen, the nearest few shown).</summary>
        NearestFirst,
    }

    /// <summary>
    /// Labels taken as one: the first of them (in the order they were added), how many, the span of the points where they
    /// meet their marks, the nearest and the farthest distance among them, and the one whose point lies highest.
    /// </summary>
    public readonly record struct Group(int First, int Count, float Left, float Right, float Top, float Bottom, float Near, float Far, int Highest)
    {
        /// <summary>Halfway across the group's points.</summary>
        public float Middle => (Left + Right) / 2f;
    }

    private readonly LabelGroups groups = new();
    private readonly List<int> order = [];
    private readonly Comparison<int> lowestFirst, highestFirst, nearestFirst;
    private ScreenLabel[] labels = new ScreenLabel[16];
    private Vector2[] points = new Vector2[16], scratch = new Vector2[16];
    private float[] distances = new float[16];
    private int[] owner = new int[16];
    private Group[] gathered = new Group[16];

    /// <summary>An empty set.</summary>
    public LabelSet()
    {
        lowestFirst = (a, b) => Ordered(gathered[b].Top.CompareTo(gathered[a].Top), a, b);
        highestFirst = (a, b) => Ordered(gathered[a].Bottom.CompareTo(gathered[b].Bottom), a, b);
        nearestFirst = (a, b) => Ordered(gathered[a].Near.CompareTo(gathered[b].Near), a, b);
    }

    /// <summary>Labels added since the last <see cref="Clear"/>.</summary>
    public int Count { get; private set; }

    /// <summary>How many groups the labels make (after <see cref="Join"/>).</summary>
    public int Groups => order.Count;

    /// <summary>The <paramref name="n"/>-th group in the order to lay them out.</summary>
    public Group this[int n] => gathered[order[n]];

    /// <summary>Where label <paramref name="label"/> meets its mark.</summary>
    public Vector2 Point(int label) => points[label];

    /// <summary>The first label of the group label <paramref name="label"/> belongs to (after <see cref="Join"/>).</summary>
    public int GroupOf(int label) => owner[label];

    /// <summary>Starts a frame: no labels.</summary>
    public void Clear()
    {
        Count = 0;
        order.Clear();
    }

    /// <summary>Forgets the groups held between frames (another round).</summary>
    public void Forget() => groups.Clear();

    /// <summary>
    /// Adds a label of <paramref name="size"/> meeting its mark at <paramref name="point"/>, <paramref name="gap"/> from it,
    /// over it (under it when <paramref name="below"/>). Its box for joining reaches <paramref name="mark"/> past the point,
    /// over the mark, so two of the same one over the other join where one's label would cover the other's mark.
    /// </summary>
    public int Add(int id, int key, Vector2 point, Vector2 size, float gap, float mark, bool below, float distance)
    {
        mark = MathF.Max(mark, 0f);
        float left = point.X - size.X / 2f, right = point.X + size.X / 2f;
        return below
            ? Add(id, key, point, new Vector2(left, point.Y - mark), new Vector2(right, point.Y + gap + size.Y), distance)
            : Add(id, key, point, new Vector2(left, point.Y - gap - size.Y), new Vector2(right, point.Y + mark), distance);
    }

    /// <summary>
    /// Adds a label meeting its mark at <paramref name="point"/> whose box for joining is [<paramref name="min"/>,
    /// <paramref name="max"/>]: <paramref name="id"/> is what it marks, <paramref name="key"/> what it says (equal keys, equal
    /// words), <paramref name="distance"/> how far that is. Returns its index, the order of adding.
    /// </summary>
    public int Add(int id, int key, Vector2 point, Vector2 min, Vector2 max, float distance)
    {
        int count = Count;
        if (count == labels.Length)
        {
            int size = count * 2;
            Array.Resize(ref labels, size);
            Array.Resize(ref points, size);
            Array.Resize(ref scratch, size);
            Array.Resize(ref distances, size);
            Array.Resize(ref owner, size);
            Array.Resize(ref gathered, size);
        }
        labels[count] = new ScreenLabel(id, key, min, max);
        points[count] = point;
        distances[count] = distance;
        return Count++;
    }

    /// <summary>
    /// Joins the labels (within <paramref name="join"/> pixels, held to <paramref name="stay"/>: see
    /// <see cref="LabelGroups"/>), gathers the groups and orders them by <paramref name="by"/>.
    /// </summary>
    public void Join(float join, float stay, Order by)
    {
        int count = Count;
        groups.Join(labels.AsSpan(0, count), owner.AsSpan(0, count), join, stay);
        order.Clear();
        // A group's first label comes before its others: it is gathered first.
        for (int i = 0; i < count; i++)
        {
            Vector2 p = points[i];
            float d = distances[i];
            int head = owner[i];
            if (head == i)
            {
                gathered[i] = new Group(i, 1, p.X, p.X, p.Y, p.Y, d, d, i);
                order.Add(i);
                continue;
            }
            Group g = gathered[head];
            gathered[head] = new Group(head, g.Count + 1, MathF.Min(g.Left, p.X), MathF.Max(g.Right, p.X), MathF.Min(g.Top, p.Y),
                MathF.Max(g.Bottom, p.Y), MathF.Min(g.Near, d), MathF.Max(g.Far, d), p.Y < g.Top ? i : g.Highest);
        }
        order.Sort(by switch
        {
            Order.HighestFirst => highestFirst,
            Order.NearestFirst => nearestFirst,
            _ => lowestFirst,
        });
    }

    /// <summary>Where the labels of <paramref name="group"/> meet their marks, in the order they were added.</summary>
    public ReadOnlySpan<Vector2> Points(in Group group)
    {
        int n = 0;
        for (int i = group.First; i < Count; i++)
        {
            if (owner[i] == group.First)
            {
                scratch[n++] = points[i];
            }
        }
        return scratch.AsSpan(0, n);
    }

    private int Ordered(int primary, int a, int b)
    {
        if (primary != 0)
        {
            return primary;
        }
        int across = gathered[a].Left.CompareTo(gathered[b].Left);
        return across != 0 ? across : a.CompareTo(b);
    }
}

/// <summary>
/// Where labels pinned to things go on the screen so none covers one laid out before it (pixels, y down): a label stays
/// where it belongs when it can, else it moves away from what it marks (up from a label over its mark, down from one under
/// it) just far enough to clear every label in its way. Cleared each frame; the first laid out keep their place.
/// </summary>
public sealed class LabelBoard
{
    private readonly List<(Vector2 Min, Vector2 Max)> taken = [];

    /// <summary>Labels laid out since the last <see cref="Clear"/>.</summary>
    public int Count => taken.Count;

    /// <summary>Starts a frame: nothing laid out.</summary>
    public void Clear() => taken.Clear();

    /// <summary>
    /// Keeps the box [<paramref name="min"/>, <paramref name="max"/>] where it is (a readout that must stay by what it
    /// follows), so later labels keep clear of it.
    /// </summary>
    public void Hold(Vector2 min, Vector2 max) => taken.Add((min, max));

    /// <summary>
    /// Lays out the label box [<paramref name="min"/>, <paramref name="max"/>]: where it is when no label laid out before
    /// lies within <paramref name="gap"/> of it, else moved up (down when <paramref name="below"/>) just far enough. Returns
    /// how far it moved (negative up), and keeps the box so later labels keep clear of it.
    /// </summary>
    public float Place(Vector2 min, Vector2 max, bool below, float gap)
    {
        float shift = 0f;
        // Each pass clears every box in the way, and a box left behind stays clear: at most one pass per box.
        for (int pass = 0; pass <= taken.Count; pass++)
        {
            float move = 0f;
            foreach (var (boxMin, boxMax) in taken)
            {
                float top = min.Y + shift, bottom = max.Y + shift;
                if (min.X < boxMax.X + gap && boxMin.X < max.X + gap && top < boxMax.Y + gap && boxMin.Y < bottom + gap)
                {
                    move = below ? MathF.Max(move, boxMax.Y + gap - top) : MathF.Min(move, boxMin.Y - gap - bottom);
                }
            }
            if (move == 0f)
            {
                break;
            }
            shift += move;
        }
        taken.Add((min + new Vector2(0f, shift), max + new Vector2(0f, shift)));
        return shift;
    }
}
