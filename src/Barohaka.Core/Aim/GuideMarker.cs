using System.Numerics;
using Barohaka.Core.Geometry;

namespace Barohaka.Core.Aim;

/// <summary>
/// Where a target's lead marker shows on the screen (pixels, y down): at the lead itself within the screen's safe area;
/// else brought onto the screen along the line from where the aim is measured (the pivot, or a held weapon's aim source)
/// to the lead, <see cref="Along"/> of the way to the safe area's edge, so the aimlock reaches anything a shot reaches,
/// seen or not. One rule for the HUD that draws it and the selection that measures the cursor to it.
/// </summary>
public static class GuideMarker
{
    /// <summary>How far along the part of the line inside the safe area the brought-on marker sits.</summary>
    public const float Along = 0.82f;

    /// <summary>The marker, or null when the line never crosses the safe area; <paramref name="projected"/> when brought on.</summary>
    public static Vector2? Place(Vector2 lead, Vector2 origin, Vector2 safeMin, Vector2 safeMax, out bool projected)
    {
        projected = lead.X < safeMin.X || lead.Y < safeMin.Y || lead.X >= safeMax.X || lead.Y >= safeMax.Y;
        if (!projected)
        {
            return lead;
        }
        Vector2 a = origin, b = lead;
        return Clip.ToRect(ref a, ref b, safeMin, safeMax) ? Vector2.Lerp(a, b, Along) : null;
    }
}
