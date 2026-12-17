using Barohaka.World;
using Barohaka.Client.Platform;
using Barohaka.Client.World;
using Barohaka.Client.World.Contacts;
using Barohaka.World.Contacts;
using Barohaka.World.Weapon;
using Barohaka.Core.Aim;
using Barohaka.Gunnery;
using Barohaka.Core.Targeting;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.Features.Aim;

/// <summary>
/// What the aim knows this tick and keeps across ticks, shared by its parts (solving, selection, steering), each
/// a small class of its own: the weapon read, the contacts, the lock and its focus, the area aim. One object per feature.
/// </summary>
internal sealed class AimState(ClientContext context)
{
    public readonly ClientContext Context = context;

    /// <summary>What solving needs of the player as a shooter, shared in form with the bots' aim.</summary>
    public readonly FireControl Control = new(context.Frame);
    public readonly ContactBook Contacts = new(context.Frame, context.Relations);
    public readonly AimAssist Assist = new();
    public readonly PauseClock Pause = new();

    public WeaponReader Reader => Control.Reader;
    public LineOfFire Fire => Control.Fire;
    public BodyReader Bodies => Control.Bodies;

    /// <summary>The weapon read this tick (valid while <see cref="HasWeapon"/>).</summary>
    public WeaponState Weapon { get => Control.Weapon; set => Control.Weapon = value; }
    public bool HasWeapon;

    /// <summary>A menu or a window has the input: the lock neither steers nor lets go.</summary>
    public bool Suspended;

    /// <summary>The network's round trip, seconds (0 alone).</summary>
    public float LatencySeconds { get => Control.LatencySeconds; set => Control.LatencySeconds = value; }

    /// <summary>The lock's mode was on when it had to wait (away from the weapon, smart vision off): it resumes by itself.</summary>
    public bool AssistWasOn;

    /// <summary>A held weapon's focus: the target nearest the cursor, kept until another is clearly nearer.</summary>
    public int HandheldFocus = -1;

    /// <summary>The focus last tick (its weak point goes when it changes).</summary>
    public int LastFocus = -1;

    /// <summary>The target the guide shows: the followed one, else the one the cursor is on, else the suggested one.</summary>
    public Contact? Guide;

    /// <summary>The lock's candidates this tick.</summary>
    public LockCandidate[] Candidates = new LockCandidate[16];
    public int CandidateCount;

    /// <summary>The suggestion, and the target the player let go a moment ago (passed over for a while).</summary>
    public int Suggested = -1, Released = -1;
    public double ReleasedAt = double.NegativeInfinity;

    /// <summary>The focus's blast this tick: where (world display units), how far, and whether it reaches the own side.</summary>
    public bool HasArea;
    public Vector2 AreaImpact;
    public float AreaRadius;
    public bool AreaDanger;

    /// <summary>Round-robin start of this tick's solving.</summary>
    public int RoundRobin;

    /// <summary>
    /// True when the weapon gets the guide and the lock: a turret, or a held firearm firing a modelled round or ray. Melee
    /// weapons and tools are no ranged weapons and never get here.
    /// </summary>
    public bool Guided => HasWeapon && (Weapon.Kind == WeaponKind.Turret || Weapon.Kind == WeaponKind.Handheld && Weapon.ShotKnown);

    /// <summary>The target in focus: the locked one; else the guide's; else, with a held weapon, the one nearest the cursor.</summary>
    public int FocusId => Assist.TargetId >= 0 ? Assist.TargetId : Guide?.Id ?? (Weapon.Kind == WeaponKind.Handheld ? HandheldFocus : -1);

    /// <summary>A new round or another weapon: what was known of the last goes.</summary>
    public void Reset()
    {
        Contacts.Clear();
        Reader.Clear();
        HasWeapon = false;
        HandheldFocus = LastFocus = Suggested = Released = -1;
        Guide = null;
        CandidateCount = 0;
        HasArea = false;
    }
}
