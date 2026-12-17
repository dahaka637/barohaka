using System.Numerics;

namespace Barohaka.Core.Layout;

/// <summary>A label as laid out: its box (pixels, y down), how many labels it stands for, and whether it is the one drawn.</summary>
public readonly record struct LaidLabel(Vector2 Min, Vector2 Max, int Count, bool Head);

/// <summary>
/// The one authority over where text goes on the HUD each frame (design §6.8), so no label covers another or a fixed
/// panel by construction. Fixed boxes are reserved first (the map's panel, warnings, the aim's readouts); then labels
/// are requested with what they mark, what they say and how much they matter; <see cref="Resolve"/> joins the same words
/// near each other into one, then lays out the most important first: each where it belongs when it can, else moved
/// away from what it marks just far enough, then the other way, then to the sides, always whole on the screen; one with
/// no room left is not shown.
/// Allocates nothing once warm.
/// </summary>
public sealed class HudLayout
{
    /// <summary>Labels of the same words join when their boxes touch, and part only when this far apart (pixels).</summary>
    public const float JoinGap = 0f, StayGap = 12f;

    private readonly List<Asked> requests = [];
    private readonly List<(Vector2 Min, Vector2 Max)> reserves = [];
    private readonly List<(Vector2 Min, Vector2 Max)> taken = [];
    private readonly List<int> order = [];
    private readonly Dictionary<int, LaidLabel> laid = [];
    private readonly LabelGroups groups = new();
    private readonly Comparison<int> byImportance;
    private ScreenLabel[] labels = new ScreenLabel[32];
    private int[] group = new int[32];
    private int[] counts = new int[32];

    /// <summary>An empty layout.</summary>
    public HudLayout() => byImportance = (a, b) =>
    {
        int priority = requests[b].Priority.CompareTo(requests[a].Priority);
        return priority != 0 ? priority : a.CompareTo(b);
    };

    private readonly record struct Asked(int Id, int Key, Vector2 Anchor, Vector2 Size, float Gap, bool Below, int Priority);

    /// <summary>
    /// A label's id: <paramref name="kind"/> (1-255, each feature owns its kinds) over the game's 16-bit entity id, so two
    /// labels for the same entity (its distance, its hit chance) and the labels of different features never share one.
    /// </summary>
    public static int LabelId(int kind, int entity) => kind << 16 | entity & 0xFFFF;

    /// <summary>Starts a frame: no reserves, no requests, nothing laid out.</summary>
    public void Clear()
    {
        requests.Clear();
        reserves.Clear();
        laid.Clear();
    }

    /// <summary>Keeps [<paramref name="min"/>, <paramref name="max"/>] free of labels (a panel, a readout that stays by what it follows).</summary>
    public void Reserve(Vector2 min, Vector2 max) => reserves.Add((min, max));

    /// <summary>
    /// A label of <paramref name="size"/> for <paramref name="id"/>, saying <paramref name="key"/> (equal keys, equal words),
    /// meeting its mark at <paramref name="anchor"/>, <paramref name="gap"/> over it (under it when <paramref name="below"/>);
    /// a higher <paramref name="priority"/> is laid out first.
    /// </summary>
    public void Request(int id, int key, Vector2 anchor, Vector2 size, float gap, bool below, int priority) =>
        requests.Add(new Asked(id, key, anchor, size, gap, below, priority));

    /// <summary>Lays out every request within [<paramref name="screenMin"/>, <paramref name="screenMax"/>].</summary>
    public void Resolve(Vector2 screenMin, Vector2 screenMax)
    {
        int n = requests.Count;
        Grow(n);
        for (int i = 0; i < n; i++)
        {
            var (min, max) = Natural(requests[i]);
            labels[i] = new ScreenLabel(requests[i].Id, requests[i].Key, min, max);
        }
        groups.Join(labels.AsSpan(0, n), group.AsSpan(0, n), JoinGap, StayGap);
        Array.Clear(counts, 0, n);
        order.Clear();
        for (int i = 0; i < n; i++)
        {
            counts[group[i]]++;
            if (group[i] == i)
            {
                order.Add(i);
            }
        }
        order.Sort(byImportance);
        taken.Clear();
        taken.AddRange(reserves);
        foreach (int head in order)
        {
            if (Place(requests[head], screenMin, screenMax, out Vector2 min, out Vector2 max))
            {
                taken.Add((min, max));
                laid[requests[head].Id] = new LaidLabel(min, max, counts[head], Head: true);
            }
        }
        for (int i = 0; i < n; i++)
        {
            if (group[i] != i && laid.TryGetValue(requests[group[i]].Id, out LaidLabel head))
            {
                laid[requests[i].Id] = head with { Head = false };
            }
        }
    }

    /// <summary>Where <paramref name="id"/>'s label went (after <see cref="Resolve"/>); false when no room was left for it, and it is not shown.</summary>
    public bool TryGet(int id, out LaidLabel label) => laid.TryGetValue(id, out label);

    private static (Vector2 Min, Vector2 Max) Natural(in Asked r)
    {
        float top = r.Below ? r.Anchor.Y + r.Gap : r.Anchor.Y - r.Gap - r.Size.Y;
        var min = new Vector2(r.Anchor.X - r.Size.X / 2f, top);
        return (min, min + r.Size);
    }

    /// <summary>Where it belongs, else away from its mark, else on the mark's other side, else to the sides; false when none fits.</summary>
    private bool Place(in Asked r, Vector2 screenMin, Vector2 screenMax, out Vector2 placedMin, out Vector2 placedMax)
    {
        float width = r.Size.X;
        for (int step = 0; step < 5; step++)
        {
            // 0, left, right, twice left, twice right
            float dx = step == 0 ? 0f : (step % 2 == 1 ? -1f : 1f) * ((step + 1) / 2) * (width + r.Gap);
            for (int side = 0; side < 2; side++)
            {
                bool below = side == 0 ? r.Below : !r.Below;
                var (min, max) = Natural(r with { Below = below });
                var (sMin, sMax) = InsideX(min + new Vector2(dx, 0f), max + new Vector2(dx, 0f), screenMin, screenMax);
                float shift = Slide(sMin, sMax, below, r.Gap);
                if (sMin.Y + shift >= screenMin.Y && sMax.Y + shift <= screenMax.Y)
                {
                    placedMin = sMin + new Vector2(0f, shift);
                    placedMax = sMax + new Vector2(0f, shift);
                    return true;
                }
            }
        }
        // No room anywhere near its mark: better unshown than over a panel or another label.
        placedMin = placedMax = default;
        return false;
    }

    private static (Vector2 Min, Vector2 Max) InsideX(Vector2 min, Vector2 max, Vector2 screenMin, Vector2 screenMax)
    {
        float dx = min.X < screenMin.X ? screenMin.X - min.X : max.X > screenMax.X ? screenMax.X - max.X : 0f;
        return (min + new Vector2(dx, 0f), max + new Vector2(dx, 0f));
    }

    /// <summary>How far up (down when <paramref name="below"/>) the box must move to clear everything laid out (LabelBoard's rule).</summary>
    private float Slide(Vector2 min, Vector2 max, bool below, float gap)
    {
        float shift = 0f;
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
        return shift;
    }

    private void Grow(int n)
    {
        if (labels.Length >= n)
        {
            return;
        }
        int size = Math.Max(n, labels.Length * 2);
        labels = new ScreenLabel[size];
        group = new int[size];
        counts = new int[size];
    }
}
