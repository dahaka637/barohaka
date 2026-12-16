using Barohaka.Core.Geometry;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Rendering;

/// <summary>
/// One kind of the visor's labels on the world, laid out each frame (docs/04-visual-language.md §5): labels that say the
/// same thing and would meet become one (<see cref="LabelSet"/>), and every label is laid out on the frame's
/// <see cref="LabelBoard"/>, which the visor's kinds of labels share: where it belongs when it can, else moved clear of
/// those laid out before it, away from what it marks, with a leader back to it.
/// </summary>
internal sealed class Callouts(LabelBoard board, bool below)
{
    /// <summary>
    /// Pixels before the HUD's scale: from a mark to its label; from the highest of a group's marks to the comb joining
    /// them; how close two labels saying the same thing come before they join, and how far apart before they part again;
    /// how close any two labels may come.
    /// </summary>
    public const float Gap = 3f, CombRise = 6f, JoinWithin = 2f, PartBeyond = 16f, Clearance = 2f;

    private readonly LabelSet set = new();
    private Vector2[] points = new Vector2[16];
    private float scale = 1f;

    /// <summary>How many groups the labels make (after <see cref="Join"/>).</summary>
    public int Groups => set.Groups;

    /// <summary>The <paramref name="n"/>-th group in the order to lay them out (the lowest first over marks, the highest under them).</summary>
    public LabelSet.Group this[int n] => set[n];

    /// <summary>Where label <paramref name="label"/> meets its mark.</summary>
    public Vector2 Point(int label) => Xna(set.Point(label));

    /// <summary>The first label of the group label <paramref name="label"/> belongs to (after <see cref="Join"/>).</summary>
    public int GroupOf(int label) => set.GroupOf(label);

    /// <summary>Starts a frame's labels of this kind at the HUD's <paramref name="hudScale"/>.</summary>
    public void Begin(float hudScale)
    {
        set.Clear();
        scale = hudScale;
    }

    /// <summary>Forgets the groups (another round).</summary>
    public void Forget() => set.Forget();

    /// <summary>
    /// Adds a label of <paramref name="size"/> meeting its mark at <paramref name="point"/> (the mark's top for a label over
    /// it, its bottom for one under it): <paramref name="id"/> is what it marks, <paramref name="key"/> what it says (equal
    /// keys, equal words), <paramref name="distance"/> how far that is, <paramref name="mark"/> how far the mark reaches
    /// from the point (two of the same one over the other join). Returns its index, the order of adding.
    /// </summary>
    public int Add(int id, int key, Vector2 point, Vector2 size, float distance, float mark = 0f) =>
        set.Add(id, key, Num(point), Num(size), Gap * scale, mark, below, distance);

    /// <summary>Adds a label not centred on its mark, its box where it belongs [<paramref name="min"/>, <paramref name="max"/>].</summary>
    public int Add(int id, int key, Vector2 point, Vector2 min, Vector2 max, float distance) =>
        set.Add(id, key, Num(point), Num(min), Num(max), distance);

    /// <summary>Groups the frame's labels and orders the groups to lay out (<paramref name="byDistance"/>: the nearest first instead).</summary>
    public void Join(bool byDistance = false) =>
        set.Join(JoinWithin * scale, PartBeyond * scale,
            byDistance ? LabelSet.Order.NearestFirst : below ? LabelSet.Order.HighestFirst : LabelSet.Order.LowestFirst);

    /// <summary>Where the labels of <paramref name="group"/> meet their marks.</summary>
    public ReadOnlySpan<Vector2> Points(in LabelSet.Group group)
    {
        ReadOnlySpan<NumVector2> from = set.Points(group);
        if (points.Length < from.Length)
        {
            Array.Resize(ref points, Math.Max(from.Length, points.Length * 2));
        }
        for (int i = 0; i < from.Length; i++)
        {
            points[i] = Xna(from[i]);
        }
        return points.AsSpan(0, from.Length);
    }

    /// <summary>
    /// Lays out a label of <paramref name="size"/> meeting what it marks at <paramref name="at"/>: over it (under it for
    /// labels under their marks), moved clear of the labels laid out before it with a leader back to <paramref name="at"/>.
    /// Returns where the label's edge toward its mark ends up: its bottom centre over a mark, its top centre under one.
    /// </summary>
    public Vector2 Place(SpriteBatch sb, Vector2 at, Vector2 size, Color leader, float width)
    {
        float y = below ? at.Y + Gap * scale : at.Y - Gap * scale;
        var min = new NumVector2(at.X - size.X / 2f, below ? y : y - size.Y);
        float shift = board.Place(min, min + Num(size), below, Clearance * scale);
        var edge = new Vector2(at.X, y + shift);
        if (MathF.Abs(shift) > 0.5f)
        {
            Draw.Line(sb, at, edge, leader, width);
        }
        return edge;
    }

    /// <summary>
    /// Lays out the label box [<paramref name="min"/>, <paramref name="max"/>] as it lies where it belongs (for a label not
    /// centred on its mark), clear of the labels laid out before it; returns how far it moved (negative up). The caller
    /// draws its leader.
    /// </summary>
    public float Place(Vector2 min, Vector2 max) => board.Place(Num(min), Num(max), below, Clearance * scale);

    /// <summary>
    /// Lays out the words of an arrow at the screen's edge, [<paramref name="min"/>, <paramref name="max"/>] where they
    /// belong, moved clear of the labels laid out before them into the screen: down at the top edge, up elsewhere, as
    /// <paramref name="direction"/> (where the arrow points) says. Returns how far they moved.
    /// </summary>
    public float PlaceAtEdge(Vector2 min, Vector2 max, Vector2 direction) =>
        board.Place(Num(min), Num(max), direction.Y < 0f, Clearance * scale);

    private static NumVector2 Num(Vector2 v) => new(v.X, v.Y);

    private static Vector2 Xna(NumVector2 v) => new(v.X, v.Y);
}
