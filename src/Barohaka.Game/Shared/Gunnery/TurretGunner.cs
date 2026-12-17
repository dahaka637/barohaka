using Barohaka.Core.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.Core.Diagnostics;
using Barohaka.Core.Mathematics;
using Barohaka.Platform.Bindings;
using Barohaka.World;
using Barohaka.World.Contacts;
using Barohaka.World.Weapon;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace Barohaka.Gunnery;

/// <summary>
/// One turret worked by a bot with the visor (docs/adr/0025). The game's turret AI chooses the target; this solves it as
/// the player's aim solves its focus (the intercept, the weak point, the blocked line), leads the barrel onto it through
/// its spring (the same inverted controller as the player's lock, with the two commands a bot has in flight), and takes
/// back a shot the game asked for when the round it would release misses. Solved once a tick, however often the game asks.
/// </summary>
internal sealed class TurretGunner
{
    /// <summary>How far from the pivot the commanded cursor sits, display units (at least on the target).</summary>
    private const float CommandCursorDistance = 600f;

    /// <summary>A pause in the game's aiming this long forgets the target: its track starts afresh.</summary>
    private const double GapSeconds = 0.5;

    private readonly FireControl control;
    private readonly ContactSolver solver;
    private readonly CommandsInFlight flight = new();
    private Contact? contact;
    private Character? worker, sender;
    private double solvedTick = double.NaN, sampledAt = double.NegativeInfinity, pushedAt = double.NegativeInfinity;
    private bool taken;
    private Vector2 gameCursor;
    private bool overridden;

    public TurretGunner(Turret turret, WorldFrame frame)
    {
        Turret = turret;
        control = new FireControl(frame);
        solver = new ContactSolver(control, new WeakPoints(control));
    }

    public Turret Turret { get; }

    /// <summary>When a bot last worked it (game time).</summary>
    public double LastUsed { get; private set; }

    /// <summary>
    /// The game reached its aiming step for <paramref name="bot"/>, its target chosen: true when the visor's aim takes it
    /// over, with <paramref name="point"/> along the solved shot (world display units) when there is one to fire.
    /// </summary>
    public bool Aim(Character bot, double now, out Vector2? point)
    {
        LastUsed = now;
        if (now != solvedTick)
        {
            solvedTick = now;
            taken = Solve(bot, now);
        }
        point = taken && contact!.Solution.IsHit ? Along(Turret.Item.WorldPosition, contact.Solution) : null;
        return taken;
    }

    /// <summary>
    /// After the game's aiming step: when the visor's aim took the target, the barrel led onto the solution through the
    /// cursor and the shot the game asked for judged on the barrel the round would leave with; the game's own cursor otherwise.
    /// </summary>
    public void Steer(Character bot, double now)
    {
        Continue(bot, now);
        overridden = false;
        if (!taken || contact is null)
        {
            flight.Push(CursorCommand(bot)); // the game's own aim is the command sent
            return;
        }
        WeaponState weapon = control.Weapon;
        AimSolution solution = contact.Solution;
        var barrel = new BarrelState(Turret.BarrelRotation, WeaponBindings.AngularVelocity(Turret));
        // Planned before this tick's command joins the flight: the round released at the next use leaves with NextShot.
        var (planned, nextShot) = flight.Plan(weapon.Dynamics, barrel,
            SteeringReference.Hold(solution, contact.Blocked, contact.SolvedAt, contact.Lead, now, CommandsInFlight.DelaySeconds));
        if (planned is { } command)
        {
            Vector2 target = new(contact.Position.X * 100f, contact.Position.Y * 100f);
            float distance = MathF.Max(CommandCursorDistance, Vector2.Distance(weapon.PivotDisplay, target));
            Vector2 cursor = weapon.PivotDisplay + new Vector2(MathF.Cos(-command), MathF.Sin(-command)) * distance;
            (gameCursor, overridden) = (bot.CursorPosition, true);
            bot.CursorPosition = bot.Submarine is null ? cursor : cursor - bot.Submarine.Position;
            flight.Push(command);
        }
        else
        {
            flight.Push(CursorCommand(bot)); // nothing to steer to past the grace: the game's own aim
        }

        float dt = (float)Timing.Step;
        bool roundLeaves = GunneryRules.RoundLeaves(WeaponBindings.ReloadLeft(Turret), WeaponBindings.ChargeTime(Turret), Turret.CurrentMaxChargeTime,
            WeaponBindings.TryingToCharge(Turret), 1f + bot.GetStatValue(StatTypes.TurretChargeSpeed), dt);
        bool gameFires = bot.IsKeyDown(InputType.Shoot);
        float? error = solution.IsHit ? Angle.Delta(-nextShot.Rotation, solution.Angle) : null;
        float window = GunneryRules.FireWindow(System.Numerics.Vector2.Distance(solution.Muzzle, solution.Impact), contact.HitRadius,
            weapon.BurstReach, MathHelper.ToRadians(Turret.MaxAngleOffset));
        bool held = GunneryRules.Veto(gameFires, roundLeaves, solution.IsHit, contact.Blocked, error ?? MathF.PI, window);
        if (held)
        {
            bot.ClearInput(InputType.Shoot);
        }
        sampledAt = now;
    }

    /// <summary>
    /// The game left its aiming step this call (no target for now, still searching): its cursor stays where it last put
    /// it, as without the visor, instead of on the visor's last command.
    /// </summary>
    public void Pass(Character bot, double now)
    {
        LastUsed = now;
        Continue(bot, now);
        if (overridden)
        {
            bot.CursorPosition = gameCursor;
            overridden = false;
        }
        flight.Push(CursorCommand(bot));
    }

    /// <summary>The target forgotten (another target, a pause, the turret left idle, the round over).</summary>
    public void End()
    {
        contact = null;
        taken = false;
    }

    /// <summary>What is in flight is known only while the same bot sends a command every tick.</summary>
    private void Continue(Character bot, double now)
    {
        if (bot != sender || now - pushedAt > 2.5 * AimRules.CommandDelaySeconds)
        {
            flight.Clear();
            overridden = false;
        }
        (sender, pushedAt) = (bot, now);
    }

    private bool Solve(Character bot, double now)
    {
        if (bot != worker)
        {
            End();
            worker = bot;
        }
        if (contact is not null && now - sampledAt > GapSeconds)
        {
            End();
        }
        control.Weapon = control.Reader.ReadTurret(bot, Turret);
        if (WeaponBindings.CurrentTarget(Turret) is not Character target || target.Removed || target.IsDead
            || !GunneryRules.Takes(character: true, inSubmarine: target.Submarine is not null, control.Weapon.ShotKnown))
        {
            End();
            return false;
        }
        if (contact?.Entity != target)
        {
            End();
            contact = new Contact(target.ID, target.IsHuman ? ContactKind.Human : ContactKind.Creature, target);
        }
        if (!ContactReading.Refresh(contact, control.Weapon.PivotDisplay, now, Vector2.Zero))
        {
            End();
            return false;
        }
        solver.Solve(bot, contact, now, focused: true);
        return true;
    }

    /// <summary>The command the bot's cursor sends as it stands: its native angle from the pivot, as the periscope reads it.</summary>
    private float CursorCommand(Character bot)
    {
        Vector2 toCursor = bot.CursorWorldPosition - WeaponReader.PivotOf(Turret);
        return -MathF.Atan2(toCursor.Y, toCursor.X);
    }

    /// <summary>
    /// A point at the solved launch angle from <paramref name="from"/> (the turret's centre, world display units), as far as
    /// the meeting point: the game's pointing check measures the barrel against the direction from there.
    /// </summary>
    private static Vector2 Along(Vector2 from, in AimSolution solution)
    {
        float distance = MathF.Max(System.Numerics.Vector2.Distance(solution.Muzzle, solution.Impact) * 100f, CommandCursorDistance);
        return from + new Vector2(MathF.Cos(solution.Angle), MathF.Sin(solution.Angle)) * distance;
    }
}
