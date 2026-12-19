using Barohaka.World.Contacts;
using Barohaka.Core.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.Core.Targeting;
using Barotrauma;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Gunnery;

/// <summary>
/// Where on the focused creature the lead aims (docs/03-aim-model.md §10): the point across its body where the weapon's
/// real spread at this distance lands the most damage, among the parts a round reaches; a hidden head gives way to what
/// shows; a hand weapon already on the body glides over to a better point when the way there is clear (AimGlide). The
/// player's aim and the bots' share it, each with its own <see cref="FireControl"/>.
/// </summary>
internal sealed class WeakPoints(FireControl aim)
{
    /// <summary>A change of point this far (across or along the body, sim units) is a new point, not the same one moving.</summary>
    private const float Jump = WeakPointSelector.FollowReach + 0.05f;

    /// <summary>A part out of reach is not chosen again for this long, seconds (the aim would flip between body and part).</summary>
    private const double RetrySeconds = 1;

    /// <summary>Points tested when the aim point is hidden, and when a contact's centre is past a hull.</summary>
    private const int SurfacePoints = 8, BreachPoints = 4;

    private readonly NumVector2[] surface = new NumVector2[SurfacePoints];

    // The line of fire the choice tests, set for its call; the delegate is made once.
    private Contact? sightContact;
    private Character? sightShooter;
    private NumVector2 sightLead, sightMuzzle;
    private bool sightWalled;
    private Func<NumVector2, bool>? inSight;

    /// <summary>Chooses the focus's point, when due.</summary>
    public void Choose(Character me, Contact contact, in AimSolution solution, double now)
    {
        if (now - contact.WeakPointAt < AimRules.WeakPointInterval || now < contact.WeakPointHeldUntil)
        {
            return;
        }
        contact.WeakPointAt = now;
        NumVector2 from = ShotStart(solution);
        NumVector2 path = solution.Impact - from;
        if (!solution.IsHit && contact.WeakLimb >= 0)
        {
            Clear(contact);
            contact.WeakPointHeldUntil = now + RetrySeconds;
            return;
        }
        if (contact.Character is not { } character || !solution.IsHit || path.LengthSquared() < 1e-6f)
        {
            Clear(contact);
            return;
        }
        Limb[] limbs = character.AnimController.Limbs;
        int main = Array.IndexOf(limbs, character.AnimController.MainLimb);
        NumVector2 shot = NumVector2.Normalize(path);
        ReadOnlySpan<BodyPart> parts = aim.Weapon.Attack is { } attack ? aim.Bodies.Read(character, attack, shot) : [];
        if (parts.IsEmpty)
        {
            parts = aim.Bodies.Shapes(character); // no part weaker (a blast, a beam): where rounds land and what shows still count
        }
        Scatter scatter = Scatter.At(path.Length(), aim.Weapon.LauncherSpread, aim.Weapon.RoundSpread, solution.FlightTime, contact.Velocity.Length());
        AimChoice before = contact.WeakPoint.Current;
        (sightContact, sightShooter, sightLead, sightMuzzle) = (contact, me, solution.Impact - contact.Position, solution.Muzzle);
        sightWalled = aim.Fire.MuzzleBlocked(me, aim.Weapon, new Vector2(solution.Muzzle.X, solution.Muzzle.Y));
        inSight ??= InSight;
        AimChoice choice = contact.WeakPoint.Choose(parts, path, scatter, main, inSight);
        sightContact = null;
        if (choice.Part < 0 || choice.Part >= limbs.Length || contact.WeakPoint.Current.Part < 0)
        {
            Clear(contact);
            return;
        }
        SetLimb(contact, choice.Part);
        float moved = MathF.Sqrt((choice.Offset - before.Offset) * (choice.Offset - before.Offset) + (choice.Depth - before.Depth) * (choice.Depth - before.Depth));
        if (before.Part != choice.Part || moved > Jump)
        {
            bool glides = before.Part >= 0 && choice.Glides && aim.Weapon.Kind == WeaponKind.Handheld && contact.WeakOffsetLimb == before.Part;
            if (glides)
            {
                // A better point on the body and every round on the way would still strike it: the point steps at once and
                // a hand's aim eases over from where it is.
                contact.WeakOffsetLimb = -1;
                contact.GlideNext = true;
            }
            else
            {
                Step(contact);
            }
        }
        // To where a round aimed there meets the body (across the shot and along it), riding with the part.
        contact.WeakShift = (new Vector2(-shot.Y, shot.X) * choice.Offset + new Vector2(shot.X, shot.Y) * choice.Depth) * 100f;
        contact.HitChance = choice.HitChance;
        contact.WeakIsHead = limbs[choice.Part] is { type: LimbType.Head };
    }

    /// <summary>
    /// With the aim point hidden, whether a round still reaches another part of the body: the focus chooses its point again
    /// among the parts in sight (unless it chose a moment ago); any other contact counts while some part of it shows.
    /// </summary>
    public bool InSightElsewhere(Character me, Contact contact, in AimSolution solution, bool focused, double now)
    {
        if (contact.Character is not { } character || aim.Fire.MuzzleBlocked(me, aim.Weapon, new Vector2(solution.Muzzle.X, solution.Muzzle.Y)))
        {
            return false;
        }
        if (focused)
        {
            if (now - contact.WeakPointAt >= AimRules.LockedBlockInterval)
            {
                contact.WeakPointAt = double.NegativeInfinity;
                Choose(me, contact, solution, now);
            }
            if (contact.WeakPoint.Current.Part < 0)
            {
                return false;
            }
            Step(contact); // the chosen point, where its part is now: a step, not motion
            return true;
        }
        NumVector2 from = ShotStart(solution);
        int count = BodyGeometry.Surface(aim.Bodies.Shapes(character), solution.Impact - from, surface);
        NumVector2 lead = solution.Impact - contact.Position;
        for (int i = 0; i < count; i++)
        {
            NumVector2 at = surface[i] + lead;
            NumVector2 start = SightStart(at, solution.Muzzle, walled: false); // a walled muzzle returned above
            if (!aim.Fire.PathBlocked(me, aim.Weapon, contact, new Vector2(start.X, start.Y), new Vector2(at.X, at.Y), out _))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Whether a held weapon's round reaches <paramref name="character"/> in another physics space, through a breach or an
    /// open hatch: its centre, or one of four points over it where rounds would strike.
    /// </summary>
    public bool ThroughBreach(Character character)
    {
        if (character.AnimController.MainLimb is not { Removed: false } main)
        {
            return false;
        }
        Vector2 from = aim.Weapon.PivotDisplay / 100f, centre = main.WorldPosition / 100f;
        if (aim.Fire.WallFree(aim.Weapon, from, centre))
        {
            return true;
        }
        int count = BodyGeometry.Surface(aim.Bodies.Shapes(character), new NumVector2(centre.X - from.X, centre.Y - from.Y), surface.AsSpan(0, BreachPoints));
        for (int i = 0; i < count; i++)
        {
            if (aim.Fire.WallFree(aim.Weapon, from, new Vector2(surface[i].X, surface[i].Y)))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Back to the body's centre, with no choice held.</summary>
    public static void Clear(Contact contact)
    {
        SetLimb(contact, -1);
        contact.WeakShift = Vector2.Zero;
        contact.HitChance = 0f;
        contact.WeakIsHead = false;
        contact.Glide.Stop();
        contact.GlideNext = false;
        contact.WeakPoint.Reset();
    }

    /// <summary>The aim takes its new point at once: a step, not motion (the lead's rate is learnt again from it).</summary>
    private static void Step(Contact contact)
    {
        contact.WeakOffsetLimb = -1;
        contact.Glide.Stop();
        contact.GlideNext = false;
        contact.Lead.Reset();
    }

    private static void SetLimb(Contact contact, int limb)
    {
        if (limb != contact.WeakLimb)
        {
            contact.WeakLimb = limb;
            contact.Lead.Reset();
        }
    }

    /// <summary>
    /// Where the line a round follows starts, as the choice reads its direction and distance: a turret's muzzle; a held
    /// weapon's aim source, since its muzzle turns about it with every angle asked and up close the line moved with the
    /// weapon. Its sight tests start where the round does (<see cref="SightStart"/>).
    /// </summary>
    private NumVector2 ShotStart(in AimSolution solution) => aim.Weapon.Kind == WeaponKind.Handheld ? aim.Weapon.Launcher.Pivot : solution.Muzzle;

    /// <summary>
    /// Where a round aimed at <paramref name="at"/> starts its flight, for the sight tests: a turret's muzzle; a held
    /// weapon's barrel turned toward the point (<see cref="Launcher.LaunchToward"/>), so a crewmate used as a shield in
    /// front of the shooter does not hide the target.
    /// </summary>
    private NumVector2 SightStart(NumVector2 at, NumVector2 muzzle, bool walled) =>
        aim.Weapon.Kind == WeaponKind.Handheld ? aim.Weapon.Launcher.LaunchToward(at, walled) : muzzle;

    private bool InSight(NumVector2 point)
    {
        if (sightContact is null || sightShooter is null)
        {
            return false;
        }
        NumVector2 at = point + sightLead;
        NumVector2 start = SightStart(at, sightMuzzle, sightWalled);
        return !aim.Fire.PathBlocked(sightShooter, aim.Weapon, sightContact, new Vector2(start.X, start.Y), new Vector2(at.X, at.Y), out _);
    }
}
