using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Core.Aim;
using Barohaka.Core.Layout;
using Barohaka.Core.Mathematics;
using Barohaka.Core.Settings;
using Barohaka.Core.Targeting;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Client.Features.Aim.Hud;

/// <summary>
/// The lock in words. Its strip, always shown with a guided weapon, the map panel's width beside the map's corner: off,
/// the key that turns it on (smart vision's key when that is off); on, amber, with the followed target's distance or why
/// no shot reaches it, or that it is looking. By the followed target: following or no shot, distance, flight time and
/// the reason, and a dot on the lead when a round fired now would hit. By the cursor: the weapon's readiness
/// (RELOADING 0.8 s, a state, never an order) and a short note when the lock lets go or loses its target. Each readout is
/// a reserve in the layout: no label covers it.
/// </summary>
internal sealed class LockReadout(AimWords words, ClientContext context)
{
    private const float ToastSeconds = 0.9f;

    private Vector2 readoutAt;
    private bool readout;

    public void Plan(AimFrame aim, HudFrame hud, bool predict)
    {
        float s = hud.Scale;
        var screen = new NumVector2(hud.Screen.Width, hud.Screen.Height);
        if (aim.Guided)
        {
            var (min, max) = MapPanel.LockStrip(context.Settings.Map.Corner, s, screen);
            hud.Layout.Reserve(min, max);
        }
        readout = false;
        if (!predict)
        {
            return;
        }
        Vector2 mouse = PlayerInput.MousePosition;
        if (Readiness(aim, hud) is var (word, size) && word is not null)
        {
            AimLabels.Ask(hud, AimLabels.Readiness, 0, mouse + new Vector2(18f * s + size.X / 2f, 18f * s), size, 0f, below: true);
        }
        if (Toast(aim, hud.Now) is { } toast)
        {
            Vector2 toastSize = hud.Texts.Measure(toast);
            AimLabels.Ask(hud, AimLabels.Toast, 0, mouse + new Vector2(18f * s + toastSize.X / 2f, -18f * s), toastSize, 0f, below: false);
        }
        if (aim.TryGet(aim.LockedId, out ContactMark target))
        {
            readout = true;
            Vector2 box = ReadoutSize(aim, hud, target);
            // By the target, whole on the screen.
            Vector2 at = Anchor(hud, target) + new Vector2(14f * s, 12f * s);
            readoutAt = Vector2.Clamp(at, Vector2.Zero, Vector2.Max(Vector2.Zero, new Vector2(hud.Screen.Width, hud.Screen.Height) - box));
            Reserve(hud, readoutAt, box);
        }
    }

    public void Draw(SpriteBatch sb, AimFrame aim, HudFrame hud, bool predict)
    {
        if (aim.Guided)
        {
            Strip(sb, aim, hud);
        }
        if (!predict)
        {
            return;
        }
        if (readout && aim.TryGet(aim.LockedId, out ContactMark target))
        {
            Followed(sb, aim, hud, target);
        }
        if (aim.SmartVision && aim.Phase == AssistPhase.Searching)
        {
            // On and looking: a faint ring around the cursor where a target is taken (the lock radius setting).
            hud.Pen.Ring(sb, PlayerInput.MousePosition, aim.CaptureRadius * MathF.Max(GUI.Scale, 0.1f), Theme.Lock * 0.16f, MathF.Max(1f, Theme.Stroke * hud.Scale), 64);
        }
        if (Readiness(aim, hud) is var (word, size) && word is not null && AimLabels.Where(hud, AimLabels.Readiness, 0, out Vector2 readinessAt))
        {
            Color color = aim.Readiness == WeaponReadiness.Reloading ? Theme.Ink * 0.7f : Theme.Hostile * 0.9f;
            hud.Pen.Text(sb, GUIStyle.SmallFont, word, readinessAt, color, Vector2.Zero, size);
        }
        if (Toast(aim, hud.Now) is { } toast && AimLabels.Where(hud, AimLabels.Toast, 0, out Vector2 toastAt))
        {
            float alpha = 1f - Pen.EaseOut((float)(hud.Now - aim.EventAt) / ToastSeconds);
            hud.Pen.Text(sb, GUIStyle.SmallFont, toast, toastAt, Theme.Ink * alpha, Vector2.Zero, hud.Texts.Measure(toast));
        }
    }

    private void Strip(SpriteBatch sb, AimFrame aim, HudFrame hud)
    {
        Pen pen = hud.Pen;
        float s = hud.Scale;
        var (lo, hi) = MapPanel.LockStrip(context.Settings.Map.Corner, s, new NumVector2(hud.Screen.Width, hud.Screen.Height));
        Vector2 min = new(lo.X, lo.Y), max = new(hi.X, hi.Y);
        bool on = aim.SmartVision && aim.LockOn;
        string word = !aim.SmartVision ? words.NeedsVision : on ? words.On : words.Off;
        pen.Fill(sb, min, max, on ? Theme.Lock * 0.22f : Theme.Shadow * 0.62f);
        if (on)
        {
            float width = MathF.Max(1f, Theme.Stroke * s);
            pen.Line(sb, min, new Vector2(max.X, min.Y), Theme.Lock, width, shadow: false);
            pen.Line(sb, new Vector2(min.X, max.Y), max, Theme.Lock, width, shadow: false);
        }
        var position = new Vector2(min.X + 8f * s, (min.Y + max.Y) / 2f);
        position.X += Write(sb, hud, word, position, on ? Theme.Lock : Theme.Ink * 0.8f) + 10f * s;
        if (!on)
        {
            // The key that turns it on: smart vision's while that is off, else the lock's own.
            Write(sb, hud, context.Keys.NameOf(aim.SmartVision ? KeyBindings.Lock : KeyBindings.Sight), position, Theme.Ink * 0.55f);
            return;
        }
        if (!aim.TryGet(aim.LockedId, out ContactMark target))
        {
            Write(sb, hud, words.Nothing, position, Theme.Ink * 0.6f);
            return;
        }
        var (distance, size) = hud.Texts.Number(words.Metres, (int)MathF.Round(target.Distance));
        hud.Pen.Text(sb, GUIStyle.SmallFont, distance, position, Theme.Ink * 0.85f, new Vector2(0f, 0.5f), size);
        position.X += size.X + 10f * s;
        if (words.Reason(target.Blocked, target.BlockedBy, aim.Kind == WeaponKind.Handheld, target.Solution.Status) is { } reason)
        {
            Write(sb, hud, reason, position, Theme.Hostile * 0.9f);
        }
    }

    private float Write(SpriteBatch sb, HudFrame hud, string text, Vector2 position, Color color)
    {
        Vector2 size = hud.Texts.Measure(text);
        hud.Pen.Text(sb, GUIStyle.SmallFont, text, position, color, new Vector2(0f, 0.5f), size);
        return size.X;
    }

    /// <summary>By the followed target: its state, distance and flight time on one line, the reason under it.</summary>
    private void Followed(SpriteBatch sb, AimFrame aim, HudFrame hud, in ContactMark target)
    {
        float s = hud.Scale;
        if (target.Solution.IsHit)
        {
            // Will the round leave the barrel on the lead? Angular error times range, against the target's size.
            float miss = MathF.Abs(Angle.Delta(aim.BarrelAngle, target.Solution.Angle)) * target.Distance;
            if (!target.Blocked && miss < target.HitRadius * 0.8f && aim.Readiness == WeaponReadiness.Ready)
            {
                hud.Pen.Dot(sb, Anchor(hud, target), 5f * s, Theme.Lock);
            }
        }
        string word = aim.Phase == AssistPhase.Following ? words.Following : words.NoShot;
        Vector2 position = readoutAt, wordSize = hud.Texts.Measure(word);
        hud.Pen.Text(sb, GUIStyle.SmallFont, word, position, Theme.Lock, Vector2.Zero, wordSize);
        position.X += wordSize.X + 8f * s;
        var (distance, distanceSize) = hud.Texts.Number(words.Metres, (int)MathF.Round(target.Distance));
        hud.Pen.Text(sb, GUIStyle.SmallFont, distance, position, Theme.Ink * 0.85f, Vector2.Zero, distanceSize);
        position.X += distanceSize.X + 8f * s;
        if (target.Solution.IsHit && target.Solution.FlightTime > 0f)
        {
            var (time, timeSize) = hud.Texts.Tenths(words.Seconds, (int)MathF.Round(target.Solution.FlightTime * 10f));
            hud.Pen.Text(sb, GUIStyle.SmallFont, time, position, Theme.Ink * 0.6f, Vector2.Zero, timeSize);
        }
        if (words.Reason(target.Blocked, target.BlockedBy, aim.Kind == WeaponKind.Handheld, target.Solution.Status) is { } reason)
        {
            hud.Pen.Text(sb, GUIStyle.SmallFont, reason, readoutAt + new Vector2(0f, wordSize.Y), Theme.Hostile * 0.85f, Vector2.Zero,
                hud.Texts.Measure(reason));
        }
    }

    private Vector2 ReadoutSize(AimFrame aim, HudFrame hud, in ContactMark target)
    {
        float s = hud.Scale;
        Vector2 word = hud.Texts.Measure(aim.Phase == AssistPhase.Following ? words.Following : words.NoShot);
        var (_, distance) = hud.Texts.Number(words.Metres, (int)MathF.Round(target.Distance));
        float width = word.X + 8f * s + distance.X + 8f * s, height = word.Y;
        if (target.Solution.IsHit && target.Solution.FlightTime > 0f)
        {
            width += hud.Texts.Tenths(words.Seconds, (int)MathF.Round(target.Solution.FlightTime * 10f)).Size.X;
        }
        if (words.Reason(target.Blocked, target.BlockedBy, aim.Kind == WeaponKind.Handheld, target.Solution.Status) is { } reason)
        {
            Vector2 size = hud.Texts.Measure(reason);
            (width, height) = (MathF.Max(width, size.X), height + size.Y);
        }
        return new Vector2(width, height);
    }

    private static Vector2 Anchor(HudFrame hud, in ContactMark target) =>
        hud.Camera.WorldToScreen(target.Solution.IsHit ? target.Mark : target.Point);

    private (string? Word, Vector2 Size) Readiness(AimFrame aim, HudFrame hud)
    {
        var (word, tenths) = words.Readiness(aim.Readiness, aim.ReloadSeconds);
        return word is null ? (null, default) : tenths >= 0 ? hud.Texts.Tenths(word, tenths) : (word, hud.Texts.Measure(word));
    }

    private string? Toast(AimFrame aim, double now) =>
        now - aim.EventAt <= ToastSeconds && aim.LastEvent is AssistEvent.Released or AssistEvent.Lost
            ? aim.LastEvent == AssistEvent.Lost ? words.Lost : words.Released
            : null;

    private static void Reserve(HudFrame hud, Vector2 min, Vector2 size) =>
        hud.Layout.Reserve(new NumVector2(min.X, min.Y), new NumVector2(min.X + size.X, min.Y + size.Y));
}
