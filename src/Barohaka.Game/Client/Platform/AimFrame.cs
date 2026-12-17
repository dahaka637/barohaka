using Barohaka.Core.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.Core.Targeting;
using Barohaka.Core.World;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.Platform;

/// <summary>
/// A contact as the HUD draws it, copied at the end of the aim's tick. World display units.
/// </summary>
/// <param name="Id">The contact's entity id.</param>
/// <param name="Min">Its bounds, lowest corner.</param>
/// <param name="Max">Its bounds, highest corner.</param>
/// <param name="Point">The aim point (on the body: the weak point).</param>
/// <param name="Mark">Where to point (the lead mark, on the solved launch line).</param>
/// <param name="Origin">Where the cursor's direction is measured from (a held weapon's aim source, else the pivot).</param>
/// <param name="Solution">Its solution.</param>
/// <param name="Distance">From the weapon, metres.</param>
/// <param name="HitRadius">A round within this of the aim point hits, metres.</param>
/// <param name="BlockedBy">The structure in the way when <paramref name="Blocked"/> (null: terrain, a body).</param>
/// <param name="HitAt">When it last lost vitality (the hit flash).</param>
/// <param name="Submarine">The submarine it is, for its hull's ghost.</param>
/// <param name="Velocity">How it moves, display units a second (the fire-control map's arrow).</param>
/// <param name="Hostile">Hostile to the player (only those get the plain brackets).</param>
/// <param name="VisionBoxes">One the smart vision boxes when on (a person or a creature it shows), so the plain brackets give way.</param>
internal readonly record struct ContactMark(int Id, Vector2 Min, Vector2 Max, Vector2 Point, Vector2 Mark, Vector2 Origin,
    AimSolution Solution, float Distance, float HitRadius, bool Blocked, StructureKind? BlockedBy, bool InArea, int AreaCount,
    bool HasWeakPoint, bool WeakIsHead, float HitChance, double HitAt, Submarine? Submarine, Vector2 Velocity, bool Hostile, bool VisionBoxes)
{
    /// <summary>True when a shot reaches it and nothing blocks it.</summary>
    public bool Shootable => Solution.IsHit && !Blocked;
}

/// <summary>
/// The barrel's flight if fired now, up to the first thing it meets (a turret, or a flying round's weapon in open water),
/// and the guide's submarine where that shot would meet it. Rebuilt 20 times a second. World display units.
/// </summary>
internal sealed class FirePath
{
    /// <summary>One point a tenth of a second over the 12 s horizon, plus ends.</summary>
    public const int MaxPoints = 128;

    public readonly Vector2[] Points = new Vector2[MaxPoints];
    public int Count;
    public PathEnd End;

    /// <summary>The barrel angle and pivot it was built from: each frame the HUD turns and moves it to the barrel's.</summary>
    public float Angle;
    public Vector2 Pivot;

    /// <summary>The last point the round still harms at; past it the flight is harmless.</summary>
    public int ReachIndex;

    /// <summary>The round's blast where the shot ends (0 without one), and whether it reaches the own side.</summary>
    public float BlastRadius;
    public bool Danger;

    /// <summary>A fused round bursting where the path ends in open water throws fragments this far (0 otherwise).</summary>
    public float BurstReach;

    /// <summary>The guide's submarine as it will be when this shot gets to it: moved by <see cref="GhostShift"/> after <see cref="GhostTime"/> s.</summary>
    public Submarine? GhostSub;
    public Vector2 GhostShift;
    public float GhostTime;
    public GhostState GhostHit;

    public bool Valid => Count >= 2;
}

/// <summary>
/// A held weapon's line of fire where the fire path does not cover it (inside a submarine, an instant ray): from the muzzle
/// to what the shot meets first. The smart vision's infrared laser. Rebuilt every tick. World display units.
/// </summary>
internal sealed class HandLine
{
    public const int MaxPoints = 64;

    public readonly Vector2[] Points = new Vector2[MaxPoints];
    public int Count;
    public PathEnd End;

    /// <summary>A flying round (dots) or an instant ray (a line).</summary>
    public bool Curved;

    /// <summary>The round's blast where the shot ends (0 without one), and whether it reaches the player.</summary>
    public float BlastRadius;
    public bool Danger;

    public bool Valid => Count >= 2;
}

/// <summary>
/// What the aim shows, published once at the end of each of its ticks (design §6.7.1): the HUD and the map draw from it and
/// never read the aim's working state. One instance, written only by the aim; the tick and the drawing run one after the
/// other on the game's thread, so a frame never sees half a tick.
/// </summary>
internal sealed class AimFrame
{
    private ContactMark[] marks = new ContactMark[32];

    /// <summary>A weapon is in hand or operated this tick.</summary>
    public bool HasWeapon;

    /// <summary>The weapon gets the guide and the lock.</summary>
    public bool Guided;

    /// <summary>The weapon has the fire-control picture (a turret, or a flying round's weapon in open water): the map shows it.</summary>
    public bool HasPicture;

    /// <summary>The structure the weapon stands in and how it moves (display units a second).</summary>
    public Submarine? OwnSubmarine;
    public Vector2 OwnVelocity;

    /// <summary>
    /// A held weapon's body and its pose this tick (world display units, its rotation), from which its lines are carried to
    /// where the game draws it each frame (HeldAim.Carry). Null at a turret.
    /// </summary>
    public Barotrauma.PhysicsBody? HeldBody;
    public Vector2 HeldAt;
    public float HeldAngle;
    public WeaponKind Kind;
    public bool ShotKnown;

    /// <summary>Barrel pivot (a held weapon: its muzzle) and the world launch angle, and the muzzle along it.</summary>
    public Vector2 Pivot, Muzzle;
    public float BarrelAngle;
    public WeaponReadiness Readiness;
    public float ReloadSeconds;

    /// <summary>The lock: smart vision on, the mode on, its phase, the followed target (-1 none), the guide's target (-1 none).</summary>
    public bool SmartVision, LockOn;
    public AssistPhase Phase;

    /// <summary>The lock's capture zone around the cursor, reference pixels (the HUD rings it while the lock searches).</summary>
    public float CaptureRadius;
    public int LockedId = -1, GuideId = -1;

    /// <summary>The lock's last event and when; when it last took a target (the acquisition animation).</summary>
    public AssistEvent LastEvent;
    public double EventAt = double.NegativeInfinity, AcquiredAt = double.NegativeInfinity;

    /// <summary>The focus's blast: where, how far, how many it takes, whether it reaches the own side.</summary>
    public bool HasArea;
    public Vector2 AreaImpact;
    public float AreaRadius;
    public int AreaCount;
    public bool AreaDanger;

    public readonly FirePath Path = new();
    public readonly HandLine Hand = new();

    public int Count { get; private set; }

    public ReadOnlySpan<ContactMark> Marks => marks.AsSpan(0, Count);

    /// <summary>The mark of <paramref name="id"/>, if it is shown.</summary>
    public bool TryGet(int id, out ContactMark mark)
    {
        foreach (ContactMark candidate in Marks)
        {
            if (candidate.Id == id)
            {
                mark = candidate;
                return true;
            }
        }
        mark = default;
        return false;
    }

    /// <summary>Starts a tick's marks.</summary>
    public void ClearMarks() => Count = 0;

    public void Add(in ContactMark mark)
    {
        if (Count == marks.Length)
        {
            Array.Resize(ref marks, marks.Length * 2);
        }
        marks[Count++] = mark;
    }

    /// <summary>Records a lock event as it happens.</summary>
    public void Note(AssistEvent lockEvent, double now)
    {
        if (lockEvent == AssistEvent.None)
        {
            return;
        }
        (LastEvent, EventAt) = (lockEvent, now);
        if (lockEvent is AssistEvent.Captured or AssistEvent.Switched)
        {
            AcquiredAt = now;
        }
    }
}
