using Barohaka.Core.World;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class SonarPingRulesTests
{
    [Test]
    public static void RoomsSealedFromTheSea_AreNotHit()
    {
        Check.Equal((float?)null, SonarPingRules.HitAbove([]), "no opening to the sea at all");
        Check.Equal((float?)null, SonarPingRules.HitAbove([new SeaOpening(Bottom: 100f, Open: 0.39f, Surface: 300f, Flooded: true)]), "a breach under 40% open");
        Check.Equal((float?)null, SonarPingRules.HitAbove([new SeaOpening(Bottom: 100f, Open: 1f, Surface: 100f, Flooded: true)]), "the water does not reach the breach");
    }

    [Test]
    public static void ABreachUnderWater_ExposesTheWaterAboveItsLowerEdge_OrAllOfItWhenMetWithTheRoomsFlooded()
    {
        SeaOpening low = new(Bottom: 50f, Open: 0.5f, Surface: 200f, Flooded: false), high = new(Bottom: 150f, Open: 1f, Surface: 200f, Flooded: false);
        Check.Equal((float?)50f, SonarPingRules.HitAbove([high, low]), "the lowest breach that counts");
        Check.Equal((float?)float.NegativeInfinity, SonarPingRules.HitAbove([high with { Flooded = true }, low]), "met with all but one room so far flooded: all the water");
    }

    [Test]
    public static void ABreachInOnesOwnRoom_IsMetWithTheRoomsFlooded_AsRealSonarCountsThem()
    {
        // Real Sonar walks from the swimmer's room counting flooded rooms as it goes: in the first room "all but one" holds.
        Check.True(SonarPingRules.FloodedSoFar(flooded: 0, walked: 1));
        Check.True(SonarPingRules.FloodedSoFar(flooded: 2, walked: 3));
        Check.False(SonarPingRules.FloodedSoFar(flooded: 1, walked: 3));
    }

    [Test]
    public static void ADirectionalPingsCone_IsRealSonars_ItsWrapIncluded()
    {
        System.Numerics.Vector2 right = new(1f, 0f), down = new(0f, -1f);
        Check.Equal(1.5f, SonarPingRules.Cone(new(1f, 0.2f), right), "11 degrees up");
        Check.Equal(1.5f, SonarPingRules.Cone(new(1f, -0.2f), right), "11 degrees down");
        Check.Equal(0.6f, SonarPingRules.Cone(new(1f, 0.4f), right), "22 degrees off");
        // Pointing down, Real Sonar compares an angle in [0, 360) with one in (-180, 180]: a wedge from 255 to 360 degrees counts.
        Check.Equal(1.5f, SonarPingRules.Cone(new(0.5f, -0.866f), down), "300 degrees");
        Check.Equal(0.6f, SonarPingRules.Cone(new(-0.342f, -0.94f), down), "250 degrees");
    }

    [Test]
    public static void OnlyWaterOneSwimsIn_IsHit()
    {
        Check.False(SonarPingRules.Swims(depth: 80f, height: 400f), "a puddle: a human stands in it, not in the water");
        Check.True(SonarPingRules.Swims(depth: 130f, height: 400f), "chest deep");
        Check.True(SonarPingRules.Swims(depth: 96f, height: 100f), "a low duct full of water");
    }

    [Test]
    public static void APingHits_HarderNearTheSonar()
    {
        Check.Equal(1f, SonarPingRules.Strength(0f, 12000f));
        Check.Near(0.25f, SonarPingRules.Strength(9000f, 12000f), 1e-5f);
        Check.Equal(0f, SonarPingRules.Strength(15000f, 12000f), "beyond its reach");
    }

    [Test]
    public static void ExposedWater_GlowsWhenTheWaveReachesIt_ThenFades()
    {
        float range = 12000f, distance = 3000f, reached = distance / range * SonarPingRules.WaveSeconds;
        Check.Equal(0f, SonarPingRules.Glow(distance, range, reached - 0.01f), "the wave has not reached it yet");
        Check.Near(0.75f, SonarPingRules.Glow(distance, range, reached), 1e-4f, "as strong as the ping is there");
        Check.Equal(0f, SonarPingRules.Glow(distance, range, reached + SonarPingRules.GlowSeconds + 0.01f), "gone");
        Check.Near(range / 2f, SonarPingRules.Front(SonarPingRules.WaveSeconds / 2f, range), 1e-2f, "the front moves evenly");
    }
}
