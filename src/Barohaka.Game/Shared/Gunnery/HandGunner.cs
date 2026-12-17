using Barohaka.Core.Aim;
using Barohaka.Core.Mathematics;
using Barohaka.World;
using Barohaka.World.Contacts;
using Barohaka.World.Weapon;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace Barohaka.Gunnery;

/// <summary>
/// A bot with the visor fighting with a hand weapon (docs/adr/0025). The game's combat AI chooses the enemy, moves,
/// waits and fires; after it puts the cursor on the enemy, this solves the enemy as the player's aim solves its focus
/// (the lead, the weak point, the space the round flies in) and moves the cursor so the weapon points along the solved
/// shot. The angle the game added around the enemy (an NPC's wobble) turns the solved aim alike; a blocked or unsolved
/// shot leaves the game's own aim.
/// </summary>
internal sealed class HandGunner
{
    private readonly FireControl control;
    private readonly ContactSolver solver;
    private readonly HoldOffset hold = new();
    private Contact? contact;
    private Item? weaponItem;

    public HandGunner(WorldFrame frame)
    {
        // The AI sets the cursor after the bot's own update: the weapon turns to it a tick later than a player's does.
        control = new FireControl(frame) { LatencySeconds = AimRules.CommandDelaySeconds };
        solver = new ContactSolver(control, new WeakPoints(control));
    }

    /// <summary>When the bot last fought with it (game time).</summary>
    public double LastUsed { get; private set; }

    /// <summary>After the game's attack step: <paramref name="bot"/>'s cursor moved onto the solved shot at <paramref name="enemy"/>.</summary>
    public void Aim(Character bot, RangedWeapon weapon, Character enemy, double now)
    {
        LastUsed = now;
        if (weapon.Item != weaponItem)
        {
            // Another weapon: its hold settles anew, and a contact solved for the last one is not for this one.
            (weaponItem, contact) = (weapon.Item, null);
            hold.Reset();
        }
        control.Weapon = HeldWeaponReading.Read(bot, weapon, control.Reader.Rounds, control.Reader.Medium, hold);
        if (!control.Weapon.ShotKnown)
        {
            return;
        }
        if (contact?.Entity != enemy)
        {
            contact = new Contact(enemy.ID, enemy.IsHuman ? ContactKind.Human : ContactKind.Creature, enemy);
        }
        if (!ContactReading.Refresh(contact, control.Weapon.PivotDisplay, now, solver.FrameVelocityFor(contact)))
        {
            return;
        }
        solver.Solve(bot, contact, now, focused: true);
        if (!contact.Solution.IsHit || contact.Blocked
            || HeldPointing.Cursor(bot, weapon.Item, contact.Solution.Angle, sentToServer: false, overdrive: false) is not { } point)
        {
            return;
        }
        // The game's wobble (an NPC's), as the angle it puts between the enemy and the cursor it set, turns the solved aim alike.
        Vector2 source = bot.AnimController.AimSourceWorldPos;
        Vector2 toEnemy = enemy.WorldPosition - source, toGame = bot.CursorWorldPosition - source, toPoint = point - source;
        float wobble = Angle.Delta(MathF.Atan2(toEnemy.Y, toEnemy.X), MathF.Atan2(toGame.Y, toGame.X));
        float cos = MathF.Cos(wobble), sin = MathF.Sin(wobble);
        Vector2 cursor = source + new Vector2(toPoint.X * cos - toPoint.Y * sin, toPoint.X * sin + toPoint.Y * cos);
        bot.CursorPosition = bot.Submarine is null ? cursor : cursor - bot.Submarine.Position;
    }
}
