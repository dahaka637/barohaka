using Barohaka.Aim;
using Barohaka.Core.Geometry;
using Barohaka.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Tactical;

/// <summary>
/// Draws a <see cref="TacticalScene"/> into a viewport with the visual language of docs/04: terrain as quiet steel lines,
/// submarine hulls by relationship, characters as dots (crew) or rings sized to the creature, objectives as ink diamonds,
/// edge ticks for objectives beyond the frame. Everything is clipped mathematically; no render targets or scissor changes.
/// </summary>
internal static class TacticalRenderer
{
    /// <param name="labels">Text cache for hover labels.</param>
    /// <param name="metres">Distance format, e.g. "{0} m".</param>
    public static void Draw(SpriteBatch sb, TacticalScene scene, in Viewport view, TacticalLayers layers, Rendering.TextCache labels, string metres)
    {
        float s = Rendering.Draw.Scale;
        float width = MathF.Max(1f, 1.25f * s);
        if (layers.Terrain)
        {
            if (layers.TerrainFill)
            {
                FillTerrain(sb, scene.Terrain, view, s);
            }
            DrawTerrain(sb, scene, view, width);
        }
        if (layers.Hazards)
        {
            DrawHazards(sb, scene, view, width, s, labels);
        }
        if (layers.Rooms)
        {
            DrawRooms(sb, scene, view, width);
        }
        if (layers.Damage)
        {
            DrawDamage(sb, scene, view, width, s, layers.Rooms);
        }
        if (layers.Outlines)
        {
            DrawOutlines(sb, scene, view, width * 1.2f);
            if (layers.HostileLabels)
            {
                DrawHostileSubmarines(sb, scene, view, width, s, labels, metres);
            }
            DrawHoveredLabel(sb, scene, view, s, labels, metres, layers.HostileLabels);
        }
        if (layers.Corpses)
        {
            DrawCorpses(sb, scene, view, width, s);
        }
        if (layers.Objectives)
        {
            DrawObjectives(sb, scene, view, width, s, labels, metres);
        }
        if (layers.Contacts)
        {
            DrawContacts(sb, scene, view, width, s, layers.SelfMarker);
        }
        if (layers.Trails)
        {
            DrawTrails(sb, scene.Tracks, view, width, s);
        }
    }

    /// <summary>
    /// Rounds in flight and what they did, coloured by who fired (own team green, hostile red, others grey): each round's
    /// observed path as a tail that fades from its head back (heavy rounds wider, a diamond head; others a dot with a
    /// small halo), instant rays as a short flash, a quick ring where a round stopped, and an explosion as rings growing to
    /// its real reach.
    /// </summary>
    private static void DrawTrails(SpriteBatch sb, RoundTracks tracks, in Viewport view, float width, float s)
    {
        double now = Barotrauma.Timing.TotalTime;
        for (int n = 0; n < tracks.Tracks.Count; n++)
        {
            RoundTracks.Track track = tracks.Tracks[n];
            if (track.Count == 0)
            {
                continue;
            }
            Color color = TrailColor(track.Source);
            float keep = track.Heavy ? RoundTracks.HeavyTrailSeconds : RoundTracks.TrailSeconds;
            float lineWidth = track.Heavy ? width * 1.8f : width * 1.2f;
            for (int i = 1; i < track.Count; i++)
            {
                // Bright at the head, fading toward the tail and with age.
                float age = Math.Clamp(1f - (float)(now - track.Time(i)) / keep, 0f, 1f);
                float along = (float)i / track.Count;
                float alpha = age * (0.25f + 0.75f * along);
                Vector2 a = view.ToScreen(track.Point(i - 1)), b = view.ToScreen(track.Point(i));
                if (alpha > 0.02f && view.ClipSegment(ref a, ref b))
                {
                    Rendering.Draw.Line(sb, a, b, color * alpha, lineWidth, shadow: false);
                }
            }
            if (!track.Flying)
            {
                continue;
            }
            Vector2 head = view.ToScreen(track.Point(track.Count - 1));
            if (!view.Contains(head))
            {
                continue;
            }
            if (track.Heavy)
            {
                Rendering.Draw.Diamond(sb, head, 4.5f * s, color, width);
                Rendering.Draw.Dot(sb, head, 1.8f * s, Theme.Ink);
            }
            else
            {
                Rendering.Draw.Dot(sb, head, 2.4f * s, color);
            }
        }
        foreach (RoundTracks.Flash flash in tracks.Flashes)
        {
            float life = flash.Heavy ? RoundTracks.HeavyFlashSeconds : RoundTracks.FlashSeconds;
            float age = (float)(now - flash.At);
            if (flash.At <= 0 || age < 0f || age > life)
            {
                continue;
            }
            Vector2 a = view.ToScreen(flash.From), b = view.ToScreen(flash.To);
            if (view.ClipSegment(ref a, ref b))
            {
                Rendering.Draw.Line(sb, a, b, TrailColor(flash.Source) * (1f - age / life), flash.Heavy ? width * 2f : width, shadow: false);
            }
        }
        foreach (RoundTracks.Burst burst in tracks.Bursts)
        {
            bool explosion = burst.Radius > 0f;
            float life = explosion ? RoundTracks.ExplosionSeconds : RoundTracks.ImpactSeconds;
            float t = (float)(now - burst.Time) / life;
            Vector2 center = view.ToScreen(burst.At);
            if (burst.Time <= 0 || t < 0f || t > 1f || !view.Contains(center))
            {
                continue;
            }
            Color color = TrailColor(burst.Source);
            float grow = Rendering.Draw.EaseOut(t), fade = 1f - t;
            if (explosion)
            {
                // The blast: a hot core that fades fast, a ring out to the real reach and a fainter one behind it.
                float reach = MathF.Max(burst.Radius * view.Scale, 6f * s);
                Rendering.Draw.Dot(sb, center, MathF.Max(3f * s, reach * 0.3f) * (1f - grow), Theme.Vent * (fade * 0.8f), shadow: false);
                Rendering.Draw.Ring(sb, center, reach * grow, color * fade, width * 1.4f, 32);
                Rendering.Draw.Ring(sb, center, reach * grow * 0.6f, Theme.Vent * (fade * 0.6f), width, 24);
            }
            else
            {
                Rendering.Draw.Ring(sb, center, (2f + 6f * grow) * s, color * fade, width, 12);
            }
        }
    }

    internal static Color TrailColor(RoundSource source) => source switch
    {
        RoundSource.Own => Theme.Friendly,
        RoundSource.Hostile => Theme.Hostile,
        _ => Theme.Steel,
    };

    private struct TerrainState
    {
        public SpriteBatch Batch;
        public Viewport View;
        public float Width;
        public Color Color;
    }

    private struct FillState
    {
        public SpriteBatch Batch;
        public Viewport View;
        public TerrainIndex Terrain;
        public float Step;
    }

    private struct StripState
    {
        public SpriteBatch Batch;
        public Viewport View;
        public Color Color;
    }

    /// <summary>
    /// Solid terrain filled in its kind's colour, so rock reads as rock and water as the dark between (the edges are drawn
    /// over it). Cells are convex: each is filled with horizontal strips, clipped to the display's disc or square.
    /// </summary>
    private static void FillTerrain(SpriteBatch sb, TerrainIndex terrain, in Viewport view, float s)
    {
        var state = new FillState { Batch = sb, View = view, Terrain = terrain, Step = MathF.Max(2f, 2f * s) };
        if (terrain.CellGrid is { } grid)
        {
            var (min, max) = view.WorldBounds();
            grid.Query(new NumVector2(min.X, min.Y), new NumVector2(max.X, max.Y), ref state,
                static (ref FillState st, int id) => FillCell(ref st, st.Terrain.Cells[id], st.Terrain.CellVertices));
        }
        for (int i = 0; i < terrain.DynamicCells.Count; i++)
        {
            TerrainCell cell = terrain.DynamicCells[i];
            FillCell(ref state, cell, terrain.DynamicVertices);
        }
    }

    private static void FillCell(ref FillState state, in TerrainCell cell, IReadOnlyList<NumVector2> vertices)
    {
        Span<NumVector2> screen = stackalloc NumVector2[Math.Min(cell.Count, 48)];
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        for (int i = 0; i < screen.Length; i++)
        {
            NumVector2 world = vertices[cell.Start + i];
            Vector2 point = state.View.ToScreen(new Vector2(world.X, world.Y));
            screen[i] = new NumVector2(point.X, point.Y);
            minX = MathF.Min(minX, point.X);
            maxX = MathF.Max(maxX, point.X);
            minY = MathF.Min(minY, point.Y);
            maxY = MathF.Max(maxY, point.Y);
        }
        Viewport view = state.View;
        if (maxX < view.ScreenCenter.X - view.HalfSize.X || minX > view.ScreenCenter.X + view.HalfSize.X
            || maxY < view.ScreenCenter.Y - view.HalfSize.Y || minY > view.ScreenCenter.Y + view.HalfSize.Y)
        {
            return;
        }
        Color fill = TerrainColor(cell.Kind) * 0.55f;
        if (maxX - minX < 8f && maxY - minY < 8f)
        {
            // A cell a few pixels wide (a wide map or sonar): one block looks the same as its strips, at a fraction of the
            // sprites (thousands of cells are in view then).
            var centre = new Vector2((minX + maxX) / 2f, (minY + maxY) / 2f);
            if (view.Contains(centre))
            {
                Vector2 low = Vector2.Max(new Vector2(MathF.Floor(minX), MathF.Floor(minY)), view.ScreenCenter - view.HalfSize);
                Vector2 high = Vector2.Min(new Vector2(MathF.Ceiling(maxX), MathF.Ceiling(maxY)), view.ScreenCenter + view.HalfSize);
                if (high.X > low.X && high.Y > low.Y)
                {
                    Rendering.Draw.Fill(state.Batch, low, high, fill);
                }
            }
            return;
        }
        var strips = new StripState { Batch = state.Batch, View = view, Color = fill };
        ConvexFill.Strips(screen, state.Step, view.ScreenCenter.Y - view.HalfSize.Y, view.ScreenCenter.Y + view.HalfSize.Y, ref strips,
            static (ref StripState st, float top, float bottom, float left, float right) =>
            {
                Viewport v = st.View;
                float from = v.ScreenCenter.X - v.HalfSize.X, to = v.ScreenCenter.X + v.HalfSize.X;
                if (v.Shape == ViewportShape.Circle)
                {
                    float dy = (top + bottom) / 2f - v.ScreenCenter.Y;
                    float chord = v.Radius * v.Radius - dy * dy;
                    if (chord <= 0f)
                    {
                        return;
                    }
                    float half = MathF.Sqrt(chord);
                    from = v.ScreenCenter.X - half;
                    to = v.ScreenCenter.X + half;
                }
                left = MathF.Max(left, from);
                right = MathF.Min(right, to);
                if (right > left)
                {
                    // Whole pixels: strips that meet exactly leave no seams and no overlapping darker lines.
                    Rendering.Draw.Fill(st.Batch, new Vector2(MathF.Floor(left), MathF.Floor(top)), new Vector2(MathF.Ceiling(right), MathF.Floor(bottom)), st.Color);
                }
            });
    }

    private static Color TerrainColor(TerrainKind kind) => kind switch
    {
        TerrainKind.SeaFloor => Theme.SeaFloor,
        TerrainKind.Ice => Theme.Ice,
        TerrainKind.Island => Theme.Island,
        _ => Theme.Rock,
    };

    private static void DrawTerrain(SpriteBatch sb, TacticalScene scene, in Viewport view, float width)
    {
        if (scene.Terrain.Grid is not { } grid)
        {
            return;
        }
        var (min, max) = view.WorldBounds();
        var state = new TerrainState { Batch = sb, View = view, Width = width, Color = Theme.Steel * 0.75f };
        grid.Query(new NumVector2(min.X, min.Y), new NumVector2(max.X, max.Y), ref state, static (ref TerrainState st, in Segment segment) =>
        {
            Vector2 a = st.View.ToScreen(new Vector2(segment.A.X, segment.A.Y));
            Vector2 b = st.View.ToScreen(new Vector2(segment.B.X, segment.B.Y));
            if (Vector2.DistanceSquared(a, b) < 0.25f || !st.View.ClipSegment(ref a, ref b))
            {
                return;
            }
            Rendering.Draw.Line(st.Batch, a, b, st.Color, st.Width, shadow: false);
        });
        for (int i = 0; i < scene.Terrain.Dynamic.Count; i++)
        {
            Segment segment = scene.Terrain.Dynamic[i];
            Vector2 a = view.ToScreen(new Vector2(segment.A.X, segment.A.Y));
            Vector2 b = view.ToScreen(new Vector2(segment.B.X, segment.B.Y));
            if (Vector2.DistanceSquared(a, b) >= 0.25f && view.ClipSegment(ref a, ref b))
            {
                Rendering.Draw.Line(sb, a, b, state.Color, width, shadow: false);
            }
        }
    }

    /// <summary>
    /// Quiet on purpose (rings of every zone crossing the whole sonar drowned it). A current is three small chevrons
    /// downstream at its centre, no outline. Every other zone is a thin dashed ring in its kind's colour (webs beige,
    /// vents orange, spores lilac, other damage acid), fainter while idle and when far larger than the display; vents add
    /// their push. The name shows with the cursor inside the zone.
    /// </summary>
    private static void DrawHazards(SpriteBatch sb, TacticalScene scene, in Viewport view, float width, float s, Rendering.TextCache labels)
    {
        Vector2 mouse = Barotrauma.PlayerInput.MousePosition;
        HazardZone? hovered = null;
        float hoveredRadius = float.MaxValue;
        for (int n = 0; n < scene.Hazards.Count; n++)
        {
            HazardZone zone = scene.Hazards[n];
            Vector2 center = view.ToScreen(zone.Position);
            float radius = zone.Radius * view.Scale;
            if (radius < 2f || !view.Contains(center) && Vector2.Distance(center, view.ScreenCenter) - radius > view.HalfSize.Length())
            {
                continue;
            }
            if (view.Contains(mouse) && Vector2.DistanceSquared(mouse, center) < radius * radius && radius < hoveredRadius)
            {
                hovered = zone;
                hoveredRadius = radius;
            }
            if (zone.Kind is HazardKind.Spores or HazardKind.Gas)
            {
                DrawSporeCloud(sb, view, center, radius, s, zone.Active ? 0.5f : 0.28f, HazardColor(zone.Kind));
            }
            if (zone.Kind != HazardKind.Current)
            {
                float alpha = (zone.Active ? 0.6f : 0.3f) * (radius > view.Radius * 2f ? 0.6f : 1f);
                Color color = HazardColor(zone.Kind) * alpha;
                int segments = radius > 30f ? 48 : 16;
                int step = zone.Kind == HazardKind.Web ? 3 : 2; // webs dotted, the rest dashed
                for (int i = 0; i < segments; i += step)
                {
                    float a0 = MathHelper.TwoPi * i / segments, a1 = MathHelper.TwoPi * (i + 1) / segments;
                    Vector2 p0 = center + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * radius;
                    Vector2 p1 = center + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * radius;
                    if (view.ClipSegment(ref p0, ref p1))
                    {
                        Rendering.Draw.Line(sb, p0, p1, color, width, shadow: false);
                    }
                }
            }
            if (zone.Kind is HazardKind.Current or HazardKind.Vent && zone.Force.LengthSquared() > 1e-4f && view.Contains(center))
            {
                Vector2 direction = Vector2.Normalize(new Vector2(zone.Force.X, -zone.Force.Y));
                Color flow = HazardColor(zone.Kind) * (zone.Kind == HazardKind.Vent ? 0.7f : 0.55f);
                float step = MathF.Min(radius * 0.25f, 9f * s);
                for (int i = -1; i <= 1; i++)
                {
                    Rendering.Draw.Chevron(sb, center + direction * (step * i), direction, 4f * s, flow, width, shadow: false);
                }
            }
        }
        if (hovered is { } zoneUnder)
        {
            string name = Localization.Texts.Get(zoneUnder.Kind switch
            {
                HazardKind.Current => "hazard.current",
                HazardKind.Web => "hazard.web",
                HazardKind.Vent => "hazard.vent",
                HazardKind.Spores => "hazard.spores",
                HazardKind.Gas => "hazard.gas",
                _ => "hazard.damage",
            });
            Rendering.Draw.Text(sb, Barotrauma.GUIStyle.SmallFont, name, mouse + new Vector2(12f * s, -4f * s), HazardColor(zoneUnder.Kind), new Vector2(0f, 1f), labels.Measure(name));
        }
    }

    /// <summary>
    /// Contamination or gas as a cloud: specks in its colour on a staggered grid inside the zone, fixed to the zone (they do not slide
    /// as the picture moves) and clipped to the display. The grid coarsens on a huge zone, so the count stays bounded.
    /// </summary>
    private static void DrawSporeCloud(SpriteBatch sb, in Viewport view, Vector2 center, float radius, float s, float alpha, Color tint)
    {
        Vector2 lo = Vector2.Max(center - new Vector2(radius), view.ScreenCenter - view.HalfSize);
        Vector2 hi = Vector2.Min(center + new Vector2(radius), view.ScreenCenter + view.HalfSize);
        if (hi.X <= lo.X || hi.Y <= lo.Y)
        {
            return;
        }
        float step = MathF.Max(12f * s, MathF.Sqrt((hi.X - lo.X) * (hi.Y - lo.Y) / 1500f));
        float pulse = 0.8f + 0.2f * MathF.Sin((float)Barotrauma.Timing.TotalTime * 2f);
        Color color = tint * (alpha * pulse);
        float limit = radius * radius;
        int row = (int)MathF.Floor((lo.Y - center.Y) / step);
        for (float y = center.Y + row * step; y <= hi.Y; y += step, row++)
        {
            float x = center.X + ((row & 1) == 0 ? 0f : step * 0.5f) + MathF.Floor((lo.X - center.X) / step) * step;
            for (; x <= hi.X; x += step)
            {
                Vector2 point = new(x, y);
                if (Vector2.DistanceSquared(point, center) <= limit && view.Contains(point))
                {
                    Rendering.Draw.Dot(sb, point, 1.6f * s, color, shadow: false);
                }
            }
        }
    }

    private static Color HazardColor(HazardKind kind) => kind switch
    {
        HazardKind.Current => Theme.Current,
        HazardKind.Web => Theme.Web,
        HazardKind.Vent => Theme.Vent,
        HazardKind.Spores => Theme.Spores,
        HazardKind.Gas => Theme.Gas,
        _ => Theme.Hazard,
    };

    /// <summary>
    /// Hostile submarines, always marked (they are the few things a sonar is watched for): a diamond at the hull's centre
    /// with name and distance under it; outside the display, a chevron on its edge pointing at it, with the distance.
    /// </summary>
    private static void DrawHostileSubmarines(SpriteBatch sb, TacticalScene scene, in Viewport view, float width, float s, Rendering.TextCache labels, string metres)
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
                    Rendering.Draw.Diamond(sb, point, 6f * s, Theme.Hostile, width * 1.4f);
                    Rendering.Draw.Dot(sb, point, 2.5f * s, Theme.Hostile);
                }
                Vector2 nameSize = labels.Measure(outline.Name);
                Vector2 below = hullVisible
                    ? new Vector2(point.X, MathF.Max(hullA.Y, hullB.Y) + 4f * s)
                    : point + new Vector2(0f, 9f * s);
                Rendering.Draw.Text(sb, Barotrauma.GUIStyle.SmallFont, outline.Name, below, Theme.Hostile, new Vector2(0.5f, 0f), nameSize);
                Rendering.Draw.Text(sb, Barotrauma.GUIStyle.SmallFont, distance, below + new Vector2(0f, nameSize.Y), Theme.Ink * 0.85f, new Vector2(0.5f, 0f), distanceSize);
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
                Rendering.Draw.Chevron(sb, edge, direction, 9f * s, Theme.Hostile, width * 1.6f);
                // Past the chevron, by the text's own half extent along the pointing direction (a wide number at a side edge
                // sat on top of it with a fixed offset).
                float reach = (MathF.Abs(direction.X) * distanceSize.X + MathF.Abs(direction.Y) * distanceSize.Y) / 2f + 13f * s;
                Rendering.Draw.Text(sb, Barotrauma.GUIStyle.SmallFont, distance, edge - direction * reach, Theme.Hostile, new Vector2(0.5f, 0.5f), distanceSize);
            }
        }
    }

    private static void DrawRooms(SpriteBatch sb, TacticalScene scene, in Viewport view, float width)
    {
        for (int i = 0; i < scene.Rooms.Count; i++)
        {
            Room room = scene.Rooms[i];
            Vector2 a = view.ToScreen(room.Min), b = view.ToScreen(room.Max);
            Vector2 min = Vector2.Min(a, b), max = Vector2.Max(a, b);
            if (!view.Contains((min + max) / 2f) || max.X - min.X < 2f)
            {
                continue;
            }
            if (room.WaterFraction > 0.02f)
            {
                // Fills are not clipped by the line clipper: bound them to the viewport.
                float top = max.Y - (max.Y - min.Y) * room.WaterFraction;
                Vector2 fillMin = Vector2.Max(new Vector2(min.X, top), view.ScreenCenter - view.HalfSize);
                Vector2 fillMax = Vector2.Min(max, view.ScreenCenter + view.HalfSize);
                if (fillMax.X > fillMin.X && fillMax.Y > fillMin.Y)
                {
                    Rendering.Draw.Fill(sb, fillMin, fillMax, Theme.Water * 0.42f);
                    if (top >= fillMin.Y && top <= fillMax.Y)
                    {
                        Rendering.Draw.Line(sb, new Vector2(fillMin.X, top), new Vector2(fillMax.X, top), Theme.Water * 0.95f, width, shadow: false);
                    }
                }
            }
            Color edge = room.OnFire ? Theme.Hostile * 0.9f : room.IsCurrent ? Theme.Ink * 0.75f : Theme.Ink * 0.32f;
            Line(sb, view, min, new Vector2(max.X, min.Y), edge, width);
            Line(sb, view, new Vector2(max.X, min.Y), max, edge, width);
            Line(sb, view, max, new Vector2(min.X, max.Y), edge, width);
            Line(sb, view, new Vector2(min.X, max.Y), min, edge, width);
        }
    }

    /// <summary>
    /// The status monitor's picture for a mechanic: damaged wall sections from amber to red by damage, openings to the sea
    /// in red with a ring that keeps them visible at long range, openings between rooms in amber; with the rooms, broken
    /// doors in red and closed ones as a light bar. Small marks are widened to stay visible.
    /// </summary>
    private static void DrawDamage(SpriteBatch sb, TacticalScene scene, in Viewport view, float width, float s, bool withDoors)
    {
        float least = 2.5f * s;
        for (int i = 0; i < scene.WallDamage.Count; i++)
        {
            WallDamage damage = scene.WallDamage[i];
            // Damage is amber to orange, never the hostile red: it must not read as an enemy on the map.
            Color color = Color.Lerp(Theme.Lock, Theme.Vent, damage.Fraction) * (0.45f + 0.5f * damage.Fraction);
            FillAtLeast(sb, view, damage.Min, damage.Max, least, color);
        }
        if (withDoors)
        {
            for (int i = 0; i < scene.Doors.Count; i++)
            {
                DoorMark door = scene.Doors[i];
                Color color = door.State switch
                {
                    DoorState.Broken => Theme.Vent,
                    DoorState.Closed => Theme.Ink * 0.55f,
                    _ => Theme.Ink * 0.15f,
                };
                FillAtLeast(sb, view, door.Min, door.Max, 1.5f * s, color);
            }
        }
        for (int i = 0; i < scene.Breaches.Count; i++)
        {
            Breach breach = scene.Breaches[i];
            // An opening to the sea: orange with a water-blue cross over it (a leak), unlike any contact mark.
            Color color = (breach.Outer ? Theme.Vent : Theme.Lock) * (0.6f + 0.4f * breach.Open);
            Vector2 center = FillAtLeast(sb, view, breach.Min, breach.Max, 3f * s, color);
            if (breach.Outer && view.Contains(center))
            {
                float arm = 4f * s;
                Rendering.Draw.Line(sb, center - new Vector2(arm), center + new Vector2(arm), Theme.Water, width * 1.3f);
                Rendering.Draw.Line(sb, center + new Vector2(-arm, arm), center + new Vector2(arm, -arm), Theme.Water, width * 1.3f);
            }
        }
    }

    /// <summary>Fills a world rectangle, widened to <paramref name="least"/> pixels a side, clipped to the viewport.</summary>
    private static Vector2 FillAtLeast(SpriteBatch sb, in Viewport view, Vector2 worldMin, Vector2 worldMax, float least, Color color)
    {
        Vector2 a = view.ToScreen(worldMin), b = view.ToScreen(worldMax);
        Vector2 center = (a + b) / 2f;
        Vector2 half = Vector2.Max(Vector2.Max(a, b) - center, new Vector2(least / 2f));
        Vector2 min = Vector2.Max(center - half, view.ScreenCenter - view.HalfSize);
        Vector2 max = Vector2.Min(center + half, view.ScreenCenter + view.HalfSize);
        if (max.X > min.X && max.Y > min.Y)
        {
            Rendering.Draw.Fill(sb, min, max, color);
        }
        return center;
    }

    private static void DrawOutlines(SpriteBatch sb, TacticalScene scene, in Viewport view, float width)
    {
        IReadOnlyList<Vector2> points = scene.OutlinePoints;
        for (int n = 0; n < scene.Outlines.Count; n++)
        {
            Outline outline = scene.Outlines[n];
            Color color = OutlineColor(outline) * (outline.IsOwn ? 0.85f : outline.Kind == SubmarineKind.Wreck ? 0.65f : 0.9f);
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 a = view.ToScreen(points[outline.Start + i]);
                Vector2 b = view.ToScreen(points[outline.Start + (i + 1) % outline.Count]);
                if (view.ClipSegment(ref a, ref b))
                {
                    Rendering.Draw.Line(sb, a, b, color, width);
                }
            }
        }
    }

    /// <summary>Name and distance of the submarine under the mouse (quiet by default: labels only on hover).</summary>
    private static void DrawHoveredLabel(SpriteBatch sb, TacticalScene scene, in Viewport view, float s, Rendering.TextCache labels, string metres, bool hostileLabelled)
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
            Rendering.Draw.Text(sb, Barotrauma.GUIStyle.SmallFont, outline.Name, anchor - new Vector2(0f, distanceSize.Y), color, new Vector2(0.5f, 1f), nameSize);
            Rendering.Draw.Text(sb, Barotrauma.GUIStyle.SmallFont, distance, anchor, Theme.Ink * 0.8f, new Vector2(0.5f, 1f), distanceSize);
            return;
        }
    }

    /// <summary>
    /// Mission objectives: a diamond in view, a small one on the edge outside it. The two nearest in view carry their
    /// label and distance; any other shows them under the cursor.
    /// </summary>
    private static void DrawObjectives(SpriteBatch sb, TacticalScene scene, in Viewport view, float width, float s, Rendering.TextCache labels, string metres)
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
                Rendering.Draw.Diamond(sb, edge, 3.5f * s, objective.Exact ? Tint(objective) * 0.8f : Theme.Ink * 0.6f, width);
                continue;
            }
            // The visor's own finds in gold, with a dot: where the item really is, not the mission's hint.
            Rendering.Draw.Diamond(sb, point, 5f * s, objective.Exact ? Tint(objective) : Theme.Ink * 0.9f, width);
            if (objective.Exact)
            {
                Rendering.Draw.Dot(sb, point, 1.6f * s, Tint(objective), shadow: false);
            }
            if (i != first && i != second && Vector2.DistanceSquared(mouse, point) > 100f * s * s || string.IsNullOrEmpty(objective.Label))
            {
                continue;
            }
            Vector2 nameSize = labels.Measure(objective.Label);
            var (distance, distanceSize) = labels.Number(metres, (int)MathF.Round(Vector2.Distance(objective.Position, scene.Focus) / 100f));
            Vector2 below = point + new Vector2(0f, 7f * s);
            Rendering.Draw.Text(sb, Barotrauma.GUIStyle.SmallFont, objective.Label, below, objective.Exact ? Tint(objective) : Theme.Ink * 0.85f, new Vector2(0.5f, 0f), nameSize);
            Rendering.Draw.Text(sb, Barotrauma.GUIStyle.SmallFont, distance, below + new Vector2(0f, nameSize.Y), Theme.Ink * 0.6f, new Vector2(0.5f, 0f), distanceSize);
        }
    }

    /// <summary>A located target's colour (its kind's), gold when it has none.</summary>
    private static Color Tint(in Objective objective) => objective.Tint == default ? Theme.Lock : objective.Tint;

    /// <summary>A small, faint skull where a human body lies: a round cranium, two eye sockets, a jaw.</summary>
    private static void DrawCorpses(SpriteBatch sb, TacticalScene scene, in Viewport view, float width, float s)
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
            Rendering.Draw.Ring(sb, cranium, 3.2f * s, color, width * 0.8f, 12);
            Rendering.Draw.Dot(sb, cranium + new Vector2(-1.2f * s, 0.3f * s), 0.9f * s, color, shadow: false);
            Rendering.Draw.Dot(sb, cranium + new Vector2(1.2f * s, 0.3f * s), 0.9f * s, color, shadow: false);
            Rendering.Draw.Line(sb, at + new Vector2(-1.5f * s, 2.9f * s), at + new Vector2(1.5f * s, 2.9f * s), color, width * 0.8f, shadow: false);
        }
    }

    private static Color OutlineColor(in Outline outline) => outline.IsOwn ? Theme.Friendly
        : outline.Relation == Relation.Neutral && outline.Kind == SubmarineKind.Wreck ? Theme.Wreck
        : ColorOf(outline.Relation);

    private static void DrawContacts(SpriteBatch sb, TacticalScene scene, in Viewport view, float width, float s, bool selfMarker)
    {
        for (int i = 0; i < scene.Contacts.Count; i++)
        {
            Contact contact = scene.Contacts[i];
            Vector2 point = view.ToScreen(contact.Position);
            if (!view.Contains(point))
            {
                continue;
            }
            if (contact.IsSelf)
            {
                if (selfMarker)
                {
                    // You: a cyan dot in a ring, with a slow pulse growing out of it, so it is found at a glance.
                    float pulse = (float)(Barotrauma.Timing.TotalTime % 1.6) / 1.6f;
                    Rendering.Draw.Ring(sb, point, (6f + 8f * pulse) * s, Theme.Self * (0.6f * (1f - pulse)), width, 20);
                    Rendering.Draw.Ring(sb, point, 6f * s, Theme.Self, width * 1.3f, 20);
                    Rendering.Draw.Dot(sb, point, 4f * s, Theme.Self);
                }
                continue;
            }
            Color color = ColorOf(contact.Relation);
            if (contact.Kind == ContactKind.Human)
            {
                if (contact.Relation == Relation.Hostile)
                {
                    Rendering.Draw.Diamond(sb, point, 4f * s, color, width);
                }
                else
                {
                    Rendering.Draw.Dot(sb, point, 3.5f * s, color * 0.9f);
                }
            }
            else
            {
                float radius = Math.Clamp(contact.Extent * view.Scale, 3f * s, 40f * s);
                Rendering.Draw.Ring(sb, point, radius, color * (contact.Relation == Relation.Hostile ? 0.95f : 0.6f), width, radius > 12f ? 32 : 16);
            }
        }
    }

    private static void Line(SpriteBatch sb, in Viewport view, Vector2 a, Vector2 b, Color color, float width)
    {
        if (view.ClipSegment(ref a, ref b))
        {
            Rendering.Draw.Line(sb, a, b, color, width, shadow: false);
        }
    }

    public static Color ColorOf(Relation relation) => relation switch
    {
        Relation.Hostile => Theme.Hostile,
        Relation.Friendly => Theme.Friendly,
        _ => Theme.Neutral,
    };
}
