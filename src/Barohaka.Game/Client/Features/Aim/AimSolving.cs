using Barohaka.Client.World.Contacts;
using Barohaka.World.Contacts;
using Barohaka.Core.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.Core.Targeting;
using Barohaka.Gunnery;
using Barotrauma;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Client.Features.Aim;

/// <summary>
/// Solves the contacts: the focus every tick with its weak point, the rest on the core's schedule (AimRules), each through
/// the shared <see cref="ContactSolver"/>; and the area aim of a round that strikes an area, never on the own side.
/// </summary>
internal sealed class AimSolving(AimState aim, ContactSolver solver)
{
    private const int AreaCap = 32;
    private readonly NumVector2[] areaAt = new NumVector2[AreaCap];
    private readonly Contact[] areaContacts = new Contact[AreaCap];
    private readonly int[] areaMembers = new int[AreaCap];
    private readonly NumVector2[] crewOutside = new NumVector2[64];

    /// <summary>Solves every contact due this tick.</summary>
    public void SolveContacts(Character me, double now)
    {
        List<Contact> contacts = aim.Contacts.Contacts;
        if (!aim.Weapon.ShotKnown)
        {
            foreach (Contact contact in contacts)
            {
                ContactReading.Refresh(contact, aim.Weapon.PivotDisplay, now, solver.FrameVelocityFor(contact));
                contact.Solution = AimSolution.Fail(AimStatus.Invalid);
            }
            return;
        }
        int focus = aim.FocusId;
        if (focus != aim.LastFocus)
        {
            // The weak point belongs to the focus: the target that lost it shows its plain lead at once.
            if (aim.Contacts.TryGet(aim.LastFocus, out Contact previous))
            {
                WeakPoints.Clear(previous);
            }
            aim.LastFocus = focus;
        }
        int count = contacts.Count, solved = 0;
        for (int i = 0; i < count; i++)
        {
            Contact contact = contacts[(aim.RoundRobin + i) % count];
            bool focused = contact.Id == focus;
            if (!AimRules.SolveNow(focused, solved, now - contact.SolvedAt)
                || !ContactReading.Refresh(contact, aim.Weapon.PivotDisplay, now, solver.FrameVelocityFor(contact)))
            {
                continue;
            }
            solver.Solve(me, contact, now, focused);
            solved += focused ? 0 : 1;
        }
        aim.RoundRobin = count == 0 ? 0 : (aim.RoundRobin + solved) % count;
    }

    /// <summary>
    /// The area aim: with a round that strikes an area every target its blast takes is marked; a fused round's lead moves
    /// to the group's centre when the core's rule takes it (AimRules.TakeGroupCentre).
    /// </summary>
    public void PlanArea(Character me, double now)
    {
        aim.HasArea = false;
        foreach (Contact contact in aim.Contacts.Contacts)
        {
            contact.InArea = false;
            contact.AreaCount = 0;
        }
        float radius = MathF.Max(aim.Weapon.BlastRadius, aim.Weapon.BurstReach);
        if (!aim.Guided || radius < 0.5f || !aim.Contacts.TryGet(aim.FocusId, out Contact focus) || !focus.Solution.IsHit)
        {
            return;
        }
        int count = 0, focusIndex = -1;
        foreach (Contact contact in aim.Contacts.Contacts)
        {
            if (count == AreaCap || contact.Kind == ContactKind.Submarine && contact != focus)
            {
                continue;
            }
            focusIndex = contact == focus ? count : focusIndex;
            areaContacts[count] = contact;
            areaAt[count++] = contact.Position + contact.Velocity * focus.Solution.FlightTime;
        }
        if (focusIndex < 0)
        {
            return;
        }
        int members = AreaGroup.Gather(areaAt.AsSpan(0, count), focusIndex, radius * AimRules.GatherShare, areaMembers, out _);
        if (members >= 2 && focus.Kind != ContactKind.Submarine && aim.Weapon.BurstReach > 0f)
        {
            NumVector2 position = NumVector2.Zero, velocity = NumVector2.Zero;
            for (int k = 0; k < members; k++)
            {
                position += areaContacts[areaMembers[k]].Position;
                velocity += areaContacts[areaMembers[k]].Velocity;
            }
            var group = new TargetMotion(position / members, velocity / members, NumVector2.Zero);
            AimSolution plan = InterceptSolver.Solve(new AimRequest(aim.Weapon.Launcher, aim.Weapon.Shot, group, aim.LatencySeconds + AimRules.CommandDelaySeconds,
                aim.Weapon.ReachSeconds, aim.Weapon.SubmergedFraction, WarmFlightTime: focus.Solution.FlightTime, BurstReach: aim.Weapon.BurstReach,
                Medium: solver.MediumToward(group.Position)));
            float focusFromImpact = NumVector2.Distance(focus.Position + focus.Velocity * plan.FlightTime, plan.Impact);
            if (AimRules.TakeGroupCentre(members, focusIsSubmarine: false, aim.Weapon.BurstReach, plan.IsHit, focusFromImpact, radius, BlastReachesOwn(plan.Impact)))
            {
                focus.Solution = plan;
                if (AimRules.CheckBlockNow(focused: true, now - focus.BlockCheckedAt))
                {
                    focus.BlockCheckedAt = now;
                    focus.Blocked = aim.Fire.IsBlocked(me, aim.Weapon, focus, plan, out var by);
                    focus.BlockedBy = focus.Blocked ? by : null;
                }
            }
        }
        aim.HasArea = true;
        aim.AreaImpact = new Vector2(focus.Solution.Impact.X * 100f, focus.Solution.Impact.Y * 100f);
        aim.AreaRadius = radius * 100f;
        aim.AreaDanger = BlastReachesOwn(focus.Solution.Impact);
        float time = focus.Solution.FlightTime;
        foreach (Contact contact in aim.Contacts.Contacts)
        {
            if (contact.Kind != ContactKind.Submarine && NumVector2.Distance(contact.Position + contact.Velocity * time, focus.Solution.Impact) <= radius)
            {
                contact.InArea = true;
                focus.AreaCount++;
            }
        }
    }

    /// <summary>True when a blast at <paramref name="impact"/> (sim) reaches the structure the weapon stands in or a crew member outside (A8).</summary>
    public bool BlastReachesOwn(NumVector2 impact)
    {
        float reach = MathF.Max(aim.Weapon.DangerRadius, MathF.Max(aim.Weapon.BlastRadius, aim.Weapon.BurstReach));
        (NumVector2, NumVector2)? own = null;
        if (aim.Weapon.Item.Submarine is { } structure)
        {
            Rectangle borders = structure.Borders;
            Vector2 min = structure.WorldPosition + new Vector2(borders.X, borders.Y - borders.Height);
            own = (new NumVector2(min.X / 100f, min.Y / 100f), new NumVector2((min.X + borders.Width) / 100f, (min.Y + borders.Height) / 100f));
        }
        int crew = 0;
        if (Character.Controlled is { } me)
        {
            foreach (Character member in aim.Context.Frame.Characters)
            {
                if (crew < crewOutside.Length && !member.Removed && !member.IsDead && member.Submarine is null && (member == me || member.TeamID == me.TeamID))
                {
                    crewOutside[crew++] = new NumVector2(member.WorldPosition.X / 100f, member.WorldPosition.Y / 100f);
                }
            }
        }
        return AimRules.BlastReachesOwn(impact, reach, own, crewOutside.AsSpan(0, crew));
    }
}
