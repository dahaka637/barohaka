using System.Numerics;
using Barohaka.Core.Settings;

namespace Barohaka.Core.Layout;

/// <summary>
/// Where the tactical map's panel sits on screen, in the chosen corner, clear of the game's own bars (more room at the
/// bottom, for the inventory); and the aimlock's strip beside it, the panel's width, under a top panel and over a bottom
/// one (in the same place when the map is closed). Pixels, y down.
/// </summary>
public static class MapPanel
{
    /// <summary>The panel's side and its margin from the screen's edges, pixels at scale 1.</summary>
    public const float Size = 280f, Margin = 24f;

    /// <summary>Room left for the game's bars over a top panel and under a bottom one.</summary>
    public const float TopBar = 40f, BottomBar = 60f;

    /// <summary>The lock strip's height and its gap from the panel.</summary>
    public const float StripHeight = 26f, StripGap = 6f;

    /// <summary>The panel's centre and half side at HUD scale <paramref name="scale"/> on a <paramref name="screen"/>-sized screen.</summary>
    public static (Vector2 Center, float Half) Place(ScreenCorner corner, float scale, Vector2 screen)
    {
        scale = Fit(scale, screen);
        float half = Size * scale / 2f, margin = Margin * scale;
        float x = Left(corner) ? margin + half : screen.X - margin - half;
        float y = Top(corner) ? margin + half + TopBar * scale : screen.Y - margin - half - BottomBar * scale;
        return (new Vector2(x, y), half);
    }

    /// <summary>The aimlock's strip.</summary>
    public static (Vector2 Min, Vector2 Max) LockStrip(ScreenCorner corner, float scale, Vector2 screen)
    {
        var (center, half) = Place(corner, scale, screen);
        scale = Fit(scale, screen);
        float height = StripHeight * scale, gap = StripGap * scale;
        float y = Top(corner) ? center.Y + half + gap : center.Y - half - gap - height;
        return (new Vector2(center.X - half, y), new Vector2(center.X + half, y + height));
    }

    /// <summary>The scale, smaller where the panel, its bar room and the strip would not fit the screen (a short screen, the largest HUD).</summary>
    private static float Fit(float scale, Vector2 screen)
    {
        float tall = 2f * Margin + MathF.Max(TopBar, BottomBar) + Size + StripGap + StripHeight;
        return MathF.Min(scale, MathF.Min(screen.Y / tall, screen.X / (Size + 2f * Margin)));
    }

    private static bool Left(ScreenCorner corner) => corner is ScreenCorner.TopLeft or ScreenCorner.BottomLeft;

    private static bool Top(ScreenCorner corner) => corner is ScreenCorner.TopLeft or ScreenCorner.TopRight;
}
