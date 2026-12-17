using System.Numerics;
using Barohaka.Core.Layout;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class HudLayoutTests
{
    private static readonly Vector2 Screen = new(1920, 1080);
    private static readonly Vector2 Size = new(120, 20);

    private static bool Overlap(LaidLabel a, Vector2 min, Vector2 max) => a.Min.X < max.X && min.X < a.Max.X && a.Min.Y < max.Y && min.Y < a.Max.Y;

    [Test]
    public static void ALabelNearTheEdge_StaysWholeOnScreen()
    {
        var layout = new HudLayout();
        layout.Request(1, key: 7, anchor: new Vector2(5, 8), Size, gap: 4, below: false, priority: 0);
        layout.Request(2, key: 8, anchor: new Vector2(1915, 1075), Size, gap: 4, below: true, priority: 0);
        layout.Resolve(Vector2.Zero, Screen);
        foreach (int id in new[] { 1, 2 })
        {
            Check.True(layout.TryGet(id, out LaidLabel laid));
            Check.True(laid.Min.X >= 0 && laid.Min.Y >= 0 && laid.Max.X <= Screen.X && laid.Max.Y <= Screen.Y, $"{id}: {laid.Min} {laid.Max}");
        }
    }

    [Test]
    public static void ALabel_NeverCoversAReserve()
    {
        var layout = new HudLayout();
        layout.Reserve(new Vector2(800, 400), new Vector2(1100, 600)); // the map's panel
        layout.Request(1, key: 1, anchor: new Vector2(950, 500), Size, gap: 4, below: false, priority: 0);
        layout.Resolve(Vector2.Zero, Screen);
        Check.True(layout.TryGet(1, out LaidLabel laid));
        Check.False(Overlap(laid, new Vector2(800, 400), new Vector2(1100, 600)), $"{laid.Min} {laid.Max}");
    }

    [Test]
    public static void ALabelWithNoRoomLeft_IsNotShown_RatherThanOverAPanel()
    {
        var layout = new HudLayout();
        layout.Reserve(new Vector2(0, 0), new Vector2(400, Screen.Y)); // a full-height panel
        layout.Request(1, key: 1, anchor: new Vector2(50, 500), Size, gap: 4, below: false, priority: 0);
        layout.Resolve(Vector2.Zero, Screen);
        if (layout.TryGet(1, out LaidLabel laid))
        {
            Check.False(laid.Min.X < 400, $"over the panel: {laid.Min} {laid.Max}");
        }
    }

    [Test]
    public static void TheHigherPriority_KeepsItsPlace()
    {
        var layout = new HudLayout();
        layout.Request(1, key: 1, anchor: new Vector2(500, 500), Size, gap: 4, below: false, priority: 0);
        layout.Request(2, key: 2, anchor: new Vector2(510, 500), Size, gap: 4, below: false, priority: 5);
        layout.Resolve(Vector2.Zero, Screen);
        layout.TryGet(1, out LaidLabel low);
        layout.TryGet(2, out LaidLabel high);
        Check.Equal(new Vector2(510 - 60, 500 - 4 - 20), high.Min, "where it belongs");
        Check.False(Overlap(low, high.Min, high.Max), "the other moved clear");
    }

    [Test]
    public static void TheSameWords_NearEachOther_Join()
    {
        var layout = new HudLayout();
        layout.Request(1, key: 9, anchor: new Vector2(500, 500), Size, gap: 4, below: false, priority: 0);
        layout.Request(2, key: 9, anchor: new Vector2(530, 505), Size, gap: 4, below: false, priority: 0);
        layout.Request(3, key: 4, anchor: new Vector2(520, 500), Size, gap: 4, below: false, priority: 0);
        layout.Resolve(Vector2.Zero, Screen);
        layout.TryGet(1, out LaidLabel first);
        layout.TryGet(2, out LaidLabel second);
        layout.TryGet(3, out LaidLabel other);
        Check.True(first.Head ^ second.Head, "one shows for both");
        Check.Equal(2, (first.Head ? first : second).Count);
        Check.True(other.Head && other.Count == 1, "other words stand alone");
    }

    [Test]
    public static void Resolving_DoesNotAllocateOnceWarm()
    {
        var layout = new HudLayout();
        void Frame()
        {
            layout.Clear();
            layout.Reserve(new Vector2(0, 0), new Vector2(300, 300));
            for (int i = 0; i < 30; i++)
            {
                layout.Request(i, key: i % 5, anchor: new Vector2(200 + i * 13, 300 + (i % 3) * 7), Size, gap: 4, below: i % 2 == 0, priority: i % 4);
            }
            layout.Resolve(Vector2.Zero, Screen);
        }
        Frame();
        Frame();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++)
        {
            Frame();
        }
        Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Test]
    public static void LabelIds_OfDifferentKindsAndEntities_NeverCollide()
    {
        var seen = new HashSet<int>();
        foreach (int kind in new[] { 1, 2, 7, 255 })
        {
            foreach (int entity in new[] { 0, 1, 65534, 65535 })
            {
                Check.True(seen.Add(HudLayout.LabelId(kind, entity)), $"kind {kind}, entity {entity}");
            }
        }
        Check.True(HudLayout.LabelId(1, 0) > ushort.MaxValue, "above any bare entity id");
    }
}
