using Barohaka.Core.Ballistics;
using Barohaka.Core.Mathematics;
using Barohaka.Core.Settings;
using Barohaka.Core.Targeting;
using Barohaka.Localization;
using Barohaka.Rendering;
using Barohaka.Runtime;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Aim;

/// <summary>
/// Draws the aim overlay in screen space (docs/04-visual-language.md §3): corner brackets on hostile contacts, a ring at
/// each lead point joined to its target by a faint dashed leader, the barrel's line of fire, edge chevrons for contacts off
/// screen, and the lock in amber. Information is quiet by default and loud only for the locked target.
/// </summary>
internal sealed class AimHud
{
    private const float AcquireAnimationSeconds = 0.2f;
    private const float PulseSeconds = 0.35f;
    private const float HitFlashSeconds = 0.25f;
    private const float ToastSeconds = 0.9f;
    private const float HoverRadius = 90f;
    private const float BarrelLineMetres = 120f;

    private readonly ClientContext context;
    private double eventAt = double.NegativeInfinity;
    private AssistEvent lastEvent;
    private double acquiredAt = double.NegativeInfinity;
    private int textVersion = -1;
    private string lockWord = "", holdWord = "", nothingWord = "", lostWord = "", metres = "{0} m", seconds = "{0} s";
    private string onWord = "", offWord = "", disabledWord = "", releasedWord = "", dangerWord = "", timesFormat = "×{0}";
    private string outrunWord = "", unpredictableWord = "";
    private string ownHullWord = "", blockedWord = "", rangeWord = "", arcWord = "", closeWord = "", reloadWord = "", ammoWord = "", powerWord = "";

    public AimHud(ClientContext context) => this.context = context;

    public void OnAssistEvent(AssistEvent lockEvent, double now)
    {
        if (lockEvent == AssistEvent.None)
        {
            return;
        }
        lastEvent = lockEvent;
        eventAt = now;
        if (lockEvent is AssistEvent.Captured or AssistEvent.Switched)
        {
            acquiredAt = now;
        }
    }

    /// <summary>
    /// The aimlock's state, always shown at a turret: a strip the width of the map panel, under it in a top corner and
    /// above it in a bottom one (in the same place when the map is closed). Off: the button that turns it on. On: amber;
    /// with the followed target's distance, or why no shot reaches it; without one, that it is looking.
    /// </summary>
    public void RenderLockState(SpriteBatch sb, AimModule aim)
    {
        RefreshTexts();
        float s = Draw.Scale;
        BarohakaSettings settings = context.Settings.Current;
        var (center, half) = Tactical.MapModule.Panel(settings, s);
        float height = 26f * s, gap = 6f * s;
        bool top = settings.Map.Corner is ScreenCorner.TopLeft or ScreenCorner.TopRight;
        float y = top ? center.Y + half + gap : center.Y - half - gap - height;
        var min = new Vector2(center.X - half, y);
        var max = new Vector2(center.X + half, y + height);

        bool on = settings.Aim.Lock && aim.Assist.Active;
        string word = !settings.Aim.Lock ? disabledWord : on ? onWord : offWord;
        Color color = on ? Theme.Lock : Theme.Ink * (settings.Aim.Lock ? 0.8f : 0.5f);
        Draw.Fill(sb, min, max, on ? Theme.Lock * 0.22f : Theme.Shadow * 0.62f);
        if (on)
        {
            float width = MathF.Max(1f, Theme.Stroke * s);
            Draw.Line(sb, min, new Vector2(max.X, min.Y), Theme.Lock, width, shadow: false);
            Draw.Line(sb, new Vector2(min.X, max.Y), max, Theme.Lock, width, shadow: false);
        }

        var position = new Vector2(min.X + 8f * s, (min.Y + max.Y) / 2f);
        Vector2 wordSize = context.TextCache.Measure(word);
        Draw.Text(sb, GUIStyle.SmallFont, word, position, color, new Vector2(0f, 0.5f), wordSize);
        position.X += wordSize.X + 10f * s;
        if (!settings.Aim.Lock)
        {
            return;
        }
        if (!on)
        {
            string button = aim.LockBinding?.Name ?? settings.Aim.LockBinding;
            Draw.Text(sb, GUIStyle.SmallFont, button, position, Theme.Ink * 0.55f, new Vector2(0f, 0.5f), context.TextCache.Measure(button));
            return;
        }
        if (!aim.Scanner.TryGet(aim.Assist.TargetId, out Target target))
        {
            Draw.Text(sb, GUIStyle.SmallFont, nothingWord, position, Theme.Ink * 0.6f, new Vector2(0f, 0.5f), context.TextCache.Measure(nothingWord));
            return;
        }
        var (distance, distanceSize) = context.TextCache.Number(metres, (int)MathF.Round(target.Distance));
        Draw.Text(sb, GUIStyle.SmallFont, distance, position, Theme.Ink * 0.85f, new Vector2(0f, 0.5f), distanceSize);
        position.X += distanceSize.X + 10f * s;
        string? reason = target.Blocked ? (target.OwnHull ? ownHullWord : blockedWord) : target.Solution.Status switch
        {
            AimStatus.OutOfRange => rangeWord,
            AimStatus.OutsideArc => arcWord,
            AimStatus.TooClose => closeWord,
            AimStatus.Outrun => outrunWord,
            AimStatus.NoConvergence => unpredictableWord,
            _ => null,
        };
        if (reason is not null)
        {
            Draw.Text(sb, GUIStyle.SmallFont, reason, position, Theme.Hostile * 0.9f, new Vector2(0f, 0.5f), context.TextCache.Measure(reason));
        }
    }

    public void Render(SpriteBatch sb, Camera cam, AimModule aim)
    {
        RefreshTexts();
        double now = Timing.TotalTime;
        float s = Draw.Scale;
        float width = MathF.Max(1f, Theme.Stroke * s);
        Vector2 mouse = PlayerInput.MousePosition;
        Rectangle screen = new(0, 0, GameMain.GraphicsWidth, GameMain.GraphicsHeight);
        WeaponSnapshot weapon = aim.Weapon;
        int lockedId = aim.Assist.TargetId;
        Target? locked = null;

        DrawBarrelLine(sb, cam, weapon, aim, width, s);

        foreach (Target target in aim.Scanner.Targets)
        {
            if (target.Id == lockedId)
            {
                locked = target;
                continue;
            }
            DrawContact(sb, cam, target, screen, mouse, width, s, isLocked: false, now);
        }
        if (locked is not null)
        {
            DrawContact(sb, cam, locked, screen, mouse, width, s, isLocked: true, now);
            DrawLockStatus(sb, cam, locked, aim, weapon, s);
        }
        if (aim.Guided)
        {
            DrawGuide(sb, cam, aim, weapon, screen, mouse, width, s);
            DrawArea(sb, cam, aim, width, s);
        }
        DrawReadiness(sb, weapon, mouse, s);
        DrawToast(sb, mouse, s, now);
    }

    /// <summary>
    /// Where to put the cursor for the guide target (the followed one, else the hostile submarine the barrel points
    /// nearest, else the target in focus), whatever the cursor is doing: the game turns the barrel toward the cursor's
    /// angle from the pivot, so any point on the solved launch ray asks for the same angle. On screen it sits on the
    /// lead; beyond it, on the same ray well inside the screen, with a chevron toward the far lead. Ink while the cursor is
    /// off the ray, with an arrow from the cursor to it; amber with the cursor on it; green once the barrel is on it too.
    /// </summary>
    private void DrawGuide(SpriteBatch sb, Camera cam, AimModule aim, WeaponSnapshot weapon, Rectangle screen, Vector2 mouse, float width, float s)
    {
        if (aim.GuideTarget is not { Solution.IsHit: true } target)
        {
            return;
        }
        const float Tolerance = MathF.PI / 360f; // half a degree: spread is part of the real shot
        var ray = new Vector2(MathF.Cos(target.Solution.Angle), -MathF.Sin(target.Solution.Angle));
        Vector2 lead = cam.WorldToScreen(target.AimMarkDisplay);
        if (GuideMarker(cam, weapon, target, screen, s, out bool projected) is not { } marker)
        {
            // The ray misses the screen: a chevron on the edge, toward the lead.
            Vector2 direction = Vector2.Normalize(lead - new Vector2(screen.Center.X, screen.Center.Y));
            var edgeView = new Tactical.Viewport(Vector2.Zero, 1f, new Vector2(screen.Center.X, screen.Center.Y), new Vector2(screen.Width, screen.Height) / 2f - new Vector2(40f * s), Tactical.ViewportShape.Rectangle);
            Draw.Chevron(sb, edgeView.EdgeToward(lead, 0f), direction, 12f * s, Theme.Lock, width * 1.4f);
            return;
        }

        Vector2 cursorWorld = cam.ScreenToWorld(mouse);
        float cursorAngle = MathF.Atan2(cursorWorld.Y - weapon.PivotDisplay.Y, cursorWorld.X - weapon.PivotDisplay.X);
        bool cursorOn = MathF.Abs(Angle.Delta(cursorAngle, target.Solution.Angle)) <= Tolerance;
        bool barrelOn = MathF.Abs(Angle.Delta(weapon.BarrelAngle, target.Solution.Angle)) <= Tolerance;
        Color color = target.Blocked ? Theme.Hostile : barrelOn ? Theme.Friendly : cursorOn ? Theme.Lock : Theme.Ink;

        float radius = 13f * s;
        if (weapon.Kind == WeaponKind.Handheld && !context.FireControl.Active)
        {
            // A firearm's sight: a small ring with four ticks closing on it and a centre dot, tight like the weapon.
            radius = 9f * s;
            for (int i = 0; i < 4; i++)
            {
                var axis = new Vector2(MathF.Cos(i * MathHelper.PiOver2 + MathHelper.PiOver4), MathF.Sin(i * MathHelper.PiOver2 + MathHelper.PiOver4));
                Draw.Line(sb, marker + axis * (radius + 6f * s), marker + axis * (radius - 1f * s), color, width * 1.3f);
            }
            Draw.Ring(sb, marker, 4f * s, color, width, 14);
            Draw.Dot(sb, marker, 2f * s, color);
        }
        else if (weapon.Kind == WeaponKind.Handheld)
        {
            // A handheld optic: a square sight with a centre cross and a range scale of ticks under it.
            float half = 11f * s;
            Draw.Brackets(sb, marker - new Vector2(half), marker + new Vector2(half), 5f * s, color, width * 1.3f);
            Draw.Line(sb, marker - new Vector2(5f * s, 0f), marker + new Vector2(5f * s, 0f), color, width);
            Draw.Line(sb, marker - new Vector2(0f, 5f * s), marker + new Vector2(0f, 5f * s), color, width);
            for (int i = -2; i <= 2; i++)
            {
                Vector2 tick = marker + new Vector2(i * 7f * s, half + 6f * s);
                Draw.Line(sb, tick, tick + new Vector2(0f, (i == 0 ? 6f : 3f) * s), color * 0.7f, width);
            }
        }
        else
        {
            // The marker: a broken ring with a centre dot, a ring of four arcs.
            for (int i = 0; i < 4; i++)
            {
                Draw.Arc(sb, marker, radius, i * MathHelper.PiOver2 + 0.25f, MathHelper.PiOver2 - 0.5f, color, width * 1.3f, 6);
            }
            Draw.Dot(sb, marker, 3f * s, color);
        }
        if (projected)
        {
            Draw.Chevron(sb, marker + ray * (radius + 10f * s), ray, 6f * s, color, width * 1.2f);
        }
        var (distance, distanceSize) = context.TextCache.Number(metres, (int)MathF.Round(target.Distance));
        Vector2 label = marker + new Vector2(radius + 6f * s, -radius);
        Draw.Text(sb, GUIStyle.SmallFont, distance, label, color, Vector2.Zero, distanceSize);
        if (target.Solution.FlightTime > 0f)
        {
            var (time, timeSize) = context.TextCache.Tenths(seconds, (int)MathF.Round(target.Solution.FlightTime * 10f));
            Draw.Text(sb, GUIStyle.SmallFont, time, label + new Vector2(0f, distanceSize.Y), Theme.Ink * 0.65f, Vector2.Zero, timeSize);
        }
        if (target.Blocked)
        {
            string word = target.OwnHull ? ownHullWord : blockedWord;
            Draw.Text(sb, GUIStyle.SmallFont, word, label + new Vector2(0f, distanceSize.Y * 2f), Theme.Hostile, Vector2.Zero, context.TextCache.Measure(word));
        }

        // Off the ray: an arrow from the cursor toward the marker.
        Vector2 correction = marker - mouse;
        float length = correction.Length();
        if (!cursorOn && length > 48f * s)
        {
            correction /= length;
            Vector2 from = mouse + correction * 22f * s, to = mouse + correction * MathF.Min(100f * s, length - radius - 6f * s);
            if (Vector2.DistanceSquared(from, to) > 16f * s * s)
            {
                Draw.Dashed(sb, from, to, color * 0.7f, width, 5f * s, 4f * s);
                Draw.Chevron(sb, to, correction, 6f * s, color * 0.85f, width);
            }
        }
    }

    /// <summary>
    /// The focus's blast (an explosive shell, a flak burst): a dashed ring of its real reach around where it goes off, the
    /// number of targets it takes when more than one, and a warning in red when it would reach the own submarine or crew.
    /// </summary>
    private void DrawArea(SpriteBatch sb, Camera cam, AimModule aim, float width, float s)
    {
        if (!aim.HasArea)
        {
            return;
        }
        Vector2 center = cam.WorldToScreen(aim.AreaImpact);
        float radius = Vector2.Distance(cam.WorldToScreen(aim.AreaImpact + new Vector2(aim.AreaRadius, 0f)), center);
        Color color = aim.AreaDanger ? Theme.Hostile : Theme.Lock;
        float circumference = MathHelper.TwoPi * radius;
        int segments = Math.Clamp((int)(circumference / (9f * s)), 12, 96);
        for (int i = 0; i < segments; i += 2)
        {
            float a0 = MathHelper.TwoPi * i / segments, a1 = MathHelper.TwoPi * (i + 1) / segments;
            Draw.Line(sb, center + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * radius, center + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * radius,
                color * 0.6f, width, shadow: false);
        }
        Vector2 top = center - new Vector2(0f, radius + 4f * s);
        int count = aim.AreaCount;
        if (count >= 2)
        {
            var (text, size) = context.TextCache.Number(timesFormat, count);
            Draw.Text(sb, GUIStyle.SmallFont, text, top, color, new Vector2(0.5f, 1f), size);
            top.Y -= size.Y;
        }
        if (aim.AreaDanger)
        {
            Draw.Text(sb, GUIStyle.SmallFont, dangerWord, top, Theme.Hostile, new Vector2(0.5f, 1f), context.TextCache.Measure(dangerWord));
        }
    }

    /// <summary>
    /// Where the guide marker for <paramref name="target"/> sits on screen: on its lead when that is inside the screen
    /// (80 px in), else on the launch ray from the pivot, 82 % of the way across the screen (any point on the ray asks the
    /// barrel for the same angle). Null when the ray misses the screen. Shared with the aimlock, which takes a target whose
    /// marker the cursor is on.
    /// </summary>
    internal static Vector2? GuideMarker(Camera cam, WeaponSnapshot weapon, Target target, Rectangle screen, float s, out bool projected)
    {
        float inset = 80f * s;
        var safe = new Rectangle(screen.X + (int)inset, screen.Y + (int)inset, screen.Width - 2 * (int)inset, screen.Height - 2 * (int)inset);
        Vector2 lead = cam.WorldToScreen(target.AimMarkDisplay);
        projected = !safe.Contains(lead.ToPoint());
        if (!projected)
        {
            return lead;
        }
        Vector2 a = cam.WorldToScreen(weapon.PivotDisplay), b = lead;
        var view = new Tactical.Viewport(Vector2.Zero, 1f, safe.Center.ToVector2(), new Vector2(safe.Width, safe.Height) / 2f, Tactical.ViewportShape.Rectangle);
        return view.ClipSegment(ref a, ref b) ? Vector2.Lerp(a, b, 0.82f) : null;
    }

    private void DrawContact(SpriteBatch sb, Camera cam, Target target, Rectangle screen, Vector2 mouse, float width, float s, bool isLocked, double now)
    {
        Vector2 a = cam.WorldToScreen(target.BoundsMin), b = cam.WorldToScreen(target.BoundsMax);
        Vector2 min = Vector2.Min(a, b), max = Vector2.Max(a, b);
        Vector2 center = (min + max) / 2f;
        float minimum = 22f * s;
        Vector2 half = Vector2.Max((max - min) / 2f + new Vector2(6f * s), new Vector2(minimum / 2f));

        if (!screen.Contains(center.ToPoint()))
        {
            DrawEdgeChevron(sb, screen, center, target, width, s, isLocked);
            return;
        }

        float fade = target.Shootable ? 0.8f : 0.38f;
        Color color = isLocked ? Theme.Lock : Theme.Hostile * fade;
        float hit = 1f - (float)((now - target.HitAt) / HitFlashSeconds);
        if (hit > 0f)
        {
            // A hit: the brackets flash to ink and snap in, fading back (the killing shot included: the lock has just
            // ended, so the flash shows on the plain brackets).
            color = Color.Lerp(color, Theme.Ink, hit);
            half *= 1f - 0.12f * hit;
        }
        if (isLocked)
        {
            float t = (float)((now - acquiredAt) / AcquireAnimationSeconds);
            half *= 1f + 0.8f * (1f - Draw.EaseOut(t));
        }
        float corner = Math.Clamp(MathF.Min(half.X, half.Y) * 0.45f, 6f * s, 22f * s);
        Draw.Brackets(sb, center - half, center + half, corner, color, isLocked ? width * 1.25f : width);
        if (target.InArea && !isLocked)
        {
            // Taken by the focus's blast too.
            Draw.Ring(sb, center, MathF.Max(MathF.Min(half.X, half.Y) * 0.55f, 5f * s), Theme.Lock * 0.75f, width, 16);
        }

        if (!target.Solution.IsHit)
        {
            return;
        }
        if (target.Submarine is { HullVertices: { Count: >= 3 } hull } sub)
        {
            DrawPredictedHull(sb, cam, sub, hull, target, (isLocked ? Theme.Lock : Theme.Hostile) * 0.5f, width, s);
        }
        Vector2 pipper = cam.WorldToScreen(target.AimMarkDisplay);
        Vector2 aimPoint = cam.WorldToScreen(new Vector2(target.Position.X * 100f, target.Position.Y * 100f));
        if (target.WeakLimb >= 0)
        {
            // The lead aims at a point on the body: the head gets a diamond, elsewhere a ring. Locked, the chance a round
            // aimed there strikes the body with this weapon's spread at this distance (red below even odds).
            Color partColor = isLocked ? Theme.Lock : Theme.Ink;
            if (target.WeakIsHead)
            {
                Draw.Diamond(sb, aimPoint, 5f * s, partColor, width);
                Draw.Dot(sb, aimPoint, 2f * s, partColor);
            }
            else
            {
                Draw.Ring(sb, aimPoint, 3.5f * s, partColor, width, 12);
            }
            if (isLocked && target.HitChance > 0f)
            {
                var (chance, chanceSize) = context.TextCache.Number("{0}%", (int)MathF.Round(target.HitChance * 100f));
                Draw.Text(sb, GUIStyle.SmallFont, chance, aimPoint + new Vector2(7f * s, -6f * s),
                    (target.HitChance < 0.5f ? Theme.Hostile : partColor) * 0.85f, new Vector2(0f, 1f), chanceSize);
            }
        }
        bool hovered = isLocked || Vector2.Distance(mouse, pipper) < HoverRadius * s || Vector2.Distance(mouse, center) < HoverRadius * s;
        Color ink = (isLocked ? Theme.Lock : Theme.Ink) * (target.Blocked ? 0.35f : hovered ? 0.95f : 0.7f);
        if (Vector2.Distance(aimPoint, pipper) > 10f * s)
        {
            Draw.Dashed(sb, aimPoint, pipper, ink * 0.5f, MathF.Max(1f, width * 0.75f), 4f * s, 4f * s);
        }
        float radius = 7f * s;
        if (target.Blocked)
        {
            Vector2 d = new(radius * 0.7f);
            Draw.Line(sb, pipper - d, pipper + d, Theme.Hostile * 0.6f, width);
            Draw.Line(sb, pipper + new Vector2(d.X, -d.Y), pipper + new Vector2(-d.X, d.Y), Theme.Hostile * 0.6f, width);
            return;
        }
        Draw.Ring(sb, pipper, radius, ink, width, 20);
        if (isLocked)
        {
            float pulse = (float)((now - acquiredAt) / PulseSeconds);
            if (pulse < 1f)
            {
                Draw.Ring(sb, pipper, radius * (1f + 2.2f * Draw.EaseOut(pulse)), Theme.Lock * (1f - pulse), width, 32);
            }
        }
        if (hovered && !isLocked)
        {
            var (text, size) = context.TextCache.Number(metres, (int)MathF.Round(target.Distance));
            Draw.Text(sb, GUIStyle.SmallFont, text, pipper + new Vector2(radius + 4f * s, 0f), Theme.Ink * 0.75f, new Vector2(0f, 0.5f), size);
        }
    }

    /// <summary>
    /// A submarine target's ghost: its hull, dashed, where it will be when a shot reaches it. For the guide's submarine
    /// with the barrel's shot passing near or on it, where it will be when <em>this</em> shot gets there (from the
    /// barrel's predicted flight against the moving hull): green when it strikes the centre band, amber on the hull, faint
    /// ink for a near miss, with a thin track from the hull to its ghost and the time. Otherwise, where it will be for a
    /// shot along the guide (the solver's meeting point), faint in the contact's colour.
    /// </summary>
    private void DrawPredictedHull(SpriteBatch sb, Camera cam, Submarine sub, List<Vector2> hull, Target target, Color color, float width, float s)
    {
        FireControlPicture fire = context.FireControl;
        Vector2 shift;
        bool barrel = fire.Active && fire.GhostSub == sub && fire.GhostHit != GhostState.None;
        if (barrel)
        {
            shift = fire.GhostShift;
            color = fire.GhostHit switch
            {
                GhostState.Central => Theme.Friendly * 0.75f,
                GhostState.Hull => Theme.Lock * 0.7f,
                _ => Theme.Ink * 0.4f,
            };
        }
        else
        {
            shift = new Vector2(target.Solution.Impact.X - target.Position.X, target.Solution.Impact.Y - target.Position.Y) * 100f;
        }
        if (shift.LengthSquared() < 50f * 50f)
        {
            return; // under half a metre: the outline would sit on the hull itself
        }
        Vector2 origin = sub.WorldPosition + shift;
        Vector2 previous = cam.WorldToScreen(origin + hull[^1] * 100f);
        float lineWidth = MathF.Max(1f, width * 0.85f);
        for (int i = 0; i < hull.Count; i++)
        {
            Vector2 next = cam.WorldToScreen(origin + hull[i] * 100f);
            Draw.Dashed(sb, previous, next, color, lineWidth, 6f * s, 5f * s);
            previous = next;
        }
        if (!barrel)
        {
            return;
        }
        Vector2 now = cam.WorldToScreen(sub.WorldPosition), then = cam.WorldToScreen(origin);
        Draw.Dashed(sb, now, then, color * 0.6f, MathF.Max(1f, width * 0.7f), 2f * s, 5f * s);
        var (time, timeSize) = context.TextCache.Tenths(seconds, (int)MathF.Round(fire.GhostTime * 10f));
        Draw.Text(sb, GUIStyle.SmallFont, time, then + new Vector2(0f, 10f * s), color, new Vector2(0.5f, 0f), timeSize);
    }

    private void DrawLockStatus(SpriteBatch sb, Camera cam, Target target, AimModule aim, WeaponSnapshot weapon, float s)
    {
        Vector2 anchor;
        if (target.Solution.IsHit)
        {
            anchor = cam.WorldToScreen(target.AimMarkDisplay);

            // Will the round leave the barrel on the lead? Angular error times range, against the target's size.
            float miss = MathF.Abs(Angle.Delta(weapon.BarrelAngle, target.Solution.Angle)) * target.Distance;
            if (!target.Blocked && miss < target.HitRadius * 0.8f && weapon.Readiness == WeaponReadiness.Ready)
            {
                Draw.Dot(sb, anchor, 5f * s, Theme.Lock);
            }
        }
        else
        {
            anchor = cam.WorldToScreen(new Vector2(target.Position.X * 100f, target.Position.Y * 100f));
        }

        string word = aim.Assist.Phase == AssistPhase.Following ? lockWord : holdWord;
        string? reason = target.Blocked ? (target.OwnHull ? ownHullWord : blockedWord) : target.Solution.Status switch
        {
            AimStatus.OutOfRange => rangeWord,
            AimStatus.OutsideArc => arcWord,
            AimStatus.TooClose => closeWord,
            AimStatus.Outrun => outrunWord,
            AimStatus.NoConvergence => unpredictableWord,
            _ => null,
        };
        Vector2 position = anchor + new Vector2(14f * s, 12f * s);
        Vector2 wordSize = context.TextCache.Measure(word);
        Draw.Text(sb, GUIStyle.SmallFont, word, position, Theme.Lock, Vector2.Zero, wordSize);
        position.X += wordSize.X + 8f * s;
        var (distance, distanceSize) = context.TextCache.Number(metres, (int)MathF.Round(target.Distance));
        Draw.Text(sb, GUIStyle.SmallFont, distance, position, Theme.Ink * 0.85f, Vector2.Zero, distanceSize);
        position.X += distanceSize.X + 8f * s;
        if (target.Solution.IsHit && target.Solution.FlightTime > 0f)
        {
            var (time, timeSize) = context.TextCache.Tenths(seconds, (int)MathF.Round(target.Solution.FlightTime * 10f));
            Draw.Text(sb, GUIStyle.SmallFont, time, position, Theme.Ink * 0.6f, Vector2.Zero, timeSize);
        }
        if (reason is not null)
        {
            Draw.Text(sb, GUIStyle.SmallFont, reason, anchor + new Vector2(14f * s, 12f * s + wordSize.Y), Theme.Hostile * 0.85f, Vector2.Zero, context.TextCache.Measure(reason));
        }
    }

    /// <summary>
    /// The round's flight if fired now, on screen: at a turret the same physics as the solver (curved by sinking, drag
    /// and the carrier's motion), dashed up to what it meets: green on an enemy (hull or creature), red on anyone else
    /// alive, ink otherwise (terrain, a friendly hull, a body). A predicted handheld weapon draws it in dots; any other
    /// handheld its line of fire up to what it meets (<see cref="DrawHandShot"/>).
    /// </summary>
    private void DrawBarrelLine(SpriteBatch sb, Camera cam, WeaponSnapshot weapon, AimModule aim, float width, float s)
    {
        if (!context.Settings.Current.Aim.ShowTrajectory || !weapon.ShotKnown)
        {
            return;
        }
        FireControlPicture fire = context.FireControl;
        if (fire.Active && fire.PathCount >= 2)
        {
            Color color = PathColor(fire.End);
            float lineWidth = MathF.Max(1f, width * 0.9f);
            // The path is rebuilt 20 times a second; each frame it is turned by the barrel's motion since and moved with
            // the pivot, so it follows the barrel at the frame rate instead of stepping.
            float turn = Angle.Delta(fire.PathAngle, weapon.BarrelAngle);
            float cos = MathF.Cos(turn), sin = MathF.Sin(turn);
            Vector2 pivotNow = weapon.PivotDisplay;
            Vector2 Follow(Vector2 point)
            {
                Vector2 r = point - fire.PathPivot;
                return pivotNow + new Vector2(r.X * cos - r.Y * sin, r.X * sin + r.Y * cos);
            }
            float phase = 0f;
            Vector2 previous = cam.WorldToScreen(Follow(fire.Path[0]));
            for (int i = 1; i < fire.PathCount; i++)
            {
                Vector2 next = cam.WorldToScreen(Follow(fire.Path[i]));
                float harmless = i > fire.ReachIndex ? 0.4f : 1f; // past deactivation the round flies on, harmless
                if (fire.Handheld)
                {
                    Draw.Dashed(sb, previous, next, color * (0.7f * harmless), lineWidth * 1.6f, 1.5f * s, 7f * s, phase); // dots
                }
                else
                {
                    Draw.Dashed(sb, previous, next, color * (0.55f * harmless), lineWidth, 7f * s, 6f * s, phase);
                }
                phase += Vector2.Distance(previous, next);
                previous = next;
            }
            if (fire.BlastRadius > 0f && fire.End != PathEnd.Horizon)
            {
                // The round's blast where this shot ends: red when it would reach the own submarine or crew.
                Vector2 edge = cam.WorldToScreen(Follow(fire.Path[fire.PathCount - 1]) + new Vector2(fire.BlastRadius, 0f));
                Draw.Ring(sb, previous, MathF.Max(Vector2.Distance(edge, previous), 4f * s), (fire.PathDanger ? Theme.Hostile : color) * 0.45f, width, 32);
            }
            if (fire.End != PathEnd.Horizon)
            {
                float arm = 5f * s;
                Draw.Line(sb, previous - new Vector2(arm), previous + new Vector2(arm), color * 0.9f, width * 1.3f);
                Draw.Line(sb, previous + new Vector2(-arm, arm), previous + new Vector2(arm, -arm), color * 0.9f, width * 1.3f);
            }
            if (fire.End == PathEnd.OwnSubmarine)
            {
                // The barrel points into the own hull: say so where the shot would strike, pulsing.
                float pulse = 0.65f + 0.35f * MathF.Sin((float)Timing.TotalTime * 8f);
                Vector2 size = context.TextCache.Measure(ownHullWord);
                Draw.Warning(sb, previous - new Vector2(size.X / 2f + 10f * s, 12f * s - size.Y / 2f), 6f * s, Theme.Hostile * pulse, width);
                Draw.Text(sb, GUIStyle.SmallFont, ownHullWord, previous - new Vector2(0f, 12f * s), Theme.Hostile * pulse, new Vector2(0.5f, 1f), size);
            }
            if (fire.ReachIndex < fire.PathCount - 1)
            {
                // Where the round stops dealing damage.
                Draw.Ring(sb, cam.WorldToScreen(Follow(fire.Path[fire.ReachIndex])), 4f * s, color * 0.7f, width, 12);
            }
            return;
        }
        if (aim.Hand.Valid)
        {
            DrawHandShot(sb, cam, aim.Hand, aim.Assist.Phase == AssistPhase.Following, width, s);
            return;
        }
        if (!context.Settings.Current.Aim.HandLine)
        {
            return; // without smart vision a plain handheld weapon shows no line unless asked for (its laser is the visor's)
        }
        float length = BarrelLineMetres;
        if (aim.Scanner.TryGet(aim.Assist.TargetId, out Target locked) && locked.Solution.IsHit)
        {
            length = MathF.Min(length, locked.Distance * 1.1f);
        }
        float angle = weapon.BarrelAngle;
        System.Numerics.Vector2 muzzle = weapon.Launcher.MuzzleAt(angle);
        Vector2 start = cam.WorldToScreen(new Vector2(muzzle.X * 100f, muzzle.Y * 100f));
        Vector2 end = cam.WorldToScreen(new Vector2(muzzle.X * 100f, muzzle.Y * 100f) + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * length * 100f);
        Draw.Dashed(sb, start, end, Theme.Ink * 0.22f, MathF.Max(1f, width * 0.75f), 10f * s, 8f * s);
    }

    /// <summary>What a shot ends on, as a colour: green on an enemy, red on anyone else alive, ink otherwise.</summary>
    private static Color PathColor(PathEnd end) => end switch
    {
        PathEnd.HostileSubmarine or PathEnd.HostileCharacter => Theme.Friendly,
        PathEnd.Character or PathEnd.OwnSubmarine => Theme.Hostile,
        _ => Theme.Ink,
    };

    /// <summary>
    /// A handheld weapon's line of fire up to what the shot meets first (<see cref="HandShot"/>), drawn as the smart vision's
    /// infrared aiming laser (it only exists while the vision is on): a bright blue-green beam with a soft glow from the
    /// muzzle to where the shot lands, and the laser's spot there; gold while the aimlock follows a target
    /// (<paramref name="locked"/>). On an enemy the beam is at full strength and the spot ringed; on
    /// someone on the own side or a neutral the beam turns red (hold fire); short of them (a wall, terrain, a body) it is
    /// dimmer and the spot crossed; with nothing met in range it fades out. A falling round's curve is a line of laser dots.
    /// A round's blast shows as a ring where it lands, red when it would reach the player.
    /// </summary>
    private static void DrawHandShot(SpriteBatch sb, Camera cam, HandShot shot, bool locked, float width, float s)
    {
        bool enemy = shot.End is PathEnd.HostileCharacter or PathEnd.HostileSubmarine;
        bool friend = shot.End is PathEnd.Character or PathEnd.OwnSubmarine;
        Color color = friend ? Theme.Hostile : locked ? Theme.LaserLocked : Theme.Laser;
        float strength = enemy || friend ? 1f : shot.End == PathEnd.Horizon ? 0.4f : 0.7f;
        float core = MathF.Max(1f, width * 0.8f);
        float phase = 0f;
        Vector2 previous = cam.WorldToScreen(shot.Points[0]);
        for (int i = 1; i < shot.Count; i++)
        {
            Vector2 next = cam.WorldToScreen(shot.Points[i]);
            if (shot.Curved)
            {
                Draw.Dashed(sb, previous, next, color * (0.9f * strength), core * 1.8f, 1.5f * s, 6f * s, phase); // dots
            }
            else
            {
                // Out of range the beam thins to nothing toward its end.
                float fade = shot.End == PathEnd.Horizon ? 1f - (float)i / shot.Count : 1f;
                Draw.Line(sb, previous, next, color * (0.16f * strength * fade), core * 4.5f, shadow: false);
                Draw.Line(sb, previous, next, color * (0.95f * strength * fade), core, shadow: false);
            }
            phase += Vector2.Distance(previous, next);
            previous = next;
        }
        if (shot.End == PathEnd.Horizon)
        {
            return;
        }
        // The laser's spot where the shot lands.
        Draw.Dot(sb, previous, 5f * s, color * (0.25f * strength), shadow: false);
        Draw.Dot(sb, previous, 2f * s, color * strength, shadow: false);
        if (enemy || friend)
        {
            Draw.Ring(sb, previous, 7f * s, color * 0.9f, width * 1.2f, 16);
        }
        else
        {
            float arm = 4f * s;
            Draw.Line(sb, previous - new Vector2(arm), previous + new Vector2(arm), color * 0.6f, width, shadow: false);
            Draw.Line(sb, previous + new Vector2(-arm, arm), previous + new Vector2(arm, -arm), color * 0.6f, width, shadow: false);
        }
        if (shot.BlastRadius > 0f)
        {
            Vector2 edge = cam.WorldToScreen(shot.Points[shot.Count - 1] + new Vector2(shot.BlastRadius, 0f));
            Draw.Ring(sb, previous, MathF.Max(Vector2.Distance(edge, previous), 4f * s), (shot.Danger ? Theme.Hostile : color) * 0.45f, width, 32);
        }
    }

    private void DrawEdgeChevron(SpriteBatch sb, Rectangle screen, Vector2 point, Target target, float width, float s, bool isLocked)
    {
        if (!ScreenEdge.Toward(point, 30f * s, out Vector2 tip, out Vector2 direction))
        {
            return;
        }
        Color color = isLocked ? Theme.Lock : Theme.Hostile * (target.Shootable ? 0.85f : 0.45f);
        Draw.Chevron(sb, tip, direction, 11f * s, color, width * 1.2f);
        if (isLocked)
        {
            var (text, size) = context.TextCache.Number(metres, (int)MathF.Round(target.Distance));
            Draw.Text(sb, GUIStyle.SmallFont, text, tip - direction * (20f * s), Theme.Lock, new Vector2(0.5f), size);
        }
    }

    private void DrawReadiness(SpriteBatch sb, WeaponSnapshot weapon, Vector2 mouse, float s)
    {
        string? text = weapon.Readiness switch
        {
            WeaponReadiness.Reloading => reloadWord,
            WeaponReadiness.NoAmmo => ammoWord,
            WeaponReadiness.NoPower => powerWord,
            _ => null,
        };
        if (text is null)
        {
            return;
        }
        Color color = weapon.Readiness == WeaponReadiness.Reloading ? Theme.Ink * 0.7f : Theme.Hostile * 0.9f;
        Draw.Text(sb, GUIStyle.SmallFont, text, mouse + new Vector2(18f * s, 18f * s), color, Vector2.Zero, context.TextCache.Measure(text));
    }

    private void DrawToast(SpriteBatch sb, Vector2 mouse, float s, double now)
    {
        float age = (float)(now - eventAt);
        if (age > ToastSeconds || lastEvent is not (AssistEvent.Released or AssistEvent.Lost))
        {
            return;
        }
        string text = lastEvent == AssistEvent.Lost ? lostWord : releasedWord;
        float alpha = 1f - Draw.EaseOut(age / ToastSeconds);
        Draw.Text(sb, GUIStyle.SmallFont, text, mouse + new Vector2(18f * s, -18f * s), Theme.Ink * alpha, new Vector2(0f, 1f), context.TextCache.Measure(text));
    }

    private void RefreshTexts()
    {
        int version = Texts.Localizer.Version;
        if (version == textVersion)
        {
            return;
        }
        textVersion = version;
        lockWord = Texts.Get("aim.lock.tracking");
        holdWord = Texts.Get("aim.lock.holding");
        nothingWord = Texts.Get("aim.lock.nothing");
        lostWord = Texts.Get("aim.lock.lost");
        releasedWord = Texts.Get("aim.lock.released");
        onWord = Texts.Get("aim.lockstate.on");
        offWord = Texts.Get("aim.lockstate.off");
        disabledWord = Texts.Get("aim.lockstate.disabled");
        metres = Texts.Get("unit.meters");
        seconds = Texts.Get("unit.seconds");
        blockedWord = Texts.Get("aim.status.blocked");
        ownHullWord = Texts.Get("aim.status.ownHull");
        dangerWord = Texts.Get("aim.danger");
        rangeWord = Texts.Get("aim.status.outofrange");
        arcWord = Texts.Get("aim.status.outsidearc");
        closeWord = Texts.Get("aim.status.tooclose");
        outrunWord = Texts.Get("aim.status.outrun");
        unpredictableWord = Texts.Get("aim.status.unsupported");
        reloadWord = Texts.Get("aim.reloading");
        ammoWord = Texts.Get("aim.noammo");
        powerWord = Texts.Get("aim.nopower");
    }
}
