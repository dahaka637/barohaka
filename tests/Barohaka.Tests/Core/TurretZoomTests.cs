using Barohaka.Core.Aim;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class TurretZoomTests
{
    // The game's zoom at a turret with the cursor at the screen edge (Camera.MoveCamera): lerp(default, limit, weight).
    private static float EdgeZoom(float defaultZoom, float limit, float offset) =>
        defaultZoom + (limit - defaultZoom) * Math.Clamp(offset / TurretZoom.FullOffset, 0f, 1f);

    [Test]
    public static void Factor_WidensTheFarthestViewByThatMuch()
    {
        // Railgun-like offset 750, mouse look on (default zoom 1.3), the game's limit 0.1.
        foreach (float factor in new[] { 1.5f, 2f, 4f, 8f })
        {
            float game = EdgeZoom(1.3f, 0.1f, 750f);
            float limit = TurretZoom.Limit(1.3f, 0.1f, 750f, factor);
            float widened = EdgeZoom(1.3f, limit, TurretZoom.FullOffset);
            Check.Near(game / factor, widened, 1e-5f, $"farthest zoom at {factor}x");
        }
    }

    [Test]
    public static void LoweringTheLimitAlone_BarelyWidens()
    {
        // The defect this replaces: the limit halved at the game's offset widened the view by about 13 %, not 2x.
        float game = EdgeZoom(1.3f, 0.1f, 750f);
        float limitOnly = EdgeZoom(1.3f, 0.05f, 750f);
        Check.AtMost(1.2f, game / limitOnly, "halving the limit alone");
    }
}
