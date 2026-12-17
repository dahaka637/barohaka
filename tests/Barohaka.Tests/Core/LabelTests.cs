using System.Numerics;
using Barohaka.Core.Layout;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class LabelTests
{
    /// <summary>A label 100 px wide and 20 px tall whose top-left corner is at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    private static ScreenLabel At(int id, int key, float x, float y = 0f) => new(id, key, new Vector2(x, y), new Vector2(x + 100f, y + 20f));

    private static int[] Join(LabelGroups groups, params ScreenLabel[] labels)
    {
        var group = new int[labels.Length];
        groups.Join(labels, group, join: 2f, stay: 16f);
        return group;
    }

    [Test]
    public static void Groups_JoinTheSameThingWhereTheirLabelsWouldMeet()
    {
        int[] group = Join(new LabelGroups(), At(1, 7, 0f), At(2, 7, 80f), At(3, 7, 400f), At(4, 9, 50f));
        Check.Equal(0, group[0]);
        Check.Equal(0, group[1], "the same thing, overlapping: one label");
        Check.Equal(2, group[2], "the same thing far off keeps its own");
        Check.Equal(3, group[3], "something else keeps its own, however close");
    }

    [Test]
    public static void Groups_ChainThroughAThird()
    {
        int[] group = Join(new LabelGroups(), At(1, 7, 0f), At(2, 7, 200f), At(3, 7, 99f, 10f));
        Check.Equal(0, group[1], "the first and the second meet only through the third");
        Check.Equal(0, group[2]);
    }

    [Test]
    public static void Groups_HoldUntilClearlyApart()
    {
        var groups = new LabelGroups();
        Check.Equal(0, Join(groups, At(1, 7, 0f), At(2, 7, 90f))[1], "overlapping: joined");
        Check.Equal(0, Join(groups, At(1, 7, 0f), At(2, 7, 110f))[1], "10 px apart: still together, no flicker at the edge");
        Check.Equal(1, Join(groups, At(1, 7, 0f), At(2, 7, 120f))[1], "20 px apart: apart");
        Check.Equal(1, Join(groups, At(1, 7, 0f), At(2, 7, 110f))[1], "10 px apart again: they join only where they would meet");
        Check.Equal(0, Join(groups, At(2, 7, 101f), At(1, 7, 0f))[1], "within 2 px: joined, whatever the order");
        groups.Clear();
        Check.Equal(1, Join(groups, At(1, 7, 0f), At(2, 7, 110f))[1], "forgotten");
    }

    [Test]
    public static void Set_GathersEachGroupAndOrdersThemToLayOut()
    {
        var set = new LabelSet();
        set.Add(1, 7, new Vector2(100f, 300f), new Vector2(50f, 250f), new Vector2(150f, 300f), 600f);
        set.Add(2, 7, new Vector2(180f, 320f), new Vector2(130f, 270f), new Vector2(230f, 320f), 500f);
        set.Add(3, 7, new Vector2(900f, 100f), new Vector2(850f, 50f), new Vector2(950f, 100f), 900f);
        set.Add(4, 9, new Vector2(140f, 200f), new Vector2(90f, 150f), new Vector2(190f, 200f), 700f);
        set.Join(2f, 16f, LabelSet.Order.LowestFirst);
        Check.Equal(3, set.Groups);
        LabelSet.Group eggs = set[0];
        Check.Equal(0, eggs.First, "the lowest first: the two eggs side by side");
        Check.Equal(2, eggs.Count);
        Check.Equal(140f, eggs.Middle);
        Check.Equal(300f, eggs.Top);
        Check.Equal(320f, eggs.Bottom);
        Check.Equal(500f, eggs.Near);
        Check.Equal(600f, eggs.Far);
        Check.Equal(0, eggs.Highest);
        Check.Equal(2, set.Points(eggs).Length);
        Check.Near(new Vector2(180f, 320f), set.Points(eggs)[1], 0f);
        Check.Equal(3, set[1].First, "then something else, higher up");
        Check.Equal(2, set[2].First, "the egg far off, the highest, last");

        set.Join(2f, 16f, LabelSet.Order.HighestFirst);
        Check.Equal(2, set[0].First, "labels under their marks: the highest first");
        Check.Equal(0, set[2].First);
        set.Join(2f, 16f, LabelSet.Order.NearestFirst);
        Check.Equal(0, set[0].First, "the nearest first: the eggs, 5 m");
        Check.Equal(3, set[1].First);
        Check.Equal(2, set[2].First);
    }

    [Test]
    public static void Set_JoinsTwoOfAKindOneOverTheOtherByTheirMarks()
    {
        // Two minerals on a wall, one 60 px over the other: the lower one's label covers the upper one's pin, not its label.
        var size = new Vector2(120f, 45f);
        Check.Equal(2, Stacked(size, mark: 0f, below: false).Groups, "the labels alone are apart");
        LabelSet pins = Stacked(size, mark: 28f, below: false);
        Check.Equal(1, pins.Groups, "a label covers the other's pin: one label for both");
        Check.Equal(1, pins[0].Highest, "the upper one");
        // Two hostiles one over the other, the distance under each: the upper one's covers the lower one's brackets.
        Check.Equal(2, Stacked(new Vector2(40f, 16f), mark: 0f, below: true).Groups);
        Check.Equal(1, Stacked(new Vector2(40f, 16f), mark: 50f, below: true).Groups);

        static LabelSet Stacked(Vector2 size, float mark, bool below)
        {
            var set = new LabelSet();
            set.Add(1, 7, new Vector2(100f, 400f), size, gap: 3f, mark: mark, below: below, distance: 500f);
            set.Add(2, 7, new Vector2(100f, 340f), size, gap: 3f, mark: mark, below: below, distance: 520f);
            set.Join(2f, 16f, LabelSet.Order.LowestFirst);
            return set;
        }
    }

    [Test]
    public static void Board_KeepsALabelWhereItBelongsWhenItCan()
    {
        var board = new LabelBoard();
        Check.Equal(0f, board.Place(new Vector2(0f, 100f), new Vector2(100f, 120f), below: false, gap: 2f));
        Check.Equal(0f, board.Place(new Vector2(150f, 100f), new Vector2(250f, 120f), below: false, gap: 2f), "beside the first");
        Check.Equal(0f, board.Place(new Vector2(0f, 60f), new Vector2(100f, 97f), below: false, gap: 2f), "3 px over it");
        Check.Equal(3, board.Count);
        board.Clear();
        Check.Equal(0, board.Count);
    }

    [Test]
    public static void Board_MovesALabelJustClearOfThoseInItsWay()
    {
        var board = new LabelBoard();
        board.Place(new Vector2(0f, 100f), new Vector2(100f, 120f), below: false, gap: 2f);
        Check.Equal(-32f, board.Place(new Vector2(50f, 110f), new Vector2(150f, 130f), below: false, gap: 2f), "over the first: 78..98");
        // Over the first, it would then meet the second: it clears both.
        Check.Equal(-49f, board.Place(new Vector2(20f, 105f), new Vector2(120f, 125f), below: false, gap: 2f), "over both: 56..76");
        // A label under its mark moves down instead.
        Check.Equal(7f, board.Place(new Vector2(0f, 115f), new Vector2(100f, 135f), below: true, gap: 2f), "under the first: 122..142");
    }

    [Test]
    public static void Board_KeepsAHeldBoxWhereItIs_AndLaterLabelsClearIt()
    {
        var board = new LabelBoard();
        board.Hold(new Vector2(0f, 100f), new Vector2(100f, 120f));
        Check.Equal(1, board.Count);
        Check.Equal(-32f, board.Place(new Vector2(50f, 110f), new Vector2(150f, 130f), below: false, gap: 2f), "over the held box: 78..98");
    }
}
