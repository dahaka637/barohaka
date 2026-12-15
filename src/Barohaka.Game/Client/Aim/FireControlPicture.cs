using Barotrauma;
using Microsoft.Xna.Framework;

namespace Barohaka.Aim;

/// <summary>
/// Where the barrel's predicted flight ends: nothing in range, terrain, a submarine (hostile or not), someone alive
/// (hostile or not: crew and neutrals alike), or a body (the dead, a severed limb), which stops the round for nothing.
/// </summary>
internal enum PathEnd : byte { Horizon, Terrain, Submarine, HostileSubmarine, Character, HostileCharacter, Body, OwnSubmarine }

/// <summary>How the barrel's shot meets the guide's submarine: not near it, passing near (a miss to correct), on the hull, in its centre band.</summary>
internal enum GhostState : byte { None, Near, Hull, Central }

/// <summary>
/// What the aim knows about the operated turret, for the fire-control map: the barrel's predicted flight up to its first
/// collision, and the target in focus with its predicted meeting point. Written by the aim module (the path ten times a
/// second, the rest every tick) into reused buffers; read by the map every frame. World display units.
/// </summary>
internal sealed class FireControlPicture
{
    /// <summary>Path buffer size: one point a tenth of a second over the 12 s horizon, plus ends.</summary>
    public const int MaxPoints = 128;

    /// <summary>The barrel angle and pivot (world display units) the path was built from: the HUD turns and moves it to the barrel of each frame.</summary>
    public float PathAngle;
    public Vector2 PathPivot;

    /// <summary>
    /// The guide's submarine as it will be when the barrel's shot gets to it: <see cref="GhostSub"/> moved by
    /// <see cref="GhostShift"/> (world display units, from where it is now), after <see cref="GhostTime"/> seconds.
    /// </summary>
    public Barotrauma.Submarine? GhostSub;
    public Vector2 GhostShift;
    public float GhostTime;
    public GhostState GhostHit;

    /// <summary>
    /// The focus's blast (an explosive or fused round): its reach around the meeting point, world display units (0 without
    /// one), how many targets it takes, and whether it would reach the own submarine or crew.
    /// </summary>
    public float AreaRadius;
    public int AreaCount;
    public bool AreaDanger;

    /// <summary>The round's blast where the barrel's shot ends (display units, 0 without one), and whether it reaches the own side.</summary>
    public float BlastRadius;
    public bool PathDanger;

    /// <summary>The last path point the round still deals damage at (its deactivation); past it the flight is harmless.</summary>
    public int ReachIndex;

    /// <summary>True when the weapon is a handheld one (its own look on screen; the map is the fire-control map too).</summary>
    public bool Handheld;

    /// <summary>True while the player operates a turret (or aims a predicted handheld weapon) this tick.</summary>
    public bool Active;

    public Submarine? OwnSubmarine;
    public Vector2 Pivot;

    /// <summary>The own submarine's velocity, world display units per second.</summary>
    public Vector2 OwnVelocity;

    public readonly Vector2[] Path = new Vector2[MaxPoints];
    public int PathCount;
    public PathEnd End;

    /// <summary>A fused round bursting at the path's end throws fragments this far, display units; 0 otherwise.</summary>
    public float BurstReach;

    /// <summary>True when a target is in focus: the locked one, else the hostile target nearest the cursor's aim.</summary>
    public bool HasFocus;
    public bool FocusLocked;
    public Vector2 FocusPosition;
    public Vector2 FocusMin, FocusMax;

    /// <summary>The focus's velocity, world display units per second.</summary>
    public Vector2 FocusVelocity;

    /// <summary>True when a shot reaches the focus: <see cref="Meeting"/> is where round and target meet.</summary>
    public bool HasMeeting;
    public Vector2 Meeting;
}
