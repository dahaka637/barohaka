using System.Numerics;
using Barohaka.Core.Layout;
using Barohaka.Core.Settings;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class MapPanelTests
{
    [Test]
    public static void ThePanel_SitsInItsCorner_ClearOfTheGamesBars()
    {
        var screen = new Vector2(1920f, 1080f);
        var (center, half) = MapPanel.Place(ScreenCorner.TopRight, 1f, screen);
        Check.Equal(140f, half);
        Check.Equal(new Vector2(1920f - 24f - 140f, 24f + 140f + 40f), center);
        (center, _) = MapPanel.Place(ScreenCorner.BottomLeft, 2f, screen);
        Check.Equal(new Vector2(48f + 280f, 1080f - 48f - 280f - 120f), center, "everything scales");
    }

    [Test]
    public static void TheLockStrip_IsUnderATopPanel_AndOverABottomOne()
    {
        var screen = new Vector2(1920f, 1080f);
        var (center, half) = MapPanel.Place(ScreenCorner.TopLeft, 1f, screen);
        var (min, max) = MapPanel.LockStrip(ScreenCorner.TopLeft, 1f, screen);
        Check.Equal(new Vector2(center.X - half, center.Y + half + 6f), min);
        Check.Equal(new Vector2(center.X + half, center.Y + half + 6f + 26f), max);
        (center, half) = MapPanel.Place(ScreenCorner.BottomRight, 1f, screen);
        (_, max) = MapPanel.LockStrip(ScreenCorner.BottomRight, 1f, screen);
        Check.Equal(center.Y - half - 6f, max.Y, "above a bottom panel");
    }

    [Test]
    public static void ThePanelAndStrip_StayWholeOnScreen_AtTheLargestScales()
    {
        var screen = new Vector2(1280f, 540f); // a short, wide screen with the HUD at its largest
        foreach (ScreenCorner corner in Enum.GetValues<ScreenCorner>())
        {
            var (center, half) = MapPanel.Place(corner, 2.5f, screen);
            Check.True(center.Y - half >= 0f && center.Y + half <= screen.Y, $"{corner}: the panel fits");
            var (min, max) = MapPanel.LockStrip(corner, 2.5f, screen);
            Check.True(min.Y >= 0f && max.Y <= screen.Y, $"{corner}: the strip fits ({min.Y}..{max.Y})");
        }
    }
}
