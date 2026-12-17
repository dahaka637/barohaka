using System.Numerics;
using Barohaka.Core.Targeting;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class FocusTests
{
    [Test]
    public static void Focus_MovesOnlyToAClearlyNearerTarget()
    {
        Check.True(Focus.Keeps(100f, 90f), "a target a little nearer does not take the focus");
        Check.True(Focus.Keeps(20f, 10f), "close to the cursor the pixel margin holds it");
        Check.False(Focus.Keeps(100f, 50f), "a clearly nearer one does");
        Check.False(Focus.Keeps(float.MaxValue, 50f), "the old focus is gone");
    }

    /// <summary>A target on the barrel, 20 m off, still, unhurt, reachable in sight: the reference the cases vary.</summary>
    private static Prospect Plain(int id) => new(id, Reachable: true, Blocked: false, Turn: 0f, FlightTime: 0.3f, Distance: 20f,
        Closing: 0f, Vitality: 1f, Intruder: false);

    private static int Suggest(float turnRate, int current, int released, params Prospect[] prospects) =>
        Focus.Suggest(prospects, turnRate, current, released);

    private const float TurretRate = 1.5f;

    [Test]
    public static void Suggest_PrefersWhatThreatensSooner()
    {
        Prospect charging = Plain(1) with { Distance = 30f, Closing = 10f }; // there in 3 s
        Prospect idle = Plain(2) with { Distance = 20f };                    // nearer, but not coming
        Check.Equal(1, Suggest(TurretRate, -1, -1, idle, charging), "the one coming at the submarine");
        Check.Equal(2, Suggest(TurretRate, -1, -1, idle, Plain(3) with { Distance = 60f }), "of two still ones, the nearer");
    }

    [Test]
    public static void TheServersIntent_TakesThePlaceOfTheApproach()
    {
        Check.Equal(4f, Focus.Closing(measured: 4f, speed: 9f, Pursuit.Unknown), "a person, or nothing decided: as it moves");
        Check.Equal(9f, Focus.Closing(measured: 0f, speed: 9f, Pursuit.Us), "circling the submarine after it: as if it came straight");
        Check.Equal(9f, Focus.Closing(measured: 9f, speed: 9f, Pursuit.Us));
        Check.Equal(0f, Focus.Closing(measured: 8f, speed: 9f, Pursuit.Elsewhere), "passing by after something else: it only drifts");
        Prospect circling = Plain(1) with { Distance = 40f, Closing = Focus.Closing(0f, 8f, Pursuit.Us) };
        Prospect passing = Plain(2) with { Distance = 30f, Closing = Focus.Closing(6f, 6f, Pursuit.Elsewhere) };
        Check.Equal(1, Suggest(TurretRate, -1, -1, passing, circling), "the one after us, though farther and not heading in");
    }

    [Test]
    public static void OnlyAnAttackingCreature_ComesAtUs()
    {
        Check.Equal(Pursuit.Us, Focus.PursuitOf(decided: true, targetsUs: true, attacking: true));
        Check.Equal(Pursuit.Elsewhere, Focus.PursuitOf(decided: true, targetsUs: true, attacking: false), "hurt, it flees from us still targeting us");
        Check.Equal(Pursuit.Elsewhere, Focus.PursuitOf(decided: true, targetsUs: false, attacking: true), "after someone else");
        Check.Equal(Pursuit.Unknown, Focus.PursuitOf(decided: false, targetsUs: true, attacking: true), "nothing decided yet");
    }

    [Test]
    public static void Suggest_PrefersWhatTheWeaponIsAlreadyOn()
    {
        Prospect ahead = Plain(1) with { Turn = 0.05f };
        Prospect behind = Plain(2) with { Turn = MathF.PI };
        Check.Equal(1, Suggest(TurretRate, -1, -1, behind, ahead), "a half turn of the turret costs two seconds");
        Check.Equal(2, Suggest(TurretRate, -1, -1, behind, ahead with { FlightTime = 3f }), "unless the shot there takes longer still");
    }

    [Test]
    public static void Suggest_TakesOnlyWhatAShotReaches_AndInSightFirst()
    {
        Check.Equal(2, Suggest(TurretRate, -1, -1, Plain(1) with { Reachable = false, Distance = 5f }, Plain(2)), "nothing reaches the nearer one");
        Check.Equal(-1, Suggest(TurretRate, -1, -1, Plain(1) with { Reachable = false }), "none reachable: none");
        Check.Equal(2, Suggest(TurretRate, -1, -1, Plain(1) with { Blocked = true }, Plain(2) with { Distance = 30f }), "a wall in the way counts against it");
        Check.Equal(1, Suggest(TurretRate, -1, -1, Plain(1) with { Blocked = true }), "but alone it is still shown");
    }

    [Test]
    public static void Suggest_FinishesAWoundedOne_AndAnIntruderComesFirst()
    {
        Check.Equal(2, Suggest(TurretRate, -1, -1, Plain(1), Plain(2) with { Vitality = 0.2f }), "the wounded one, a shot or two from down");
        Check.Equal(2, Suggest(TurretRate, -1, -1, Plain(1) with { Distance = 10f }, Plain(2) with { Distance = 15f, Intruder = true }), "the one inside the submarine");
    }

    [Test]
    public static void Suggest_KeepsTheCurrentUnlessAnotherIsClearlyBetter()
    {
        Prospect current = Plain(1);
        Check.Equal(1, Suggest(TurretRate, 1, -1, current, Plain(2) with { Distance = 18f }), "a little better is no reason to switch");
        Check.Equal(2, Suggest(TurretRate, 1, -1, current, Plain(2) with { Distance = 5f }), "a clearly better one takes over");
    }

    [Test]
    public static void Suggest_PassesOverTheOneJustLetGo_UnlessItIsFarBetter()
    {
        Check.Equal(2, Suggest(TurretRate, -1, 1, Plain(1), Plain(2) with { Distance = 25f }), "the player let it go: the other");
        Check.Equal(1, Suggest(TurretRate, -1, 1, Plain(1) with { Distance = 5f, Closing = 10f }, Plain(2) with { Distance = 60f }), "still the one charging in");
    }

    [Test]
    public static void Cost_IsTheTimeToAShotPlusTheThreat()
    {
        // Turn 0.75 rad at 1.5 rad/s (0.5 s) + flight 0.3 s + half of 20 m at the 2 m/s floor (5 s).
        Check.Near(5.8f, Focus.Cost(Plain(1) with { Turn = 0.75f }, TurretRate), 1e-4f);
        Check.Equal(float.PositiveInfinity, Focus.Cost(Plain(1) with { Reachable = false }, TurretRate));
        Check.Near(2.9f, Focus.Cost(Plain(1) with { Vitality = 0f, Turn = 0.75f }, TurretRate), 1e-4f, "a target about to go down costs half");
    }

    [Test]
    public static void TheCursorsTarget_DoesNotTradeBetweenTwoAlike()
    {
        // A hand weapon ranks by 1080p pixels from the cursor: the margin is a ratio and a few pixels.
        float px = Focus.MarginPixels;
        Check.Equal(1, Focus.Cursor([(1, 100f), (2, 104f)], current: -1, px), "none yet: the nearest");
        Check.Equal(1, Focus.Cursor([(1, 103f), (2, 100f)], current: 1, px), "a few pixels nearer is not clearly nearer");
        Check.Equal(2, Focus.Cursor([(1, 140f), (2, 100f)], current: 1, px), "clearly nearer: it moves");
        Check.Equal(2, Focus.Cursor([(2, 50f)], current: 1, px), "the current one gone: the nearest left");
        Check.Equal(-1, Focus.Cursor([], current: 1, px), "no one");
        Check.Equal(1, Focus.Cursor([(1, 80f)], current: 1, px), "alone, it stays");
        Check.Equal(1, Focus.Cursor([(1, 90f), (2, 90f)], current: 1, px), "a tie keeps the current");
        Check.Equal(2, Focus.Cursor([(1, float.NaN), (2, 90f)], current: 1, px), "a current without a score goes");
        Check.Equal(1, Focus.Cursor([(1, 90f), (2, float.NaN)], current: -1, px), "one without a score is never taken");
    }

    [Test]
    public static void TheTurretsMarker_MovesOnScoresWithoutAPixelMargin()
    {
        // A turret ranks by the capture's score (0 to 1, what a press takes): no pixel margin, or the first target in
        // the capture zone would hold the marker for good.
        Check.Equal(2, Focus.Cursor([(1, 0.6f), (2, 0.3f)], current: 1, margin: 0f), "clearly better: it moves");
        Check.Equal(1, Focus.Cursor([(1, 0.5f), (2, 0.45f)], current: 1, margin: 0f), "alike: it stays");
    }
}
