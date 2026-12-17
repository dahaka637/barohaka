using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Core.Aim;
using Barohaka.Core.Geometry;
using Barohaka.Core.Layout;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Client.Features.Aim.Hud;

/// <summary>
/// The contacts (docs/04-visual-language.md §3): corner brackets, dimmer when no shot reaches; a ring at each lead joined
/// to the aim point by a faint dashed leader; the point on the body (a diamond on the head); a chevron at the edge for
/// those off screen, joined with how many where they would cover one another; the followed one in amber, snapping in as
/// it is taken; a flash when a target loses vitality; the hull's ghost where a submarine will be. Quiet by default; the distance of a contact near the cursor as a label.
/// </summary>
internal sealed class ContactMarks(AimWords words)
{
    private const float AcquireSeconds = 0.2f, PulseSeconds = 0.35f, HitFlashSeconds = 0.25f, HoverRadius = 90f;

    private readonly EdgeArrows arrows = new();
    private readonly List<(int Id, Vector2 Tip, Vector2 Toward)> edges = [];
    private readonly Dictionary<int, int> edgeOf = [];

    /// <summary>
    /// Asks for the contacts' texts as labels: the distance of one near the cursor; for the followed one, its hit chance,
    /// its distance at the screen's edge and the time on its hull's ghost.
    /// </summary>
    public void Plan(AimFrame aim, HudFrame hud)
    {
        float s = hud.Scale;
        Vector2 mouse = PlayerInput.MousePosition;
        arrows.Clear();
        edges.Clear();
        edgeOf.Clear();
        foreach (ContactMark mark in aim.Marks)
        {
            bool locked = mark.Id == aim.LockedId;
            Vector2 center = hud.Camera.WorldToScreen((mark.Min + mark.Max) / 2f);
            if (!hud.Screen.Contains(center.ToPoint()))
            {
                if (!Edge(hud, center, out Vector2 tip, out Vector2 toward))
                {
                    continue;
                }
                if (locked)
                {
                    Vector2 size = hud.Texts.Number(words.Metres, (int)MathF.Round(mark.Distance)).Size;
                    AimLabels.Ask(hud, AimLabels.EdgeDistance, mark.Id, tip - toward * (20f * s), size, -size.Y / 2f, below: false);
                }
                else if (mark.Hostile)
                {
                    // The other hostiles off screen (no red chevron points at an ally) join where their chevrons would cover one another, drawn as the nearest that a shot reaches.
                    edgeOf[mark.Id] = arrows.Add(mark.Id, new NumVector2(tip.X, tip.Y), 11f * s, (mark.Shootable ? 1000f : 0f) - mark.Distance);
                    edges.Add((mark.Id, tip, toward));
                }
                continue;
            }
            if (!mark.Solution.IsHit)
            {
                continue;
            }
            Vector2 pipper = hud.Camera.WorldToScreen(mark.Mark);
            if (!locked && !mark.Blocked && Hovered(hud, mark, pipper, mouse))
            {
                Vector2 size = hud.Texts.Number(words.Metres, (int)MathF.Round(mark.Distance)).Size;
                AimLabels.Ask(hud, AimLabels.Distance, mark.Id, pipper, size, 9f * s, below: false);
            }
            if (locked && mark.HasWeakPoint && mark.HitChance > 0f)
            {
                Vector2 size = hud.Texts.Number("{0}%", (int)MathF.Round(mark.HitChance * 100f)).Size;
                AimLabels.Ask(hud, AimLabels.Chance, mark.Id, hud.Camera.WorldToScreen(mark.Point), size, 6f * s, below: false);
            }
            if (Ghost(aim, mark, out Vector2 shift, out bool barrel) && barrel)
            {
                Vector2 size = hud.Texts.Tenths(words.Seconds, (int)MathF.Round(aim.Path.GhostTime * 10f)).Size;
                AimLabels.Ask(hud, AimLabels.GhostTime, mark.Id, hud.Camera.WorldToScreen(mark.Submarine!.WorldPosition + shift), size, 10f * s, below: true);
            }
        }
        arrows.Join();
        for (int i = 0; i < edges.Count; i++)
        {
            if (arrows.LeadOf(i) == i && arrows.Members(i) > 1)
            {
                Vector2 size = hud.Texts.Number("×{0}", arrows.Members(i)).Size;
                AimLabels.Ask(hud, AimLabels.EdgeCount, edges[i].Id, edges[i].Tip - edges[i].Toward * (20f * s), size, -size.Y / 2f, below: false);
            }
        }
    }

    /// <param name="brackets">The player's switch for the plain brackets (AimRules.ShowsBrackets).</param>
    public void Draw(SpriteBatch sb, AimFrame aim, HudFrame hud, bool brackets)
    {
        Vector2 mouse = PlayerInput.MousePosition;
        foreach (ContactMark mark in aim.Marks)
        {
            if (mark.Id != aim.LockedId)
            {
                DrawOne(sb, aim, hud, mark, mouse, locked: false, brackets);
            }
        }
        if (aim.TryGet(aim.LockedId, out ContactMark followed))
        {
            DrawOne(sb, aim, hud, followed, mouse, locked: true, brackets);
        }
    }

    private void DrawOne(SpriteBatch sb, AimFrame aim, HudFrame hud, in ContactMark mark, Vector2 mouse, bool locked, bool brackets)
    {
        Pen pen = hud.Pen;
        float s = hud.Scale, width = MathF.Max(1f, Theme.Stroke * s);
        Vector2 a = hud.Camera.WorldToScreen(mark.Min), b = hud.Camera.WorldToScreen(mark.Max);
        Vector2 min = Vector2.Min(a, b), max = Vector2.Max(a, b), center = (min + max) / 2f;
        Vector2 half = Vector2.Max((max - min) / 2f + new Vector2(6f * s), new Vector2(11f * s));
        if (!hud.Screen.Contains(center.ToPoint()))
        {
            EdgeChevron(sb, hud, mark, center, width, locked);
            return;
        }
        Color color = locked ? Theme.Lock : Theme.Hostile * (mark.Shootable ? 0.8f : 0.38f);
        float hit = 1f - (float)((hud.Now - mark.HitAt) / HitFlashSeconds);
        if (hit > 0f)
        {
            // A hit: the brackets, where drawn, flash to ink and snap in, fading back (the killing shot too).
            color = Color.Lerp(color, Theme.Ink, hit);
            half *= 1f - 0.12f * hit;
        }
        if (locked)
        {
            half *= 1f + 0.8f * (1f - Pen.EaseOut((float)((hud.Now - aim.AcquiredAt) / AcquireSeconds)));
        }
        float corner = Math.Clamp(MathF.Min(half.X, half.Y) * 0.45f, 6f * s, 22f * s);
        if (AimRules.ShowsBrackets(locked, mark.Hostile, aim.SmartVision && mark.VisionBoxes, brackets))
        {
            pen.Brackets(sb, center - half, center + half, corner, color, locked ? width * 1.25f : width);
        }
        if (mark.InArea && !locked)
        {
            pen.Ring(sb, center, MathF.Max(MathF.Min(half.X, half.Y) * 0.55f, 5f * s), Theme.Lock * 0.75f, width, 16); // taken by the focus's blast too
        }
        if (!mark.Solution.IsHit)
        {
            return;
        }
        DrawGhost(sb, aim, hud, mark, (locked ? Theme.Lock : RelationColor(mark)) * 0.5f, width);
        Vector2 pipper = hud.Camera.WorldToScreen(mark.Mark), point = hud.Camera.WorldToScreen(mark.Point);
        if (mark.HasWeakPoint)
        {
            Color part = locked ? Theme.Lock : Theme.Ink;
            if (mark.WeakIsHead)
            {
                pen.Diamond(sb, point, 5f * s, part, width);
                pen.Dot(sb, point, 2f * s, part);
            }
            else
            {
                pen.Ring(sb, point, 3.5f * s, part, width, 12);
            }
            if (locked && mark.HitChance > 0f && AimLabels.Where(hud, AimLabels.Chance, mark.Id, out Vector2 chanceAt))
            {
                // The chance a round aimed there strikes the body with this weapon's spread at this distance.
                var (chance, size) = hud.Texts.Number("{0}%", (int)MathF.Round(mark.HitChance * 100f));
                pen.Text(sb, GUIStyle.SmallFont, chance, chanceAt, (mark.HitChance < 0.5f ? Theme.Hostile : part) * 0.85f, Vector2.Zero, size);
            }
        }
        bool hovered = locked || Hovered(hud, mark, pipper, mouse);
        Color ink = (locked ? Theme.Lock : Theme.Ink) * (mark.Blocked ? 0.35f : hovered ? 0.95f : 0.7f);
        if (Vector2.Distance(point, pipper) > 10f * s)
        {
            pen.Dashed(sb, point, pipper, ink * 0.5f, MathF.Max(1f, width * 0.75f), 4f * s, 4f * s);
        }
        float radius = 7f * s;
        if (mark.Blocked)
        {
            Vector2 d = new(radius * 0.7f);
            // The shot is blocked: a cross in the contact's colour, so a crewmate behind a wall is not taken for an enemy.
            Color blocked = RelationColor(mark) * 0.6f;
            pen.Line(sb, pipper - d, pipper + d, blocked, width);
            pen.Line(sb, pipper + new Vector2(d.X, -d.Y), pipper + new Vector2(-d.X, d.Y), blocked, width);
            return;
        }
        pen.Ring(sb, pipper, radius, ink, width, 20);
        float pulse = (float)((hud.Now - aim.AcquiredAt) / PulseSeconds);
        if (locked && pulse < 1f)
        {
            pen.Ring(sb, pipper, radius * (1f + 2.2f * Pen.EaseOut(pulse)), Theme.Lock * (1f - pulse), width, 32);
        }
        if (!locked && AimLabels.Where(hud, AimLabels.Distance, mark.Id, out Vector2 labelAt))
        {
            var (text, size) = hud.Texts.Number(words.Metres, (int)MathF.Round(mark.Distance));
            pen.Text(sb, GUIStyle.SmallFont, text, labelAt, Theme.Ink * 0.75f, Vector2.Zero, size);
        }
    }

    /// <summary>A contact's own colour on the aim's marks: red when hostile, blue for anyone else (an ally, a neutral).</summary>
    private static Color RelationColor(in ContactMark mark) => mark.Hostile ? Theme.Hostile : Theme.Neutral;

    private bool Hovered(HudFrame hud, in ContactMark mark, Vector2 pipper, Vector2 mouse)
    {
        float reach = HoverRadius * hud.Scale;
        Vector2 center = hud.Camera.WorldToScreen((mark.Min + mark.Max) / 2f);
        return Vector2.Distance(mouse, pipper) < reach || Vector2.Distance(mouse, center) < reach;
    }

    /// <summary>
    /// Where <paramref name="mark"/>'s hull's ghost is, moved from the hull by <paramref name="shift"/> (display units):
    /// where the barrel's shot meets it (<paramref name="barrel"/>) when it passes near or on it, else where a shot along
    /// the guide does. False without a hull to show or when the ghost would sit on the hull itself (under half a metre).
    /// </summary>
    private static bool Ghost(AimFrame aim, in ContactMark mark, out Vector2 shift, out bool barrel)
    {
        FirePath path = aim.Path;
        barrel = path.Valid && path.GhostSub == mark.Submarine && path.GhostHit != GhostState.None;
        shift = barrel ? path.GhostShift : new Vector2(mark.Solution.Impact.X, mark.Solution.Impact.Y) * 100f - mark.Point;
        return mark.Solution.IsHit && mark.Submarine is { HullVertices.Count: >= 3 } && shift.LengthSquared() >= 50f * 50f;
    }

    /// <summary>
    /// A submarine's ghost: its hull, dashed, where it will be when a shot reaches it; for the barrel's shot green in the
    /// centre band, amber on the hull, faint ink for a near miss, with a track and the time; else faint in the contact's colour.
    /// </summary>
    private void DrawGhost(SpriteBatch sb, AimFrame aim, HudFrame hud, in ContactMark mark, Color color, float width)
    {
        if (!Ghost(aim, mark, out Vector2 shift, out bool barrel))
        {
            return;
        }
        if (barrel)
        {
            color = aim.Path.GhostHit switch
            {
                GhostState.Central => Theme.Friendly * 0.75f,
                GhostState.Hull => Theme.Lock * 0.7f,
                _ => Theme.Ink * 0.4f,
            };
        }
        float s = hud.Scale;
        Submarine sub = mark.Submarine!;
        List<Vector2> hull = sub.HullVertices;
        Vector2 origin = sub.WorldPosition + shift;
        Vector2 previous = hud.Camera.WorldToScreen(origin + hull[^1] * 100f);
        for (int i = 0; i < hull.Count; i++)
        {
            Vector2 next = hud.Camera.WorldToScreen(origin + hull[i] * 100f);
            hud.Pen.Dashed(sb, previous, next, color, MathF.Max(1f, width * 0.85f), 6f * s, 5f * s);
            previous = next;
        }
        if (!barrel)
        {
            return;
        }
        Vector2 now = hud.Camera.WorldToScreen(sub.WorldPosition), then = hud.Camera.WorldToScreen(origin);
        hud.Pen.Dashed(sb, now, then, color * 0.6f, MathF.Max(1f, width * 0.7f), 2f * s, 5f * s);
        if (AimLabels.Where(hud, AimLabels.GhostTime, mark.Id, out Vector2 at))
        {
            var (time, size) = hud.Texts.Tenths(words.Seconds, (int)MathF.Round(aim.Path.GhostTime * 10f));
            hud.Pen.Text(sb, GUIStyle.SmallFont, time, at, color, Vector2.Zero, size);
        }
    }

    private static bool Edge(HudFrame hud, Vector2 point, out Vector2 tip, out Vector2 toward)
    {
        bool found = ScreenEdge.Toward(new NumVector2(point.X, point.Y), new NumVector2(hud.Screen.Width, hud.Screen.Height), 30f * hud.Scale,
            out NumVector2 at, out NumVector2 direction);
        (tip, toward) = (new Vector2(at.X, at.Y), new Vector2(direction.X, direction.Y));
        return found;
    }

    private void EdgeChevron(SpriteBatch sb, HudFrame hud, in ContactMark mark, Vector2 point, float width, bool locked)
    {
        int arrow = -1;
        if (!locked && (!edgeOf.TryGetValue(mark.Id, out arrow) || arrows.LeadOf(arrow) != arrow))
        {
            return; // drawn by the one its group is shown as
        }
        if (!Edge(hud, point, out Vector2 tip, out Vector2 toward))
        {
            return;
        }
        Color color = locked ? Theme.Lock : Theme.Hostile * (mark.Shootable ? 0.85f : 0.45f);
        hud.Pen.Chevron(sb, tip, toward, 11f * hud.Scale, color, width * 1.2f);
        if (locked && AimLabels.Where(hud, AimLabels.EdgeDistance, mark.Id, out Vector2 at))
        {
            var (text, size) = hud.Texts.Number(words.Metres, (int)MathF.Round(mark.Distance));
            hud.Pen.Text(sb, GUIStyle.SmallFont, text, at, Theme.Lock, Vector2.Zero, size);
        }
        else if (!locked && arrows.Members(arrow) > 1 && AimLabels.Where(hud, AimLabels.EdgeCount, mark.Id, out Vector2 countAt))
        {
            var (text, size) = hud.Texts.Number("×{0}", arrows.Members(arrow));
            hud.Pen.Text(sb, GUIStyle.SmallFont, text, countAt, color, Vector2.Zero, size);
        }
    }
}
