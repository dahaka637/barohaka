using System.Numerics;
using Barohaka.Core.Targeting;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class CreatureTrackerTests
{
    private const double Tick = 1.0 / 60.0;
    private const float Flight = 2f;

    /// <summary>Moves a body at <paramref name="velocity"/> from <paramref name="start"/> each tick for <paramref name="seconds"/>, feeding the tracker; returns where it ends.</summary>
    private static (Vector2 At, double Time) Swim(CreatureTracker tracker, Vector2 start, double from, double seconds, Func<double, Vector2> velocity)
    {
        Vector2 at = start;
        double t = from;
        for (; t < from + seconds - 1e-9; t += Tick)
        {
            Vector2 v = velocity(t);
            at += v * (float)Tick;
            tracker.Observe(at, v, t);
        }
        return (at, t);
    }

    private static Func<double, Vector2> Thrashing(float speed, double half) => t => new Vector2(((int)(t / half) % 2 == 0 ? 1f : -1f) * speed, 0f);

    /// <summary>Where the lead puts the body a flight from now.</summary>
    private static Vector2 Lead(CreatureTracker tracker) => tracker.Position + tracker.Velocity * Flight;

    [Test]
    public static void SwimmingStraight_IsLedAsItMoves()
    {
        var tracker = new CreatureTracker();
        var (at, _) = Swim(tracker, Vector2.Zero, 0, 3, _ => new Vector2(4f, 1f));
        Check.Near(new Vector2(4f, 1f), tracker.Velocity, 0.02f);
        Check.Near(at, tracker.Position, 0.02f, "no lag behind a steady swimmer");
    }

    [Test]
    public static void ThrashingInPlace_IsLedAtItsMiddle()
    {
        var tracker = new CreatureTracker();
        Swim(tracker, Vector2.Zero, 0, 4, Thrashing(6f, 0.25)); // between 0 and 1.5 m, flipping at 6 m/s
        Check.AtMost(1.5f, Vector2.Distance(Lead(tracker), new Vector2(0.75f, 0f)), "not 12 m to one side");
    }

    [Test]
    public static void ThrashingWhileCarried_KeepsWhatCarriesIt()
    {
        var tracker = new CreatureTracker();
        var thrash = Thrashing(6f, 0.25);
        var (_, t) = Swim(tracker, Vector2.Zero, 0, 4, s => thrash(s) + new Vector2(0f, 3f)); // on a submarine going up at 3 m/s
        Check.Near(3f, tracker.Velocity.Y, 0.15f, "the submarine's motion stays in the lead");
        Check.AtMost(1.5f, MathF.Abs(Lead(tracker).X - 0.75f), "the flailing does not");
        _ = t;
    }

    [Test]
    public static void ALatchedCreature_IsLedByWhatItClingsTo()
    {
        var tracker = new CreatureTracker();
        Swim(tracker, Vector2.Zero, 0, 2, Thrashing(6f, 0.2));
        Check.Equal(new Vector2(1.2f, -0.4f), tracker.LeadVelocity(latched: true, carrier: new Vector2(1.2f, -0.4f), driven: new Vector2(3f, 1f)),
            "the game knows the weld: nothing to guess");
    }

    [Test]
    public static void AFreeCreature_IsLedAtTheVelocityItsAIDrivesItsBodyAt()
    {
        // Its limbs swing about the collider as it swims (journal traces, 2026-12-17: 0.93 m/s off it for the median
        // creature, 2.3 m/s at the 90th percentile); replayed, leading by the collider halved the median error at 0.5 s.
        var tracker = new CreatureTracker();
        Swim(tracker, Vector2.Zero, 0, 2, Thrashing(6f, 0.2));
        Check.Equal(new Vector2(3f, 1f), tracker.LeadVelocity(latched: false, carrier: new Vector2(1.2f, -0.4f), driven: new Vector2(3f, 1f)),
            "free: the collider's velocity, not the limbs' swing");
    }

    [Test]
    public static void ARealTurnAround_IsFollowedWithinASecond()
    {
        var tracker = new CreatureTracker();
        var (at, t) = Swim(tracker, Vector2.Zero, 0, 2, _ => new Vector2(5f, 0f));
        Swim(tracker, at, t, 1, _ => new Vector2(-5f, 0f));
        Check.AtMost(-4.5f, tracker.Velocity.X, $"one second after turning: {tracker.Velocity.X}");
    }

    [Test]
    public static void Circling_IsFollowed()
    {
        var tracker = new CreatureTracker();
        Func<double, Vector2> orbit = t => new Vector2(5f * MathF.Cos((float)t * MathF.Tau / 4f), 5f * MathF.Sin((float)t * MathF.Tau / 4f));
        var (_, t) = Swim(tracker, Vector2.Zero, 0, 8, orbit);
        Check.AtMost(1.5f, Vector2.Distance(orbit(t), tracker.Velocity), "a turn every 4 s is a course, not noise");
    }

    [Test]
    public static void OnceItCalmsDown_TheLeadComesBack()
    {
        var tracker = new CreatureTracker();
        var (at, t) = Swim(tracker, Vector2.Zero, 0, 2, Thrashing(6f, 0.25));
        Swim(tracker, at, t, 2.5, _ => new Vector2(4f, 0f));
        Check.Near(new Vector2(4f, 0f), tracker.Velocity, 0.2f);
    }

    [Test]
    public static void AJumpOrAGap_StartsAfresh()
    {
        var tracker = new CreatureTracker();
        var (at, t) = Swim(tracker, Vector2.Zero, 0, 1, _ => new Vector2(4f, 0f));
        tracker.Observe(at + new Vector2(30f, 0f), new Vector2(-2f, 0f), t + Tick); // a teleport, a respawn
        Check.Near(at + new Vector2(30f, 0f), tracker.Position, 1e-4f);
        Check.Near(new Vector2(-2f, 0f), tracker.Velocity, 1e-4f, "started from the reading");
        tracker.Observe(at + new Vector2(31f, 0f), new Vector2(3f, 0f), t + 2.0); // seen again after a long gap
        Check.Near(new Vector2(3f, 0f), tracker.Velocity, 1e-4f);
    }

    [Test]
    public static void ATick_AllocatesNothing()
    {
        var tracker = new CreatureTracker();
        var thrash = Thrashing(6f, 0.25);
        var (at, t) = Swim(tracker, Vector2.Zero, 0, 1, thrash);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Swim(tracker, at, t, 10, thrash);
        Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Test]
    public static void ThrashingIsTold_FromSwimming()
    {
        var tracker = new CreatureTracker();
        var (at, t) = Swim(tracker, Vector2.Zero, 0, 3, _ => new Vector2(4f, 0f));
        Check.AtMost(0.2f, tracker.Thrashing, "a steady swimmer");
        Swim(tracker, at, t, 3, Thrashing(6f, 0.25));
        Check.True(tracker.Thrashing > 0.8f, $"flailing: {tracker.Thrashing}");
    }
}
