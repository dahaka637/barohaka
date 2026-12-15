using System.Numerics;

namespace Barohaka.Core.Geometry;

/// <summary>A line segment, world units.</summary>
public readonly record struct Segment(Vector2 A, Vector2 B);

/// <summary>
/// Uniform-grid index of static segments (level terrain). Built once per level; a query visits only the buckets that
/// overlap the asked rectangle and reports each segment once (stamp array, no allocation per query).
/// </summary>
public sealed class SegmentGrid
{
    private readonly Segment[] segments;
    private readonly int[][] buckets;
    private readonly int[] stamps;
    private readonly Vector2 origin;
    private readonly float cellSize;
    private readonly int columns, rows;
    private int stamp;

    /// <summary>Indexes <paramref name="source"/> in buckets of <paramref name="cellSize"/> world units.</summary>
    public SegmentGrid(IReadOnlyList<Segment> source, float cellSize)
    {
        this.cellSize = cellSize;
        segments = source.ToArray();
        stamps = new int[segments.Length];
        if (segments.Length == 0)
        {
            buckets = [];
            return;
        }
        Vector2 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (Segment s in segments)
        {
            min = Vector2.Min(min, Vector2.Min(s.A, s.B));
            max = Vector2.Max(max, Vector2.Max(s.A, s.B));
        }
        origin = min;
        columns = Math.Max(1, (int)MathF.Ceiling((max.X - min.X) / cellSize) + 1);
        rows = Math.Max(1, (int)MathF.Ceiling((max.Y - min.Y) / cellSize) + 1);
        var lists = new List<int>[columns * rows];
        for (int i = 0; i < segments.Length; i++)
        {
            Segment s = segments[i];
            Cells(Vector2.Min(s.A, s.B), Vector2.Max(s.A, s.B), out int x0, out int y0, out int x1, out int y1);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    (lists[y * columns + x] ??= []).Add(i);
                }
            }
        }
        buckets = lists.Select(list => list?.ToArray() ?? []).ToArray();
    }

    /// <summary>Number of indexed segments.</summary>
    public int Count => segments.Length;

    /// <summary>Calls <paramref name="visit"/> once for every segment whose bucket overlaps [min, max].</summary>
    public void Query<TState>(Vector2 min, Vector2 max, ref TState state, SegmentVisitor<TState> visit)
    {
        if (segments.Length == 0)
        {
            return;
        }
        if (++stamp == int.MaxValue)
        {
            Array.Clear(stamps);
            stamp = 1;
        }
        Cells(min, max, out int x0, out int y0, out int x1, out int y1);
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                foreach (int index in buckets[y * columns + x])
                {
                    if (stamps[index] != stamp)
                    {
                        stamps[index] = stamp;
                        visit(ref state, segments[index]);
                    }
                }
            }
        }
    }

    private void Cells(Vector2 min, Vector2 max, out int x0, out int y0, out int x1, out int y1)
    {
        x0 = Math.Clamp((int)MathF.Floor((min.X - origin.X) / cellSize), 0, columns - 1);
        y0 = Math.Clamp((int)MathF.Floor((min.Y - origin.Y) / cellSize), 0, rows - 1);
        x1 = Math.Clamp((int)MathF.Floor((max.X - origin.X) / cellSize), 0, columns - 1);
        y1 = Math.Clamp((int)MathF.Floor((max.Y - origin.Y) / cellSize), 0, rows - 1);
    }
}

/// <summary>Visitor for <see cref="SegmentGrid.Query{TState}"/>; state by reference avoids closures.</summary>
public delegate void SegmentVisitor<TState>(ref TState state, in Segment segment);
