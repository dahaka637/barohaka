using Barohaka.Core.Aim;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class GunneryRulesTests
{
    private static float Deg(float degrees) => degrees * MathF.PI / 180f;

    [Test]
    public static void ABuffedBot_ReachesHalfAgainTheTurretsOwnRange()
    {
        Check.Near(5250f, GunneryRules.EffectiveRange(3500f, buffed: true), 1e-3f);
        Check.Near(3500f, GunneryRules.EffectiveRange(3500f, buffed: false), 1e-3f, "without the buff, the turret's own");
        Check.Near(3000f, GunneryRules.EffectiveRange(2000f, buffed: true), 1e-3f, "whatever the turret (or another mod) set");
    }

    [Test]
    public static void TheWindow_IsWhatTheTargetCoversAtItsDistance()
    {
        float max = Deg(10f);
        // A 1 m hit radius at 40 m: three quarters of it, atan(0.75 / 40) ≈ 1.07°.
        Check.Near(MathF.Atan(0.75f / 40f), GunneryRules.FireWindow(distance: 40f, hitRadius: 1f, burstReach: 0f, max), 1e-5f);
        Check.Near(GunneryRules.MinWindow, GunneryRules.FireWindow(distance: 300f, hitRadius: 0.2f, burstReach: 0f, max), 1e-6f, "never under the floor");
        Check.Near(max, GunneryRules.FireWindow(distance: 3f, hitRadius: 5f, burstReach: 0f, max), 1e-6f, "never over the turret's own tolerance");
        Check.True(GunneryRules.FireWindow(40f, 1f, burstReach: 3f, max) > GunneryRules.FireWindow(40f, 1f, 0f, max), "a fused round's fragments widen it");
    }

    [Test]
    public static void TheGate_OnlyEverTakesAShotAway()
    {
        float window = Deg(2f);
        Check.False(GunneryRules.Veto(gameFires: false, roundLeaves: true, hit: false, blocked: true, error: Deg(30f), window), "no shot asked: nothing to take");
        Check.False(GunneryRules.Veto(true, true, hit: true, blocked: false, error: Deg(1f), window), "on the target: it fires");
        Check.False(GunneryRules.Veto(true, true, hit: true, blocked: false, error: -Deg(1.9f), window), "either side");
        Check.True(GunneryRules.Veto(true, true, hit: true, blocked: false, error: Deg(3f), window), "off the target: held");
        Check.True(GunneryRules.Veto(true, true, hit: false, blocked: false, error: 0f, window), "no hit to be had");
        Check.True(GunneryRules.Veto(true, true, hit: true, blocked: true, error: 0f, window), "the line is blocked");
        Check.False(GunneryRules.Veto(true, roundLeaves: false, hit: false, blocked: true, error: Deg(30f), window),
            "no round would leave (winding up, reloading): letting go would only lose the charge");
    }

    [Test]
    public static void ARoundLeaves_OnlyWhenTheNextUpdateFillsTheChargeAndEndsTheReload()
    {
        const float dt = 1f / 60f;
        Check.True(GunneryRules.RoundLeaves(reload: 0f, charge: 0f, maxCharge: 0f, trying: false, chargeRate: 1f, dt), "no charge, no reload");
        Check.False(GunneryRules.RoundLeaves(reload: 0.5f, charge: 0f, maxCharge: 0f, false, 1f, dt), "still reloading after the update");
        Check.True(GunneryRules.RoundLeaves(reload: dt, charge: 0f, maxCharge: 0f, false, 1f, dt), "the update ends the reload");
        Check.False(GunneryRules.RoundLeaves(0f, charge: 0.5f, maxCharge: 1f, trying: true, 1f, dt), "winding up");
        Check.True(GunneryRules.RoundLeaves(0f, charge: 1f - dt * 0.5f, maxCharge: 1f, trying: true, chargeRate: 1f, dt), "the update completes the charge: this round leaves");
        Check.False(GunneryRules.RoundLeaves(0f, charge: 1f, maxCharge: 1f, trying: false, 1f, dt), "full but let go a tick: it winds down below full");
        Check.True(GunneryRules.RoundLeaves(0f, charge: 1f - dt, maxCharge: 1f, trying: true, chargeRate: 1.5f, dt), "a faster charge (the operator's TurretChargeSpeed) completes sooner");
    }

    [Test]
    public static void OnlyACreatureOrDiverInOpenWater_IsTakenOver()
    {
        Check.True(GunneryRules.Takes(character: true, inSubmarine: false, shotKnown: true));
        Check.False(GunneryRules.Takes(character: true, inSubmarine: true, shotKnown: true), "someone inside a submarine: the game's own aim at the hull");
        Check.False(GunneryRules.Takes(character: false, inSubmarine: false, shotKnown: true), "a target item: the game's own aim");
        Check.False(GunneryRules.Takes(character: true, inSubmarine: false, shotKnown: false), "a round we cannot model");
    }
}
