using Barohaka.Core.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.World.Contacts;
using Barotrauma;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Gunnery;

/// <summary>
/// Solves one contact for one shooter (docs/03-aim-model.md): the intercept from its current motion, warm from the last
/// answer, the lead's rate, the weak point when it is the focus, and whether the line of fire is blocked. The player's aim
/// and the bots' solve through this one path.
/// </summary>
internal sealed class ContactSolver(FireControl aim, WeakPoints weakPoints)
{
    /// <summary>Solves <paramref name="contact"/> for <paramref name="shooter"/> now; its weak point is chosen only when <paramref name="focused"/>.</summary>
    public void Solve(Character shooter, Contact contact, double now, bool focused)
    {
        AimSolution previous = contact.Solution;
        TargetMotion motion = contact.CurrentMotion;
        // The previous answer starts the next search: a hit, or one outside the arc (its angle is kept).
        bool warm = previous.IsHit || previous.Status == AimStatus.OutsideArc;
        AimSolution solution = InterceptSolver.Solve(new AimRequest(aim.Weapon.Launcher, aim.Weapon.Shot, motion,
            aim.LatencySeconds + AimRules.CommandDelaySeconds, aim.Weapon.ReachSeconds, aim.Weapon.SubmergedFraction,
            WarmFlightTime: warm ? previous.FlightTime : -1f, BurstReach: aim.Weapon.BurstReach, Medium: MediumToward(motion.Position),
            WarmAngle: warm ? previous.Angle : float.NaN, AcceptMiss: contact.HitRadius * 0.5f));
        contact.Solution = solution;
        contact.SolvedAt = now;
        bool held = aim.Weapon.Kind == WeaponKind.Handheld;
        contact.CursorOrigin = held ? aim.Weapon.AimSourceDisplay : null;
        contact.CursorTurn = held ? aim.Weapon.AimTurn : 0f;
        contact.Lead.Observe(solution, now, aim.Weapon.Dynamics.MaxSpeed);
        if (focused)
        {
            weakPoints.Choose(shooter, contact, solution, now);
        }
        else if (contact.WeakLimb >= 0)
        {
            WeakPoints.Clear(contact);
        }
        if (solution.IsHit && AimRules.CheckBlockNow(focused, now - contact.BlockCheckedAt))
        {
            contact.BlockCheckedAt = now;
            bool blocked = aim.Fire.IsBlocked(shooter, aim.Weapon, contact, solution, out var by)
                && !weakPoints.InSightElsewhere(shooter, contact, solution, focused, now);
            contact.Blocked = blocked;
            contact.BlockedBy = blocked ? by : null;
        }
    }

    /// <summary>
    /// The medium a round flies in toward <paramref name="point"/>: the muzzle's for the whole flight, unless a held weapon's
    /// line there passes between water and air (through a breach, into a flooded room).
    /// </summary>
    public Func<NumVector2, float>? MediumToward(NumVector2 point) =>
        aim.Weapon.Kind == WeaponKind.Handheld && !aim.Weapon.Shot.Hitscan && aim.Reader.Medium.Varies(aim.Weapon.Launcher.Pivot, point) ? aim.Reader.Medium.At : null;

    /// <summary>
    /// The motion of the physics space a round flies most of its way to the contact in, sim/s: the shooter's (none for a
    /// turret's); a held weapon's round to someone across a hull flies in open water, unless the two submarines are docked.
    /// </summary>
    public Microsoft.Xna.Framework.Vector2 FrameVelocityFor(Contact contact) =>
        aim.Weapon.Kind == WeaponKind.Handheld && contact.Entity is Character { Submarine: var space } && space != aim.Weapon.Frame
            && !(space is not null && aim.Weapon.Frame is not null && aim.Weapon.Frame.DockedTo.Contains(space))
            ? Microsoft.Xna.Framework.Vector2.Zero
            : new Microsoft.Xna.Framework.Vector2(aim.Weapon.FrameVelocity.X, aim.Weapon.FrameVelocity.Y);
}
