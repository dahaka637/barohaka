using Barohaka.Core.Geometry;
using Barotrauma;
using Voronoi2;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Client.World.Tactical;

/// <summary>What a piece of terrain is, for its colour on the sonar and the map.</summary>
internal enum TerrainKind : byte { Rock, SeaFloor, Ice, Island }

/// <summary>A filled terrain cell: a convex polygon in <see cref="TerrainIndex.CellVertices"/>, world display units.</summary>
internal readonly record struct TerrainCell(int Start, int Count, TerrainKind Kind);

/// <summary>
/// The level's solid wall edges in world display units, and its cells as convex polygons to fill. The static cells (and the sea floor) are indexed once per level —
/// the level is generated locally from its seed, so every client has all of it. Extra walls that move or can be destroyed
/// are read live on every scene refresh, at their current translation, without the destroyed ones.
/// </summary>
internal sealed class TerrainIndex
{
    /// <summary>Bucket size of the index, display units (the game's own cell grid is 2000).</summary>
    private const float BucketSize = 4000f;

    private Level? builtFor;
    private readonly List<Segment> dynamicSegments = [];
    private readonly List<NumVector2> dynamicVertices = [];
    private readonly List<TerrainCell> dynamicCells = [];
    private NumVector2[] cellVertices = [];
    private TerrainCell[] cells = [];

    public SegmentGrid? Grid { get; private set; }

    /// <summary>Index of the static cells by bounding box; ids are positions in <see cref="Cells"/>.</summary>
    public BoxGrid? CellGrid { get; private set; }

    public IReadOnlyList<TerrainCell> Cells => cells;

    public IReadOnlyList<NumVector2> CellVertices => cellVertices;

    /// <summary>Polygons of the moving and destructible walls, refreshed with <see cref="Dynamic"/>.</summary>
    public IReadOnlyList<TerrainCell> DynamicCells => dynamicCells;

    public IReadOnlyList<NumVector2> DynamicVertices => dynamicVertices;

    /// <summary>Edges of moving or destructible walls, refreshed by <see cref="RefreshDynamic"/>.</summary>
    public IReadOnlyList<Segment> Dynamic => dynamicSegments;

    public void RefreshDynamic()
    {
        dynamicSegments.Clear();
        dynamicVertices.Clear();
        dynamicCells.Clear();
        if (builtFor is null)
        {
            return;
        }
        foreach (LevelWall wall in builtFor.ExtraWalls)
        {
            if (wall == builtFor.SeaFloor || wall is DestructibleLevelWall { Destroyed: true })
            {
                continue;
            }
            TerrainKind kind = wall is DestructibleLevelWall ? TerrainKind.Ice : TerrainKind.Island;
            foreach (VoronoiCell cell in wall.Cells)
            {
                AddPolygon(cell, kind, dynamicVertices, dynamicCells);
                foreach (GraphEdge edge in cell.Edges)
                {
                    if (edge.IsSolid)
                    {
                        var a = edge.Point1 + cell.Translation;
                        var b = edge.Point2 + cell.Translation;
                        dynamicSegments.Add(new Segment(new NumVector2(a.X, a.Y), new NumVector2(b.X, b.Y)));
                    }
                }
            }
        }
    }

    public void EnsureFor(Level? level)
    {
        if (level == builtFor)
        {
            return;
        }
        builtFor = level;
        Grid = level is null ? null : Build(level);
        BuildCells(level);
        dynamicSegments.Clear();
        dynamicVertices.Clear();
        dynamicCells.Clear();
    }

    private void BuildCells(Level? level)
    {
        var vertices = new List<NumVector2>();
        var shapes = new List<TerrainCell>();
        if (level is not null)
        {
            foreach (VoronoiCell cell in level.GetAllCells())
            {
                AddPolygon(cell, TerrainKind.Rock, vertices, shapes);
            }
            if (level.SeaFloor is { } seaFloor)
            {
                foreach (VoronoiCell cell in seaFloor.Cells)
                {
                    AddPolygon(cell, TerrainKind.SeaFloor, vertices, shapes);
                }
            }
        }
        cellVertices = vertices.ToArray();
        cells = shapes.ToArray();
        var boxes = new (NumVector2 Min, NumVector2 Max)[cells.Length];
        for (int i = 0; i < cells.Length; i++)
        {
            NumVector2 min = new(float.MaxValue), max = new(float.MinValue);
            for (int v = 0; v < cells[i].Count; v++)
            {
                min = NumVector2.Min(min, cellVertices[cells[i].Start + v]);
                max = NumVector2.Max(max, cellVertices[cells[i].Start + v]);
            }
            boxes[i] = (min, max);
        }
        CellGrid = cells.Length == 0 ? null : new BoxGrid(boxes, BucketSize);
    }

    /// <summary>A cell's corners in order around it (Voronoi cells are convex): its edge ends sorted by angle.</summary>
    private static void AddPolygon(VoronoiCell cell, TerrainKind kind, List<NumVector2> vertices, List<TerrainCell> shapes)
    {
        int start = vertices.Count;
        foreach (GraphEdge edge in cell.Edges)
        {
            AddUnique(vertices, start, edge.Point1 + cell.Translation);
            AddUnique(vertices, start, edge.Point2 + cell.Translation);
        }
        int count = vertices.Count - start;
        if (count < 3)
        {
            vertices.RemoveRange(start, count);
            return;
        }
        NumVector2 center = NumVector2.Zero;
        for (int i = start; i < vertices.Count; i++)
        {
            center += vertices[i];
        }
        center /= count;
        vertices.Sort(start, count, Comparer<NumVector2>.Create((a, b) =>
            MathF.Atan2(a.Y - center.Y, a.X - center.X).CompareTo(MathF.Atan2(b.Y - center.Y, b.X - center.X))));
        shapes.Add(new TerrainCell(start, count, kind));

        static void AddUnique(List<NumVector2> list, int from, Microsoft.Xna.Framework.Vector2 point)
        {
            var value = new NumVector2(point.X, point.Y);
            for (int i = from; i < list.Count; i++)
            {
                if (NumVector2.DistanceSquared(list[i], value) < 1f)
                {
                    return;
                }
            }
            list.Add(value);
        }
    }

    private static SegmentGrid Build(Level level)
    {
        var seen = new HashSet<GraphEdge>(ReferenceEqualityComparer.Instance);
        var segments = new List<Segment>();
        void Add(VoronoiCell cell)
        {
            foreach (GraphEdge edge in cell.Edges)
            {
                if (edge.IsSolid && seen.Add(edge))
                {
                    var a = edge.Point1 + cell.Translation;
                    var b = edge.Point2 + cell.Translation;
                    segments.Add(new Segment(new NumVector2(a.X, a.Y), new NumVector2(b.X, b.Y)));
                }
            }
        }
        foreach (VoronoiCell cell in level.GetAllCells())
        {
            Add(cell);
        }
        if (level.SeaFloor is { } seaFloor)
        {
            foreach (VoronoiCell cell in seaFloor.Cells)
            {
                Add(cell);
            }
        }
        return new SegmentGrid(segments, BucketSize);
    }
}
