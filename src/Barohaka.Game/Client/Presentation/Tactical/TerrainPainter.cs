using Barohaka.Client.World;
using Barohaka.Client.World.Hazards;
using Barohaka.Client.World.Tactical;
using Barohaka.Core.Combat;
using Barohaka.Core.Relations;
using Barohaka.Core.World;
using Barohaka.Core.Geometry;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Client.Presentation.Tactical;

/// <summary>
/// The level's terrain on the maps: solid cells filled in their kind's colour (rock, sea floor, ice, islands) with
/// horizontal strips clipped to the display, and the solid edges as quiet steel lines; the moving walls read live.
/// </summary>
internal sealed class TerrainPainter(Pen pen)
{
    private struct TerrainState
    {
        public Pen Pen;
        public SpriteBatch Batch;
        public Viewport View;
        public float Width;
        public Color Color;
    }

    private struct FillState
    {
        public Pen Pen;
        public SpriteBatch Batch;
        public Viewport View;
        public TerrainIndex Terrain;
        public float Step;
    }

    private struct StripState
    {
        public Pen Pen;
        public SpriteBatch Batch;
        public Viewport View;
        public Color Color;
    }

    /// <summary>
    /// Solid terrain filled in its kind's colour, so rock reads as rock and water as the dark between (the edges are drawn
    /// over it). Cells are convex: each is filled with horizontal strips, clipped to the display's disc or square.
    /// </summary>
    public void Fill(SpriteBatch sb, TerrainIndex terrain, in Viewport view, float s)
    {
        var state = new FillState { Pen = pen, Batch = sb, View = view, Terrain = terrain, Step = MathF.Max(2f, 2f * s) };
        if (terrain.CellGrid is { } grid)
        {
            var (min, max) = view.WorldBounds();
            grid.Query(new NumVector2(min.X, min.Y), new NumVector2(max.X, max.Y), ref state,
                static (ref FillState st, int id) => FillCell(ref st, st.Terrain.Cells[id], st.Terrain.CellVertices));
        }
        for (int i = 0; i < terrain.DynamicCells.Count; i++)
        {
            TerrainCell cell = terrain.DynamicCells[i];
            FillCell(ref state, cell, terrain.DynamicVertices);
        }
    }

    private static void FillCell(ref FillState state, in TerrainCell cell, IReadOnlyList<NumVector2> vertices)
    {
        Span<NumVector2> screen = stackalloc NumVector2[Math.Min(cell.Count, 48)];
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        for (int i = 0; i < screen.Length; i++)
        {
            NumVector2 world = vertices[cell.Start + i];
            Vector2 point = state.View.ToScreen(new Vector2(world.X, world.Y));
            screen[i] = new NumVector2(point.X, point.Y);
            minX = MathF.Min(minX, point.X);
            maxX = MathF.Max(maxX, point.X);
            minY = MathF.Min(minY, point.Y);
            maxY = MathF.Max(maxY, point.Y);
        }
        Viewport view = state.View;
        if (maxX < view.ScreenCenter.X - view.HalfSize.X || minX > view.ScreenCenter.X + view.HalfSize.X
            || maxY < view.ScreenCenter.Y - view.HalfSize.Y || minY > view.ScreenCenter.Y + view.HalfSize.Y)
        {
            return;
        }
        Color fill = TerrainColor(cell.Kind) * 0.55f;
        if (maxX - minX < 8f && maxY - minY < 8f)
        {
            // A cell a few pixels wide (a wide map or sonar): one block looks the same as its strips, at a fraction of the
            // sprites (thousands of cells are in view then).
            var centre = new Vector2((minX + maxX) / 2f, (minY + maxY) / 2f);
            if (view.Contains(centre))
            {
                Vector2 low = Vector2.Max(new Vector2(MathF.Floor(minX), MathF.Floor(minY)), view.ScreenCenter - view.HalfSize);
                Vector2 high = Vector2.Min(new Vector2(MathF.Ceiling(maxX), MathF.Ceiling(maxY)), view.ScreenCenter + view.HalfSize);
                if (high.X > low.X && high.Y > low.Y)
                {
                    state.Pen.Fill(state.Batch, low, high, fill);
                }
            }
            return;
        }
        var strips = new StripState { Pen = state.Pen, Batch = state.Batch, View = view, Color = fill };
        ConvexFill.Strips(screen, state.Step, view.ScreenCenter.Y - view.HalfSize.Y, view.ScreenCenter.Y + view.HalfSize.Y, ref strips,
            static (ref StripState st, float top, float bottom, float left, float right) =>
            {
                Viewport v = st.View;
                float from = v.ScreenCenter.X - v.HalfSize.X, to = v.ScreenCenter.X + v.HalfSize.X;
                if (v.Shape == ViewportShape.Circle)
                {
                    float dy = (top + bottom) / 2f - v.ScreenCenter.Y;
                    float chord = v.Radius * v.Radius - dy * dy;
                    if (chord <= 0f)
                    {
                        return;
                    }
                    float half = MathF.Sqrt(chord);
                    from = v.ScreenCenter.X - half;
                    to = v.ScreenCenter.X + half;
                }
                left = MathF.Max(left, from);
                right = MathF.Min(right, to);
                if (right > left)
                {
                    // Whole pixels: strips that meet exactly leave no seams and no overlapping darker lines.
                    st.Pen.Fill(st.Batch, new Vector2(MathF.Floor(left), MathF.Floor(top)), new Vector2(MathF.Ceiling(right), MathF.Floor(bottom)), st.Color);
                }
            });
    }

    private static Color TerrainColor(TerrainKind kind) => kind switch
    {
        TerrainKind.SeaFloor => Theme.SeaFloor,
        TerrainKind.Ice => Theme.Ice,
        TerrainKind.Island => Theme.Island,
        _ => Theme.Rock,
    };

    public void Edges(SpriteBatch sb, TerrainIndex terrain, in Viewport view, float width)
    {
        if (terrain.Grid is not { } grid)
        {
            return;
        }
        var (min, max) = view.WorldBounds();
        var state = new TerrainState { Pen = pen, Batch = sb, View = view, Width = width, Color = Theme.Steel * 0.75f };
        grid.Query(new NumVector2(min.X, min.Y), new NumVector2(max.X, max.Y), ref state, static (ref TerrainState st, in Segment segment) =>
        {
            Vector2 a = st.View.ToScreen(new Vector2(segment.A.X, segment.A.Y));
            Vector2 b = st.View.ToScreen(new Vector2(segment.B.X, segment.B.Y));
            if (Vector2.DistanceSquared(a, b) < 0.25f || !st.View.ClipSegment(ref a, ref b))
            {
                return;
            }
            st.Pen.Line(st.Batch, a, b, st.Color, st.Width, shadow: false);
        });
        for (int i = 0; i < terrain.Dynamic.Count; i++)
        {
            Segment segment = terrain.Dynamic[i];
            Vector2 a = view.ToScreen(new Vector2(segment.A.X, segment.A.Y));
            Vector2 b = view.ToScreen(new Vector2(segment.B.X, segment.B.Y));
            if (Vector2.DistanceSquared(a, b) >= 0.25f && view.ClipSegment(ref a, ref b))
            {
                pen.Line(sb, a, b, state.Color, width, shadow: false);
            }
        }
    }
}
