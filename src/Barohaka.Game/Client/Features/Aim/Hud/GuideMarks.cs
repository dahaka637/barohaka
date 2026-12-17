using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Core.Aim;
using Barohaka.Core.Geometry;
using Barohaka.Core.Mathematics;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Client.Features.Aim.Hud;

/// <summary>
/// Where to put the cursor for the guide's target, whatever the cursor is doing: the game turns the barrel toward the
/// cursor's angle from the pivot, so any point on the solved launch line asks for the same angle. On screen the marker
/// sits on the lead; beyond it, on the same line inside the screen (<see cref="AimSelection.Place"/>, the rule the lock
/// measures by), with a chevron toward the far lead. Ink while the cursor is off the line, with an arrow to it; amber
/// with the cursor on it; green once the barrel is on it too. Its distance and flight time stay by it (a reserve).
/// And the focus's blast: a dashed ring of its reach, how many it takes, a warning when it reaches the own side.
/// </summary>
internal sealed class GuideMarks(AimWords words)
{
    private const float Tolerance = MathF.PI / 360f; // half a degree: spread is part of the real shot

    private bool shown, readoutShown;
    private Vector2 marker, readout;
    private bool projected;

    public void Plan(AimFrame aim, HudFrame hud)
    {
        shown = readoutShown = false;
        PlanArea(aim, hud);
        if (!aim.Guided || !aim.TryGet(aim.GuideId, out ContactMark target) || !target.Solution.IsHit
            || AimSelection.Place(hud.Camera, target.Mark, target.Origin, hud.Scale, out projected) is not { } at)
        {
            return;
        }
        shown = true;
        marker = at;
        if (target.Id == aim.LockedId)
        {
            return; // followed: the lock's readout says it all, and two readouts by one point would cover each other
        }
        readoutShown = true;
        float s = hud.Scale;
        var (_, distance) = hud.Texts.Number(words.Metres, (int)MathF.Round(target.Distance));
        readout = distance;
        if (target.Solution.FlightTime > 0f)
        {
            var (_, time) = hud.Texts.Tenths(words.Seconds, (int)MathF.Round(target.Solution.FlightTime * 10f));
            readout = new Vector2(MathF.Max(readout.X, time.X), readout.Y + time.Y);
        }
        if (target.Blocked && words.Reason(true, target.BlockedBy, aim.Kind == WeaponKind.Handheld, target.Solution.Status) is { } reason)
        {
            Vector2 size = hud.Texts.Measure(reason);
            readout = new Vector2(MathF.Max(readout.X, size.X), distance.Y * 2f + size.Y);
        }
        Vector2 label = Label(s);
        hud.Layout.Reserve(new NumVector2(label.X, label.Y), new NumVector2(label.X + readout.X, label.Y + readout.Y));
    }

    private Vector2 Label(float s) => marker + new Vector2(13f * s + 6f * s, -13f * s);

    public void Draw(SpriteBatch sb, AimFrame aim, HudFrame hud)
    {
        if (!aim.Guided)
        {
            return;
        }
        DrawArea(sb, aim, hud);
        if (!aim.TryGet(aim.GuideId, out ContactMark target) || !target.Solution.IsHit)
        {
            return;
        }
        Pen pen = hud.Pen;
        float s = hud.Scale, width = MathF.Max(1f, Theme.Stroke * s);
        var ray = new Vector2(MathF.Cos(target.Solution.Angle), -MathF.Sin(target.Solution.Angle));
        if (!shown)
        {
            // The line misses the screen: a chevron on the edge, toward the lead.
            Vector2 lead = hud.Camera.WorldToScreen(target.Mark);
            if (ScreenEdge.Toward(new NumVector2(lead.X, lead.Y), new NumVector2(hud.Screen.Width, hud.Screen.Height), 40f * s, out NumVector2 tip, out NumVector2 d))
            {
                pen.Chevron(sb, new Vector2(tip.X, tip.Y), new Vector2(d.X, d.Y), 12f * s, Theme.Lock, width * 1.4f);
            }
            return;
        }
        Vector2 mouse = PlayerInput.MousePosition;
        Vector2 cursor = hud.Camera.ScreenToWorld(mouse);
        float cursorAngle = MathF.Atan2(cursor.Y - target.Origin.Y, cursor.X - target.Origin.X);
        bool cursorOn = MathF.Abs(Angle.Delta(cursorAngle, target.Solution.Angle)) <= Tolerance;
        bool barrelOn = MathF.Abs(Angle.Delta(aim.BarrelAngle, target.Solution.Angle)) <= Tolerance;
        Color color = target.Blocked ? Theme.Hostile : barrelOn ? Theme.Friendly : cursorOn ? Theme.Lock : Theme.Ink;
        float radius = 13f * s;
        if (aim.Kind == WeaponKind.Handheld)
        {
            // A handheld optic: a square sight with a centre cross and a range scale of ticks under it.
            float half = 11f * s;
            pen.Brackets(sb, marker - new Vector2(half), marker + new Vector2(half), 5f * s, color, width * 1.3f);
            pen.Line(sb, marker - new Vector2(5f * s, 0f), marker + new Vector2(5f * s, 0f), color, width);
            pen.Line(sb, marker - new Vector2(0f, 5f * s), marker + new Vector2(0f, 5f * s), color, width);
            for (int i = -2; i <= 2; i++)
            {
                Vector2 tick = marker + new Vector2(i * 7f * s, half + 6f * s);
                pen.Line(sb, tick, tick + new Vector2(0f, (i == 0 ? 6f : 3f) * s), color * 0.7f, width);
            }
        }
        else
        {
            for (int i = 0; i < 4; i++)
            {
                pen.Arc(sb, marker, radius, i * MathHelper.PiOver2 + 0.25f, MathHelper.PiOver2 - 0.5f, color, width * 1.3f, 6);
            }
            pen.Dot(sb, marker, 3f * s, color);
        }
        if (projected)
        {
            pen.Chevron(sb, marker + ray * (radius + 10f * s), ray, 6f * s, color, width * 1.2f);
        }
        if (readoutShown)
        {
            Readout(sb, aim, hud, target, color);
        }
        // Off the line: an arrow from the cursor toward the marker.
        Vector2 correction = marker - mouse;
        float length = correction.Length();
        if (!cursorOn && length > 48f * s)
        {
            correction /= length;
            Vector2 from = mouse + correction * 22f * s, to = mouse + correction * MathF.Min(100f * s, length - radius - 6f * s);
            if (Vector2.DistanceSquared(from, to) > 16f * s * s)
            {
                pen.Dashed(sb, from, to, color * 0.7f, width, 5f * s, 4f * s);
                pen.Chevron(sb, to, correction, 6f * s, color * 0.85f, width);
            }
        }
    }

    private void Readout(SpriteBatch sb, AimFrame aim, HudFrame hud, in ContactMark target, Color color)
    {
        Vector2 label = Label(hud.Scale);
        var (distance, distanceSize) = hud.Texts.Number(words.Metres, (int)MathF.Round(target.Distance));
        hud.Pen.Text(sb, GUIStyle.SmallFont, distance, label, color, Vector2.Zero, distanceSize);
        if (target.Solution.FlightTime > 0f)
        {
            var (time, timeSize) = hud.Texts.Tenths(words.Seconds, (int)MathF.Round(target.Solution.FlightTime * 10f));
            hud.Pen.Text(sb, GUIStyle.SmallFont, time, label + new Vector2(0f, distanceSize.Y), Theme.Ink * 0.65f, Vector2.Zero, timeSize);
        }
        if (target.Blocked && words.Reason(true, target.BlockedBy, aim.Kind == WeaponKind.Handheld, target.Solution.Status) is { } reason)
        {
            hud.Pen.Text(sb, GUIStyle.SmallFont, reason, label + new Vector2(0f, distanceSize.Y * 2f), Theme.Hostile, Vector2.Zero, hud.Texts.Measure(reason));
        }
    }

    /// <summary>The focus's blast (an explosive shell, a flak burst) around where it goes off.</summary>
    private void DrawArea(SpriteBatch sb, AimFrame aim, HudFrame hud)
    {
        if (!aim.HasArea)
        {
            return;
        }
        float s = hud.Scale, width = MathF.Max(1f, Theme.Stroke * s);
        Vector2 center = hud.Camera.WorldToScreen(aim.AreaImpact);
        float radius = Vector2.Distance(hud.Camera.WorldToScreen(aim.AreaImpact + new Vector2(aim.AreaRadius, 0f)), center);
        Color color = aim.AreaDanger ? Theme.Hostile : Theme.Lock;
        int segments = Math.Clamp((int)(MathHelper.TwoPi * radius / (9f * s)), 12, 96);
        for (int i = 0; i < segments; i += 2)
        {
            float a0 = MathHelper.TwoPi * i / segments, a1 = MathHelper.TwoPi * (i + 1) / segments;
            hud.Pen.Line(sb, center + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * radius, center + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * radius,
                color * 0.6f, width, shadow: false);
        }
        if (aim.AreaCount >= 2 && AimLabels.Where(hud, AimLabels.AreaCount, 0, out Vector2 countAt))
        {
            var (text, size) = hud.Texts.Number("×{0}", aim.AreaCount);
            hud.Pen.Text(sb, GUIStyle.SmallFont, text, countAt, color, Vector2.Zero, size);
        }
        if (aim.AreaDanger && AimLabels.Where(hud, AimLabels.Danger, 0, out Vector2 dangerAt))
        {
            hud.Pen.Text(sb, GUIStyle.SmallFont, words.Danger, dangerAt, Theme.Hostile, Vector2.Zero, hud.Texts.Measure(words.Danger));
        }
    }

    /// <summary>The area's words over its ring, as labels: how many it takes, and the warning when it reaches the own side.</summary>
    private void PlanArea(AimFrame aim, HudFrame hud)
    {
        if (!aim.Guided || !aim.HasArea)
        {
            return;
        }
        float s = hud.Scale;
        Vector2 center = hud.Camera.WorldToScreen(aim.AreaImpact);
        float radius = Vector2.Distance(hud.Camera.WorldToScreen(aim.AreaImpact + new Vector2(aim.AreaRadius, 0f)), center);
        Vector2 top = center - new Vector2(0f, radius);
        if (aim.AreaDanger)
        {
            Vector2 size = hud.Texts.Measure(words.Danger);
            AimLabels.Ask(hud, AimLabels.Danger, 0, top, size, 4f * s, below: false);
            top.Y -= size.Y;
        }
        if (aim.AreaCount >= 2)
        {
            AimLabels.Ask(hud, AimLabels.AreaCount, 0, top, hud.Texts.Number("×{0}", aim.AreaCount).Size, 4f * s, below: false);
        }
    }
}
