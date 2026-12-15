using Barohaka.Core.Ballistics;
using Barohaka.Core.Targeting;
using Barotrauma;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Aim;

/// <summary>What kind of contact a target is.</summary>
internal enum TargetKind : byte { Submarine, Creature, Human }

/// <summary>A hostile contact the weapon could shoot, with its tracking and solution state.</summary>
internal sealed class Target
{
    public Target(int id, TargetKind kind, Entity entity)
    {
        Id = id;
        Kind = kind;
        Entity = entity;
    }

    public int Id { get; }
    public TargetKind Kind { get; }
    public Entity Entity { get; }
    public Character? Character => Entity as Character;
    public Submarine? Submarine => Entity as Submarine;

    /// <summary>Aim point, world sim units.</summary>
    public NumVector2 Position;

    /// <summary>Velocity relative to the frame the round flies in (world for turrets), sim/s.</summary>
    public NumVector2 Velocity;

    /// <summary>Screen-independent bounds in world display units (min has the lowest X and Y).</summary>
    public Vector2 BoundsMin, BoundsMax;

    /// <summary>Radius within which a round counts as a hit, sim units.</summary>
    public float HitRadius;

    public readonly MotionEstimator Motion = new();

    public AimSolution Solution;
    public double SolvedAt = double.NegativeInfinity;
    public bool Blocked;

    /// <summary>What blocks it is a wall or door of the firing submarine: the shot would strike the own hull.</summary>
    public bool OwnHull;

    /// <summary>Taken by the focus's blast this tick (the area aim), and how many the focus's blast takes.</summary>
    public bool InArea;
    public int AreaCount;
    public double BlockCheckedAt = double.NegativeInfinity;

    /// <summary>How fast the solution angle turns (core rule), so the barrel can lead the lead.</summary>
    public readonly Barohaka.Core.Aim.LeadTracker Lead = new();

    /// <summary>Index in the character's limbs of the part the aim point lies on, or -1 (the body's centre).</summary>
    public int WeakLimb = -1;

    /// <summary>The aim point's offset from that part's centre, across the shot, display units (rides with the part).</summary>
    public Vector2 WeakShift;

    /// <summary>The chance a round aimed there strikes the body at all, with the weapon's spread at this distance.</summary>
    public float HitChance;

    /// <summary>True when the aim point lies on the head.</summary>
    public bool WeakIsHead;
    public readonly WeakPointSelector WeakPoint = new();
    public double WeakPointAt = double.NegativeInfinity;
    public double WeakPointHeldUntil = double.NegativeInfinity;

    /// <summary>Smoothed offset of the weak limb from the main limb, display units, and the limb it belongs to.</summary>
    public Vector2 WeakOffset;
    public int WeakOffsetLimb = -1;
    public double WeakOffsetAt;

    /// <summary>The character's vitality at the last look, and when it last dropped (the HUD's hit flash).</summary>
    public float LastVitality = float.NaN;
    public double HitAt = double.NegativeInfinity;

    public double LastSeen;

    /// <summary>Distance from the weapon, sim units.</summary>
    public float Distance;

    /// <summary>True when the solution can be steered to (hit and not blocked).</summary>
    public bool Shootable => Solution.IsHit && !Blocked;

    public TargetMotion CurrentMotion => new(Position, Velocity, Motion.Acceleration);

    /// <summary>
    /// Where to point, world display units: along the solved launch angle, at the meeting point's distance. With sinking
    /// rounds or the carrier's velocity added, the round does not fly along the line to the meeting point, so marking the
    /// meeting point itself would make a player who aims at the ring miss.
    /// </summary>
    public Microsoft.Xna.Framework.Vector2 AimMarkDisplay
    {
        get
        {
            float distance = System.Numerics.Vector2.Distance(Solution.Muzzle, Solution.Impact);
            System.Numerics.Vector2 mark = Solution.Muzzle + Barohaka.Core.Mathematics.Angle.Direction(Solution.Angle) * distance;
            return new Microsoft.Xna.Framework.Vector2(mark.X * 100f, mark.Y * 100f);
        }
    }
}
