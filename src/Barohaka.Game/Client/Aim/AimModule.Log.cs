using Barohaka.Core.Ballistics;
using Barohaka.Core.Mathematics;
using Barohaka.Core.Targeting;
using Barohaka.Input;
using Barotrauma;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Aim;

/// <summary>The aim log (ModData/Barohaka/aim-log.txt): what the lock saw and did, for checking precision after play.</summary>
internal sealed partial class AimModule
{
    /// <summary>
    /// The aim log (<see cref="AimLog"/>): each lock-button press with every candidate, a lost lock, and a sample a second
    /// while locked. Strings are built only on those events.
    /// </summary>
    private void WriteLog(bool pressed, AssistEvent lockEvent, double now)
    {
        if (pressed)
        {
            log.Begin("press").Append(" event=").Append(lockEvent)
                .Append(" weapon=").Append(weapon.Item?.Prefab.Identifier.Value).Append(" read=").Append(hasWeapon)
                .Append(" round=").Append(weapon.Round.Value).Append(" shotKnown=").Append(weapon.ShotKnown)
                .Append(" ready=").Append(weapon.Readiness).Append(" suspended=").Append(suspended)
                .Append(" menu=").Append(GUI.InputBlockingMenuOpen).Append(" focus=").Append(GameMain.WindowActive)
                .Append(" typing=").Append(InputGuard.Typing)
                .Append(" alwaysOn=").Append(context.Settings.Current.Aim.LockAlwaysOn)
                .Append(" targets=").Append(scanner.Targets.Count).Append(" candidates=").Append(candidateCount);
            log.Flush();
            for (int i = 0; i < Math.Min(candidateCount, 12); i++)
            {
                LockCandidate candidate = candidates[i];
                System.Text.StringBuilder line = log.Begin("  candidate").Append(" id=").Append(candidate.Id)
                    .Append(" cursorPx=").Append(candidate.CursorDistance.ToString("0"))
                    .Append(" cursorDeg=").Append(MathHelper.ToDegrees(candidate.CursorAngle).ToString("0.0"))
                    .Append(" score=").Append(AimAssist.Score(candidate).ToString("0.00"));
                if (scanner.TryGet(candidate.Id, out Target target))
                {
                    AppendTarget(line, target);
                }
                log.Flush();
            }
        }
        else if (lockEvent is AssistEvent.Captured or AssistEvent.Switched or AssistEvent.Released or AssistEvent.Lost)
        {
            System.Text.StringBuilder line = log.Begin(lockEvent.ToString().ToLowerInvariant()).Append(" weapon=").Append(weapon.Item?.Prefab.Identifier.Value);
            if (scanner.TryGet(assist.TargetId, out Target taken))
            {
                AppendTarget(line, taken);
            }
            log.Flush();
        }

        if (assist.TargetId >= 0 && now - lastLogSample >= 1.0 && scanner.TryGet(assist.TargetId, out Target locked))
        {
            lastLogSample = now;
            System.Text.StringBuilder line = log.Begin("following").Append(" phase=").Append(assist.Phase).Append(" pull=").Append(assist.PullFraction.ToString("0.00"))
                .Append(" suspended=").Append(suspended).Append(" ready=").Append(weapon.Readiness)
                .Append(" barrelDeg=").Append(MathHelper.ToDegrees(weapon.BarrelAngle).ToString("0.0"))
                .Append(" commandDeg=").Append(MathHelper.ToDegrees(-pendingNative).ToString("0.0"));
            if (locked.Solution.IsHit)
            {
                line.Append(" errorDeg=").Append(MathHelper.ToDegrees(Angle.Delta(weapon.BarrelAngle, locked.Solution.Angle)).ToString("0.00"));
            }
            AppendTarget(line, locked);
            log.Flush();
        }
    }

    private static void AppendTarget(System.Text.StringBuilder line, Target target)
    {
        string name = target.Entity switch
        {
            Character character => character.SpeciesName.Value,
            Submarine sub => sub.Info?.Name ?? "submarine",
            _ => target.Entity.GetType().Name,
        };
        line.Append(" target=").Append(target.Kind).Append(':').Append(name)
            .Append(" distM=").Append(target.Distance.ToString("0.0"))
            .Append(" status=").Append(target.Solution.Status).Append(" blocked=").Append(target.Blocked)
            .Append(" flightS=").Append(target.Solution.FlightTime.ToString("0.00"))
            .Append(" weakLimb=").Append(target.WeakLimb);
    }
}
