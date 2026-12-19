using Barohaka.Client.Platform;
using Barohaka.Client.World;
using Barohaka.Client.World.Hazards;
using Barohaka.Client.World.Tactical;
using Barohaka.Core.Combat;
using Barohaka.Core.Relations;
using Barohaka.Core.World;
using Barohaka.Core.Geometry;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Client.Presentation.Tactical;

/// <summary>
/// Draws a <see cref="TacticalScene"/> into a viewport with the visual language of docs/04: terrain as quiet steel lines,
/// submarine hulls by relationship, characters as dots (crew) or rings sized to the creature, objectives as ink diamonds,
/// edge ticks for objectives beyond the frame. Everything is clipped mathematically; no render targets or scissor changes.
/// </summary>
internal sealed class TacticalRenderer
{
    private readonly Pen pen;
    private readonly TerrainPainter terrain;
    private readonly TrailPainter trails;
    private readonly HazardRenderer hazards;
    private readonly StructureRenderer structures;
    private readonly MarkPainter marks;
    private readonly PingPainter pings;

    public TacticalRenderer(Pen pen, Texts texts)
    {
        this.pen = pen;
        terrain = new TerrainPainter(pen);
        trails = new TrailPainter(pen);
        hazards = new HazardRenderer(pen, texts);
        structures = new StructureRenderer(pen);
        marks = new MarkPainter(pen, new Silhouettes(pen));
        pings = new PingPainter(pen);
    }

    /// <param name="labels">Text cache for hover labels.</param>
    /// <param name="metres">Distance format, e.g. "{0} m".</param>
    public void Draw(SpriteBatch sb, TacticalScene scene, RoundTracks rounds, HazardReader zones, in Viewport view, TacticalLayers layers, TextCache labels, string metres)
    {
        float s = pen.Scale;
        float width = MathF.Max(1f, 1.25f * s);
        int hovered = layers.Contacts ? MarkPainter.Hovered(scene, view, s) : -1;
        if (layers.Terrain)
        {
            if (layers.TerrainFill)
            {
                terrain.Fill(sb, scene.Terrain, view, s);
            }
            terrain.Edges(sb, scene.Terrain, view, width);
        }
        if (layers.Hazards)
        {
            hazards.Draw(sb, zones, view, width, s, labels);
        }
        if (layers.Outlines || layers.Rooms)
        {
            DrawStructures(sb, scene, view, width, s, layers.Rooms, layers.Outlines);
        }
        if (layers.Damage)
        {
            DrawDamage(sb, scene, view, width, s);
        }
        if (layers.Outlines)
        {
            if (layers.HostileLabels)
            {
                DrawHostileSubmarines(sb, scene, view, width, s, labels, metres);
            }
            if (hovered < 0)
            {
                DrawHoveredLabel(sb, scene, view, s, labels, metres, layers.HostileLabels); // a being hovered names itself instead
            }
        }
        if (layers.Corpses)
        {
            marks.Corpses(sb, scene, view, width, s);
        }
        if (layers.Objectives)
        {
            marks.Objectives(sb, scene, view, width, s, labels, metres);
        }
        if (layers.Contacts)
        {
            marks.Contacts(sb, scene, view, width, s, layers.SelfMarker);
            if (hovered >= 0)
            {
                marks.Name(sb, scene.Contacts[hovered], view, s, labels);
            }
        }
        if (layers.Trails)
        {
            trails.Draw(sb, rounds, view, width, s);
        }
        if (layers.Pings)
        {
            pings.Draw(sb, rounds.Pings, view, width);
        }
    }

    /// <summary>
    /// Hostile submarines, always marked (they are the few things a sonar is watched for): a diamond at the hull's centre
    /// with name and distance under it; outside the display, a chevron on its edge pointing at it, with the distance.
    /// </summary>
    private void DrawHostileSubmarines(SpriteBatch sb, TacticalScene scene, in Viewport view, float width, float s, TextCache labels, string metres)
    {
        for (int i = 0; i < scene.Outlines.Count; i++)
        {
            Outline outline = scene.Outlines[i];
            if (outline.IsOwn || outline.Relation != Relation.Hostile)
            {
                continue;
            }
            Vector2 point = view.ToScreen(outline.Center);
            var (distance, distanceSize) = labels.Number(metres, (int)MathF.Round(Vector2.Distance(outline.Center, scene.Focus) / 100f));
            if (view.Contains(point))
            {
                // The hull is drawn: the diamond is only for a hull too small on this display to be seen as one.
                Vector2 hullA = view.ToScreen(outline.Min), hullB = view.ToScreen(outline.Max);
                Vector2 hullSize = new(MathF.Abs(hullB.X - hullA.X), MathF.Abs(hullB.Y - hullA.Y));
                bool hullVisible = MathF.Max(hullSize.X, hullSize.Y) >= 18f * s;
                if (!hullVisible)
                {
                    pen.Diamond(sb, point, 6f * s, Theme.Hostile, width * 1.4f);
                    pen.Dot(sb, point, 2.5f * s, Theme.Hostile);
                }
                Vector2 nameSize = labels.Measure(outline.Name);
                Vector2 below = hullVisible
                    ? new Vector2(point.X, MathF.Max(hullA.Y, hullB.Y) + 4f * s)
                    : point + new Vector2(0f, 9f * s);
                pen.Text(sb, Barotrauma.GUIStyle.SmallFont, outline.Name, below, Theme.Hostile, new Vector2(0.5f, 0f), nameSize);
                pen.Text(sb, Barotrauma.GUIStyle.SmallFont, distance, below + new Vector2(0f, nameSize.Y), Theme.Ink * 0.85f, new Vector2(0.5f, 0f), distanceSize);
            }
            else
            {
                Vector2 direction = point - view.ScreenCenter;
                if (direction.LengthSquared() < 1e-4f)
                {
                    continue;
                }
                direction.Normalize();
                Vector2 edge = view.EdgeToward(point, 4f * s);
                pen.Chevron(sb, edge, direction, 9f * s, Theme.Hostile, width * 1.6f);
                // Past the chevron, by the text's own half extent along the pointing direction (a wide number at a side edge
                // sat on top of it with a fixed offset).
                float reach = (MathF.Abs(direction.X) * distanceSize.X + MathF.Abs(direction.Y) * distanceSize.Y) / 2f + 13f * s;
                pen.Text(sb, Barotrauma.GUIStyle.SmallFont, distance, edge - direction * reach, Theme.Hostile, new Vector2(0.5f, 0.5f), distanceSize);
            }
        }
    }

    /// <summary>
    /// The status monitor's picture for a mechanic, on the player's side: each damaged wall section painted over the wall
    /// from yellow (scratched) through a strong orange to a burnt, almost black orange (gone), and the holes damage opened
    /// in that burnt colour, so a hole reads as a dark gap in the wall. Never the hostile red; small marks are widened to
    /// stay visible. Placed where the submarine is in this frame.
    /// </summary>
    private void DrawDamage(SpriteBatch sb, TacticalScene scene, in Viewport view, float width, float s)
    {
        float least = 2.5f * s;
        for (int i = 0; i < scene.WallDamage.Count; i++)
        {
            WallDamage damage = scene.WallDamage[i];
            if (!damage.Sub.Removed)
            {
                Vector2 origin = damage.Sub.DrawPosition;
                FillAtLeast(sb, view, origin + damage.Min, origin + damage.Max, least, DamageColor(damage.Fraction));
            }
        }
        for (int i = 0; i < scene.Breaches.Count; i++)
        {
            Breach breach = scene.Breaches[i];
            if (!breach.Sub.Removed)
            {
                Vector2 origin = breach.Sub.DrawPosition;
                FillAtLeast(sb, view, origin + breach.Min, origin + breach.Max, 3f * s, DamageColor(1f) * (0.7f + 0.3f * breach.Open));
            }
        }
    }

    /// <summary>Damage 0–1: yellow, then a strong orange at half, then a burnt orange near black when the section is gone.</summary>
    internal Color DamageColor(float fraction)
    {
        Color scratched = new(250, 214, 70), strong = new(255, 122, 24), burnt = new(62, 24, 6);
        float t = Math.Clamp(fraction, 0f, 1f);
        return t < 0.5f ? Color.Lerp(scratched, strong, t * 2f) : Color.Lerp(strong, burnt, (t - 0.5f) * 2f);
    }

    /// <summary>Fills a world rectangle, widened to <paramref name="least"/> pixels a side, clipped to the viewport.</summary>
    private Vector2 FillAtLeast(SpriteBatch sb, in Viewport view, Vector2 worldMin, Vector2 worldMax, float least, Color color)
    {
        Vector2 a = view.ToScreen(worldMin), b = view.ToScreen(worldMax);
        Vector2 center = (a + b) / 2f;
        Vector2 half = Vector2.Max(Vector2.Max(a, b) - center, new Vector2(least / 2f));
        Vector2 min = Vector2.Max(center - half, view.ScreenCenter - view.HalfSize);
        Vector2 max = Vector2.Min(center + half, view.ScreenCenter + view.HalfSize);
        if (max.X > min.X && max.Y > min.Y)
        {
            pen.Fill(sb, min, max, color);
        }
        return center;
    }

    /// <summary>
    /// Every structure where it is this frame: close enough, its floor plan (walls, rooms, doors; StructureRenderer),
    /// otherwise its outline in the colour of what it is to the player.
    /// </summary>
    private void DrawStructures(SpriteBatch sb, TacticalScene scene, in Viewport view, float width, float s, bool plans, bool outlines)
    {
        IReadOnlyList<Vector2> points = scene.OutlinePoints;
        for (int n = 0; n < scene.Outlines.Count; n++)
        {
            Outline outline = scene.Outlines[n];
            if (outline.Sub.Removed)
            {
                continue;
            }
            Color tone = OutlineColor(outline);
            if (plans && scene.Structures.TryGet(outline.Sub, out SubmarinePlan plan)
                && structures.TryDraw(sb, plan, view, tone, outline.IsOwn, width, s))
            {
                continue;
            }
            if (!outlines)
            {
                continue;
            }
            Color color = tone * (outline.IsOwn ? 0.85f : outline.Kind == SubmarineKind.Wreck ? 0.65f : 0.9f);
            Vector2 origin = outline.Sub.WorldPosition;
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 a = view.ToScreen(origin + points[outline.Start + i]);
                Vector2 b = view.ToScreen(origin + points[outline.Start + (i + 1) % outline.Count]);
                if (view.ClipSegment(ref a, ref b))
                {
                    pen.Line(sb, a, b, color, width * 1.2f);
                }
            }
        }
    }

    /// <summary>Name and distance of the submarine under the mouse (quiet by default: labels only on hover).</summary>
    private void DrawHoveredLabel(SpriteBatch sb, TacticalScene scene, in Viewport view, float s, TextCache labels, string metres, bool hostileLabelled)
    {
        Vector2 mouse = Barotrauma.PlayerInput.MousePosition;
        if (!view.Contains(mouse))
        {
            return;
        }
        for (int i = 0; i < scene.Outlines.Count; i++)
        {
            Outline outline = scene.Outlines[i];
            if (outline.IsOwn || hostileLabelled && outline.Relation == Relation.Hostile)
            {
                continue;
            }
            Vector2 a = view.ToScreen(outline.Min), b = view.ToScreen(outline.Max);
            Vector2 min = Vector2.Min(a, b) - new Vector2(4f * s), max = Vector2.Max(a, b) + new Vector2(4f * s);
            if (mouse.X < min.X || mouse.X > max.X || mouse.Y < min.Y || mouse.Y > max.Y)
            {
                continue;
            }
            var (distance, distanceSize) = labels.Number(metres, (int)MathF.Round(Vector2.Distance(outline.Center, scene.Focus) / 100f));
            Vector2 nameSize = labels.Measure(outline.Name);
            Vector2 anchor = new((min.X + max.X) / 2f, min.Y - 4f * s);
            Color color = OutlineColor(outline);
            pen.Text(sb, Barotrauma.GUIStyle.SmallFont, outline.Name, anchor - new Vector2(0f, distanceSize.Y), color, new Vector2(0.5f, 1f), nameSize);
            pen.Text(sb, Barotrauma.GUIStyle.SmallFont, distance, anchor, Theme.Ink * 0.8f, new Vector2(0.5f, 1f), distanceSize);
            return;
        }
    }

    private void Line(SpriteBatch sb, in Viewport view, Vector2 a, Vector2 b, Color color, float width)
    {
        if (view.ClipSegment(ref a, ref b))
        {
            pen.Line(sb, a, b, color, width, shadow: false);
        }
    }

    public static Color OutlineColor(in Outline outline) => outline.IsOwn ? Theme.Friendly
        : outline.Relation == Relation.Neutral && outline.Kind == SubmarineKind.Wreck ? Theme.Wreck
        : ColorOf(outline.Relation);

    public static Color ColorOf(Relation relation) => relation switch
    {
        Relation.Hostile => Theme.Hostile,
        Relation.Friendly => Theme.Friendly,
        _ => Theme.Neutral,
    };
}
