using Barohaka.Platform.Bindings;
using Barohaka.Client.Platform.Bindings;
using Barohaka.Client.Platform.Input;
using Barohaka.Client.World.Contacts;
using Barohaka.World.Contacts;
using Barohaka.World.Weapon;
using Barohaka.Core.Aim;
using Barohaka.Core.Targeting;
using Barohaka.Gunnery;
using Barohaka.Core.Settings;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.Features.Aim;

/// <summary>
/// The lock's hand on the weapon, through the game's own aim input (ADR-0003): after the game sets the cursor from the
/// mouse, the lock replaces it with its command while it steers. A turret's barrel is led onto the lead through its
/// spring (BarrelController); a held weapon is pointed so its next round leaves along the solved angle (HeldAim). The
/// player's own cursor only eases toward the followed target, and the player's movement always wins.
/// </summary>
internal sealed class AimSteering(AimState aim, AimSelection selection)
{
    /// <summary>How far from the pivot a turret's synthetic cursor sits, display units (at least on the target).</summary>
    private const float CommandCursorDistance = 600f;

    /// <summary>How fast the cursor eases toward the followed target's marker, per second, and the most it moves a tick at 60 fps, pixels.</summary>
    private const float CursorPullRate = 3f, CursorPullMax = 4f;

    private double commandTime = double.NaN;
    private Vector2 commandCursor;
    private float pendingNative;
    private bool pendingValid;
    private Vector2 pullRemainder;

    /// <summary>Character.UpdateLocalCursor postfix: the lock's command replaces the aim while it steers.</summary>
    public void AfterCursor(Character character)
    {
        if (character != Character.Controlled || !aim.HasWeapon)
        {
            return;
        }
        if (aim.Weapon.Kind == WeaponKind.Handheld)
        {
            if (aim.Guided && !aim.Suspended && aim.Assist.Steering && aim.Contacts.TryGet(aim.Assist.TargetId, out Contact aimed) && aimed.Solution.IsHit)
            {
                AimHeld(character, aimed);
            }
            return;
        }
        double now = Timing.TotalTime;
        if (now == commandTime)
        {
            // The game calls UpdateLocalCursor twice a tick; the command is computed once and applied again.
            character.CursorPosition = commandCursor;
            return;
        }
        Turret turret = aim.Weapon.Turret!;
        Vector2 toCursor = character.CursorWorldPosition - aim.Weapon.PivotDisplay;
        float playerNative = -MathF.Atan2(toCursor.Y, toCursor.X);
        // Following, or waiting a moment for the solution to come back: the barrel keeps to the lead, or waits at the arc's
        // edge, instead of stopping where the blink found it.
        if (aim.Suspended || aim.Assist.Phase is not (AssistPhase.Following or AssistPhase.Waiting)
            || !aim.Contacts.TryGet(aim.Assist.TargetId, out Contact target)
            || SteeringReference.Hold(target.Solution, target.Blocked, target.SolvedAt, target.Lead, now, AimRules.CommandDelaySeconds) is not { } steering)
        {
            pendingNative = playerNative;
            pendingValid = true;
            commandTime = double.NaN;
            return;
        }
        var barrel = new BarrelState(turret.BarrelRotation, WeaponBindings.AngularVelocity(turret));
        TurretDynamics dynamics = aim.Weapon.Dynamics;
        BarrelState predicted = pendingValid ? BarrelController.Predict(dynamics, barrel, [pendingNative]) : barrel;
        float command = BarrelController.Command(dynamics, predicted, -steering.Angle, -steering.Rate);
        Vector2 targetDisplay = new(target.Position.X * 100f, target.Position.Y * 100f);
        // On the target, not just in its direction: the cursor sits on it.
        float distance = MathF.Max(CommandCursorDistance, Vector2.Distance(aim.Weapon.PivotDisplay, targetDisplay));
        float angle = -command;
        Vector2 cursorWorld = aim.Weapon.PivotDisplay + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * distance;
        commandCursor = character.Submarine is null ? cursorWorld : cursorWorld - character.Submarine.Position;
        character.CursorPosition = commandCursor;
        commandTime = now;
        pendingNative = command;
        pendingValid = true;
    }

    /// <summary>Another weapon or none: what was pending for the last one goes.</summary>
    public void Reset()
    {
        pendingValid = false;
        commandTime = double.NaN;
        pullRemainder = Vector2.Zero;
    }

    /// <summary>
    /// Points a held weapon so its next round leaves at the solved angle (docs/03-aim-model.md §8, <see cref="HeldPointing"/>);
    /// in multiplayer the server rebuilds the cursor along the angle sent.
    /// </summary>
    private void AimHeld(Character character, Contact aimed)
    {
        if (HeldPointing.Cursor(character, aim.Weapon.Item, aimed.Solution.Angle, sentToServer: GameMain.Client is not null, overdrive: true) is { } point)
        {
            character.CursorPosition = character.Submarine is null ? point : point - character.Submarine.Position;
        }
    }

    /// <summary>
    /// While the lock follows a target, the player's cursor (not the barrel, already steered) eases gently toward the
    /// target's marker so it keeps up and is not pulled off it by accident; the player's own movement always wins.
    /// </summary>
    public void PullCursor(float deltaTime, float drawScale)
    {
        if (!aim.Assist.Steering || aim.Suspended || InputGuard.MenuOrUnfocused
            || !aim.Contacts.TryGet(aim.Assist.TargetId, out Contact followed) || !followed.Solution.IsHit
            || selection.Marker(GameMain.GameScreen.Cam, followed, drawScale) is not { } marker)
        {
            pullRemainder = Vector2.Zero;
            return;
        }
        Vector2 mouse = PlayerInput.MousePosition;
        Vector2 toward = marker - mouse;
        float distance = toward.Length();
        if (distance < 3f)
        {
            pullRemainder = Vector2.Zero;
            return;
        }
        float step = MathF.Min(distance * MathF.Min(1f, deltaTime * CursorPullRate), CursorPullMax * MathF.Max(GUI.Scale, 0.1f) * deltaTime * 60f);
        Vector2 move = toward / distance * step + pullRemainder;
        var whole = new Point((int)MathF.Round(move.X), (int)MathF.Round(move.Y));
        pullRemainder = move - whole.ToVector2();
        if (whole != Point.Zero)
        {
            Microsoft.Xna.Framework.Input.Mouse.SetPosition((int)mouse.X + whole.X, (int)mouse.Y + whole.Y);
        }
    }

    /// <summary>
    /// The camera zooms farther out at a turret (TurretZoom, A12) and reaches farther with a held weapon (its aim offset
    /// times the factor, A10), through the shared zoom limit.
    /// </summary>
    public void ApplyZoom(bool atTurret)
    {
        AimSettings settings = aim.Context.Settings.Aim;
        var zoom = aim.Context.Zoom;
        if (atTurret && settings.WeaponZoom > 1f && zoom.GameOffset > 0f)
        {
            Camera cam = GameMain.GameScreen.Cam;
            zoom.Request("aim", TurretZoom.Limit(cam.DefaultZoom, zoom.GameValue(cam), zoom.GameOffset, settings.WeaponZoom));
            zoom.RequestOffset(TurretZoom.FullOffset);
        }
        else
        {
            zoom.Release("aim");
            zoom.RequestOffset(0f);
        }
        zoom.RequestOffsetScale(atTurret ? 1f : settings.HandZoom);
    }

    public void RestoreZoom()
    {
        aim.Context.Zoom.Release("aim");
        aim.Context.Zoom.RequestOffset(0f);
        aim.Context.Zoom.RequestOffsetScale(1f);
    }
}
