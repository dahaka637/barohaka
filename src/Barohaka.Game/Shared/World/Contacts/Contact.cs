using Barohaka.Core.Ballistics;
using Barohaka.Core.Targeting;
using Barotrauma;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.World.Contacts;

/// <summary>What kind of contact it is.</summary>
internal enum ContactKind : byte { Submarine, Creature, Human }

/// <summary>
/// A contact the weapon could shoot, with all its tracking and solution state in one place: where it is and how it moves,
/// its solution, what blocks it, its weak point and the aim's glide onto it, the hit flash.
/// </summary>
internal sealed class Contact
{
    public Contact(int id, ContactKind kind, Entity entity)
    {
        Id = id;
        Kind = kind;
        Entity = entity;
    }

    public int Id { get; }
    public ContactKind Kind { get; }
    public Entity Entity { get; }
    public Character? Character => Entity as Character;
    public Submarine? Submarine => Entity as Submarine;

    /// <summary>Aim point, world sim units.</summary>
    public NumVector2 Position { get; set; }

    /// <summary>Velocity relative to the frame the round flies in (world for turrets), sim/s.</summary>
    public NumVector2 Velocity { get; set; }

    /// <summary>Screen-independent bounds in world display units (min has the lowest X and Y).</summary>
    public Vector2 BoundsMin { get; set; }
    public Vector2 BoundsMax { get; set; }

    /// <summary>Radius within which a round counts as a hit, sim units.</summary>
    public float HitRadius { get; set; }

    public readonly MotionEstimator Motion = new();

    /// <summary>
    /// A creature's body as read this tick, for its lead and the journal's trace (unset for a submarine): where its main limb
    /// is (world sim units), how fast it and the collider move, and what it clings to, relative to the frame the round
    /// flies in (sim/s); and that frame's own velocity.
    /// </summary>
    public NumVector2 BodyPosition { get; set; }
    public NumVector2 BodyVelocity { get; set; }
    public NumVector2 ColliderVelocity { get; set; }
    public NumVector2 FrameVelocity { get; set; }
    public bool Latched { get; set; }
    public NumVector2 CarrierVelocity { get; set; }

    public AimSolution Solution { get; set; }
    public double SolvedAt { get; set; } = double.NegativeInfinity;
    public bool Blocked { get; set; }

    /// <summary>Hostile to the player when last seen (the aim's red brackets mark only those).</summary>
    public bool Hostile { get; set; }

    /// <summary>
    /// The structure whose wall or door blocks the shot (the own submarine, an outpost, a wreck…, by the one definition), or
    /// null when what blocks it is no structure (terrain, a body) or nothing does.
    /// </summary>
    public Barohaka.Core.World.StructureKind? BlockedBy { get; set; }

    /// <summary>Taken by the focus's blast this tick (the area aim), and how many the focus's blast takes.</summary>
    public bool InArea { get; set; }
    public int AreaCount { get; set; }
    public double BlockCheckedAt { get; set; } = double.NegativeInfinity;

    /// <summary>How fast the solution angle turns (core rule), so the barrel can lead the lead.</summary>
    public readonly Barohaka.Core.Aim.LeadTracker Lead = new();

    /// <summary>Index in the character's limbs of the part the aim point lies on, or -1 (the body's centre).</summary>
    public int WeakLimb { get; set; } = -1;

    /// <summary>The aim point's offset from that part's centre to where a round aimed there meets it, display units (rides with the part).</summary>
    public Vector2 WeakShift { get; set; }

    /// <summary>The chance a round aimed there strikes the body at all, with the weapon's spread at this distance.</summary>
    public float HitChance { get; set; }

    /// <summary>True when the aim point lies on the head.</summary>
    public bool WeakIsHead { get; set; }
    public readonly Barohaka.Core.Targeting.WeakPointSelector WeakPoint = new();
    public double WeakPointAt { get; set; } = double.NegativeInfinity;
    public double WeakPointHeldUntil { get; set; } = double.NegativeInfinity;

    /// <summary>Smoothed offset of the weak limb from the main limb, display units, and the limb it belongs to.</summary>
    public Vector2 WeakOffset { get; set; }
    public int WeakOffsetLimb { get; set; } = -1;
    public double WeakOffsetAt { get; set; }

    /// <summary>
    /// A hand weapon's aim easing to new points (<see cref="Barohaka.Core.Targeting.AimGlide"/>): it lies short of the point
    /// by what remains of each move. <see cref="GlideNext"/>: the point's next step is covered by a move, not at once.
    /// </summary>
    public readonly Barohaka.Core.Targeting.AimGlide Glide = new();
    public bool GlideNext { get; set; }

    /// <summary>The character's vitality at the last look, and when it last dropped (the HUD's hit flash).</summary>
    public float LastVitality { get; set; } = float.NaN;
    public double HitAt { get; set; } = double.NegativeInfinity;

    public double LastSeen { get; set; }

    /// <summary>Distance from the weapon, sim units.</summary>
    public float Distance { get; set; }

    /// <summary>True when the solution can be steered to (hit and not blocked).</summary>
    public bool Shootable => Solution.IsHit && !Blocked;

    /// <summary>A creature's body estimate (a submarine's motion is <see cref="Motion"/>'s).</summary>
    public readonly CreatureTracker Track = new();

    /// <summary>
    /// The motion its lead takes. A creature: the estimated body (the aim point moved as the estimate moves the body), led
    /// by what it clings to when latched, else by the velocity its AI drives its collider at, with no acceleration (an animal's acceleration
    /// does not hold over a flight). A submarine: its velocity and smoothed acceleration.
    /// </summary>
    public TargetMotion CurrentMotion => Entity is Barotrauma.Character
        ? new(Position + Track.Offset, Track.LeadVelocity(Latched, CarrierVelocity + FrameVelocity, ColliderVelocity + FrameVelocity) - FrameVelocity, NumVector2.Zero)
        : new(Position, Velocity, Motion.Acceleration);

    /// <summary>
    /// A held weapon: where the game measures the cursor's direction from (its user's aim source, world display units),
    /// and how far the weapon turns past that direction, radians; null for a turret. Set with each solution.
    /// </summary>
    public Microsoft.Xna.Framework.Vector2? CursorOrigin { get; set; }
    public float CursorTurn { get; set; }

    /// <summary>
    /// Where to point, world display units: along the solved launch angle, at the meeting point's distance. With sinking
    /// rounds or the carrier's velocity added, the round does not fly along the line to the meeting point, so marking the
    /// meeting point itself would make a player who aims at the ring miss. A held weapon turns toward the cursor's
    /// direction from its user's aim source, plus its own turn: its mark lies on that direction, so a cursor put on it
    /// fires along the angle (the round's own line passes the mark by the weapon's offset from the aim source).
    /// </summary>
    public Microsoft.Xna.Framework.Vector2 AimMarkDisplay
    {
        get
        {
            System.Numerics.Vector2 mark;
            if (CursorOrigin is { } origin)
            {
                mark = Barohaka.Core.Aim.HeldAim.Mark(new System.Numerics.Vector2(origin.X / 100f, origin.Y / 100f), Solution.Angle - CursorTurn, Solution.Impact);
            }
            else
            {
                float distance = System.Numerics.Vector2.Distance(Solution.Muzzle, Solution.Impact);
                mark = Solution.Muzzle + Barohaka.Core.Mathematics.Angle.Direction(Solution.Angle) * distance;
            }
            return new Microsoft.Xna.Framework.Vector2(mark.X * 100f, mark.Y * 100f);
        }
    }
}
