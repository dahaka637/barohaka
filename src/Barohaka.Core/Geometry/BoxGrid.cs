using System.Numerics;

namespace Barohaka.Core.Geometry;

/// <summary>
/// Uniform-grid index of static boxes by id (level cells). Built once; a query visits each id whose bucket overlaps the
/// asked rectangle once (stamp array, no allocation per query).
/// </summary>
public sealed class BoxGrid
{
    private readonly int[][] buckets;
    private readonly int[] stamps;
    private readonly Vector2 origin;
    private readonly float cellSize;
    private readonly int columns, rows;
    private int stamp;

    /// <summary>Indexes boxes 0..n−1 given by their corners, in buckets of <paramref name="cellSize"/> world units.</summary>
    public BoxGrid(IReadOnlyList<(Vector2 Min, Vector2 Max)> boxes, float cellSize)
    {
        this.cellSize = cellSize;
        stamps = new int[boxes.Count];
        if (boxes.Count == 0)
        {
            buckets = [];
            return;
        }
        Vector2 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var box in boxes)
        {
            min = Vector2.Min(min, box.Min);
            max = Vector2.Max(max, box.Max);
        }
        origin = min;
        columns = Math.Max(1, (int)MathF.Ceiling((max.X - min.X) / cellSize) + 1);
        rows = Math.Max(1, (int)MathF.Ceiling((max.Y - min.Y) / cellSize) + 1);
        var lists = new List<int>[columns * rows];
        for (int i = 0; i < boxes.Count; i++)
        {
            Cells(boxes[i].Min, boxes[i].Max, out int x0, out int y0, out int x1, out int y1);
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

    /// <summary>Calls <paramref name="visit"/> once for every box id whose bucket overlaps [min, max].</summary>
    public void Query<TState>(Vector2 min, Vector2 max, ref TState state, BoxVisitor<TState> visit)
    {
        if (stamps.Length == 0)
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
                        visit(ref state, index);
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

/// <summary>Visitor for <see cref="BoxGrid.Query{TState}"/>.</summary>
public delegate void BoxVisitor<TState>(ref TState state, int id);
