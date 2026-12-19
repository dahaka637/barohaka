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
/// The marks on the maps: the missions' objectives (and what the visor located) as diamonds with their names, edge ticks
/// for those beyond the frame; the dead as faint crosses; characters as dots (crew) or rings sized to the creature, as
/// silhouettes once they are big enough.
/// </summary>
internal sealed class MarkPainter(Pen pen, Silhouettes silhouettes)
{
    /// <summary>
    /// Mission objectives: a diamond in view, a small one on the edge outside it. The two nearest in view carry their
    /// label and distance; any other shows them under the cursor.
    /// </summary>
    public void Objectives(SpriteBatch sb, TacticalScene scene, in Viewport view, float width, float s, TextCache labels, string metres)
    {
        // The two nearest objectives in view, found without sorting.
        int first = -1, second = -1;
        float firstDistance = float.MaxValue, secondDistance = float.MaxValue;
        for (int i = 0; i < scene.Objectives.Count; i++)
        {
            Objective objective = scene.Objectives[i];
            if (!view.Contains(view.ToScreen(objective.Position)))
            {
                continue;
            }
            float distance = Vector2.DistanceSquared(objective.Position, scene.Focus);
            if (distance < firstDistance)
            {
                (second, secondDistance) = (first, firstDistance);
                (first, firstDistance) = (i, distance);
            }
            else if (distance < secondDistance)
            {
                (second, secondDistance) = (i, distance);
            }
        }
        Vector2 mouse = Barotrauma.PlayerInput.MousePosition;
        for (int i = 0; i < scene.Objectives.Count; i++)
        {
            Objective objective = scene.Objectives[i];
            Vector2 point = view.ToScreen(objective.Position);
            if (!view.Contains(point))
            {
                Vector2 edge = view.EdgeToward(point, 6f * s);
                pen.Diamond(sb, edge, 3.5f * s, objective.Exact ? Tint(objective) * 0.8f : Theme.Ink * 0.6f, width);
                continue;
            }
            // The visor's own finds in gold, with a dot: where the item really is, not the mission's hint.
            pen.Diamond(sb, point, 5f * s, objective.Exact ? Tint(objective) : Theme.Ink * 0.9f, width);
            if (objective.Exact)
            {
                pen.Dot(sb, point, 1.6f * s, Tint(objective), shadow: false);
            }
            if (i != first && i != second && Vector2.DistanceSquared(mouse, point) > 100f * s * s || string.IsNullOrEmpty(objective.Label))
            {
                continue;
            }
            Vector2 nameSize = labels.Measure(objective.Label);
            var (distance, distanceSize) = labels.Number(metres, (int)MathF.Round(Vector2.Distance(objective.Position, scene.Focus) / 100f));
            Vector2 below = point + new Vector2(0f, 7f * s);
            pen.Text(sb, Barotrauma.GUIStyle.SmallFont, objective.Label, below, objective.Exact ? Tint(objective) : Theme.Ink * 0.85f, new Vector2(0.5f, 0f), nameSize);
            pen.Text(sb, Barotrauma.GUIStyle.SmallFont, distance, below + new Vector2(0f, nameSize.Y), Theme.Ink * 0.6f, new Vector2(0.5f, 0f), distanceSize);
        }
    }

    /// <summary>A located target's colour (its kind's), gold when it has none.</summary>
    private static Color Tint(in Objective objective) => objective.Tint == default ? Theme.Lock : objective.Tint;

    /// <summary>A small, faint skull where a human body lies: a round cranium, two eye sockets, a jaw.</summary>
    public void Corpses(SpriteBatch sb, TacticalScene scene, in Viewport view, float width, float s)
    {
        Color color = Theme.Ink * 0.45f;
        for (int i = 0; i < scene.Corpses.Count; i++)
        {
            Vector2 corpse = scene.Corpses[i];
            Vector2 at = view.ToScreen(corpse);
            if (!view.Contains(at))
            {
                continue;
            }
            Vector2 cranium = at - new Vector2(0f, 0.8f * s);
            pen.Ring(sb, cranium, 3.2f * s, color, width * 0.8f, 12);
            pen.Dot(sb, cranium + new Vector2(-1.2f * s, 0.3f * s), 0.9f * s, color, shadow: false);
            pen.Dot(sb, cranium + new Vector2(1.2f * s, 0.3f * s), 0.9f * s, color, shadow: false);
            pen.Line(sb, at + new Vector2(-1.5f * s, 2.9f * s), at + new Vector2(1.5f * s, 2.9f * s), color, width * 0.8f, shadow: false);
        }
    }

    /// <summary>
    /// Characters where they are this frame. Big enough on screen, a being shows its real shape and pose (Silhouettes);
    /// smaller, a mark: people as a dot (a diamond when hostile), creatures as a ring of their size. The player: a cyan
    /// ring with a slow pulse around the body or the dot.
    /// </summary>
    public void Contacts(SpriteBatch sb, TacticalScene scene, in Viewport view, float width, float s, bool selfMarker)
    {
        int shapes = 0;
        for (int i = 0; i < scene.Contacts.Count; i++)
        {
            Contact contact = scene.Contacts[i];
            if (contact.IsSelf && !selfMarker || contact.Who.Removed)
            {
                continue;
            }
            Vector2 point = view.ToScreen(contact.Who.DrawPosition);
            if (!view.Contains(point))
            {
                continue;
            }
            Color color = contact.IsSelf ? Theme.Self : TacticalRenderer.ColorOf(contact.Relation);
            float reach = contact.Extent * view.Scale;
            bool shaped = reach >= Silhouettes.LeastReachPixels * s && shapes < Silhouettes.MostPerFrame
                && silhouettes.TryDraw(sb, view, contact.Who, contact.Relation == Relation.Hostile || contact.IsSelf ? color : Color.Lerp(Theme.Shadow, color, 0.8f), reach, s);
            if (shaped)
            {
                shapes++;
            }
            if (contact.IsSelf)
            {
                // You: a ring with a slow pulse growing out of it, so you are found at a glance.
                float ring = shaped ? MathF.Max(reach + 4f * s, 6f * s) : 6f * s;
                float pulse = (float)(Barotrauma.Timing.TotalTime % 1.6) / 1.6f;
                pen.Ring(sb, point, ring + 8f * pulse * s, Theme.Self * (0.6f * (1f - pulse)), width, 24);
                pen.Ring(sb, point, ring, Theme.Self * (shaped ? 0.7f : 1f), width * 1.3f, 24);
                if (!shaped)
                {
                    pen.Dot(sb, point, 4f * s, Theme.Self);
                }
                continue;
            }
            if (shaped)
            {
                continue;
            }
            if (contact.Kind == ContactKind.Human)
            {
                if (contact.Relation == Relation.Hostile)
                {
                    pen.Diamond(sb, point, 4f * s, color, width);
                }
                else
                {
                    pen.Dot(sb, point, 3.5f * s, color * 0.9f);
                }
            }
            else
            {
                float radius = Math.Clamp(reach, 3f * s, 40f * s);
                pen.Ring(sb, point, radius, color * (contact.Relation == Relation.Hostile ? 0.95f : 0.6f), width, radius > 12f ? 32 : 16);
            }
        }
    }

    /// <summary>The being under the mouse, other than the player: the nearest whose body or mark it is over; -1 for none.</summary>
    public static int Hovered(TacticalScene scene, in Viewport view, float s)
    {
        Vector2 mouse = Barotrauma.PlayerInput.MousePosition;
        if (!view.Contains(mouse))
        {
            return -1;
        }
        int found = -1;
        float best = float.MaxValue;
        for (int i = 0; i < scene.Contacts.Count; i++)
        {
            Contact contact = scene.Contacts[i];
            if (contact.IsSelf || contact.Who.Removed)
            {
                continue;
            }
            Vector2 point = view.ToScreen(contact.Who.DrawPosition);
            float reach = MathF.Max(contact.Extent * view.Scale, 6f * s), distance = Vector2.DistanceSquared(point, mouse);
            if (view.Contains(point) && distance <= reach * reach && distance < best) // only beings drawn: Contacts skips those outside
            {
                (found, best) = (i, distance);
            }
        }
        return found;
    }

    /// <summary>A hovered being's name (a creature's kind, a person's name) just over it, small and faint in its relation's colour.</summary>
    public void Name(SpriteBatch sb, in Contact contact, in Viewport view, float s, TextCache labels)
    {
        if (contact.Who.Removed || contact.Who.DisplayName is not { Length: > 0 } name)
        {
            return;
        }
        Vector2 point = view.ToScreen(contact.Who.DrawPosition);
        float reach = MathF.Max(contact.Extent * view.Scale, 4f * s);
        pen.Text(sb, Barotrauma.GUIStyle.SmallFont, name, point - new Vector2(0f, reach + 3f * s), TacticalRenderer.ColorOf(contact.Relation) * 0.75f,
            new Vector2(0.5f, 1f), labels.Measure(name));
    }

    private void Line(SpriteBatch sb, in Viewport view, Vector2 a, Vector2 b, Color color, float width)
    {
        if (view.ClipSegment(ref a, ref b))
        {
            pen.Line(sb, a, b, color, width, shadow: false);
        }
    }
}
