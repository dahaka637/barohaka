using System.Numerics;
using Barohaka.Core.Aim;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class GuideMarkerTests
{
    private static readonly Vector2 SafeMin = new(80f, 80f), SafeMax = new(1840f, 1000f);

    [Test]
    public static void ALeadOnScreen_IsItsOwnMarker()
    {
        Vector2? marker = GuideMarker.Place(lead: new Vector2(900f, 500f), origin: new Vector2(960f, 540f), SafeMin, SafeMax, out bool projected);
        Check.Equal(new Vector2(900f, 500f), marker!.Value);
        Check.False(projected);
    }

    [Test]
    public static void ALeadOffScreen_IsBroughtOnAlongTheLaunchRay()
    {
        Vector2 origin = new(960f, 540f), lead = new(5000f, 540f);
        Vector2? marker = GuideMarker.Place(lead, origin, SafeMin, SafeMax, out bool projected);
        Check.True(projected);
        Check.True(marker is { } m && m.X > origin.X && m.X <= SafeMax.X && MathF.Abs(m.Y - 540f) < 1e-3f, $"{marker}");
        Check.Near(origin.X + (SafeMax.X - origin.X) * GuideMarker.Along, marker!.Value.X, 1e-2f, "82% of the way to the edge");
    }

    [Test]
    public static void ALineThatNeverCrossesTheScreen_HasNoMarker()
    {
        Check.True(GuideMarker.Place(new Vector2(-500f, -500f), new Vector2(-100f, -900f), SafeMin, SafeMax, out _) is null);
    }
}
