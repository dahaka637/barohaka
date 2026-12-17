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

namespace Barohaka.Client.Presentation.Tactical;

/// <summary>
/// The level's zones on the maps and the sonar, quiet and alive:
/// <list type="bullet">
/// <item>contamination and gas: a faint edge, with specks that drift up and fade inside it (<see cref="Drift.Spore"/>);</item>
/// <item>currents: a faint edge, with ripples running with the flow over the whole zone, fading toward its rim;</item>
/// <item>webs: strands hanging from where the web holds, as the game draws it, swaying a little;</item>
/// <item>vents and harmful zones: a dashed edge, a vent's push as chevrons.</item>
/// </list>
/// The zone under the cursor is named.
/// </summary>
internal sealed class HazardRenderer(Pen pen, Texts texts)
{
    /// <summary>How fast ripples run on screen, pixels a second at UI scale 1.</summary>
    private const float RippleSpeed = 14f;

    public void Draw(SpriteBatch sb, HazardReader zones, in Viewport view, float width, float s, TextCache labels)
    {
        double time = Barotrauma.Timing.TotalTime;
        Vector2 mouse = Barotrauma.PlayerInput.MousePosition;
        HazardZone? hovered = null;
        float hoveredRadius = float.MaxValue;
        for (int n = 0; n < zones.Zones.Count; n++)
        {
            HazardZone zone = zones.Zones[n];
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
            Color tint = ColorOf(zone.Kind);
            switch (zone.Kind)
            {
                case HazardKind.Web:
                    break; // drawn as strands below
                case HazardKind.Spores or HazardKind.Gas:
                    Edge(sb, view, center, radius, tint * (zone.Active ? 0.4f : 0.22f), width, 2);
                    Specks(sb, view, center, radius, Seed(zone.Position), time, tint * (zone.Active ? 0.5f : 0.34f), s);
                    break;
                case HazardKind.Current:
                    Edge(sb, view, center, radius, tint * 0.16f, width, 3);
                    Ripples(sb, view, center, radius, zone.Force, time, tint * (zone.Active ? 0.6f : 0.45f), width, s);
                    break;
                default:
                    Edge(sb, view, center, radius, tint * ((zone.Active ? 0.6f : 0.3f) * (radius > view.Radius * 2f ? 0.6f : 1f)), width, 2);
                    if (zone.Kind == HazardKind.Vent && zone.Force.LengthSquared() > 1e-4f && view.Contains(center))
                    {
                        Vector2 direction = Vector2.Normalize(new Vector2(zone.Force.X, -zone.Force.Y));
                        float step = MathF.Min(radius * 0.25f, 9f * s);
                        for (int i = -1; i <= 1; i++)
                        {
                            pen.Chevron(sb, center + direction * (step * i), direction, 4f * s, tint * 0.7f, width, shadow: false);
                        }
                    }
                    break;
            }
        }
        for (int i = 0; i < zones.Webs.Count; i++)
        {
            Web(sb, view, zones.Webs[i], i, time, width, s);
        }
        if (hovered is { } zoneUnder)
        {
            string name = texts.Get(zoneUnder.Kind switch
            {
                HazardKind.Current => "hazard.current",
                HazardKind.Web => "hazard.web",
                HazardKind.Vent => "hazard.vent",
                HazardKind.Spores => "hazard.spores",
                HazardKind.Gas => "hazard.gas",
                _ => "hazard.damage",
            });
            pen.Text(sb, Barotrauma.GUIStyle.SmallFont, name, mouse + new Vector2(12f * s, -4f * s), ColorOf(zoneUnder.Kind), new Vector2(0f, 1f), labels.Measure(name));
        }
    }

    public Color ColorOf(HazardKind kind) => kind switch
    {
        HazardKind.Current => Theme.Current,
        HazardKind.Web => Theme.Web,
        HazardKind.Vent => Theme.Vent,
        HazardKind.Spores => Theme.Spores,
        HazardKind.Gas => Theme.Gas,
        _ => Theme.Hazard,
    };

    /// <summary>A dashed edge: of every <paramref name="step"/> arcs, one drawn.</summary>
    private void Edge(SpriteBatch sb, in Viewport view, Vector2 center, float radius, Color color, float width, int step)
    {
        int segments = radius > 30f ? 48 : 16;
        for (int i = 0; i < segments; i += step)
        {
            float a0 = MathHelper.TwoPi * i / segments, a1 = MathHelper.TwoPi * (i + 1) / segments;
            Vector2 p0 = center + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * radius;
            Vector2 p1 = center + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * radius;
            if (view.ClipSegment(ref p0, ref p1))
            {
                pen.Line(sb, p0, p1, color, width, shadow: false);
            }
        }
    }

    /// <summary>A zone's own number, from where it is, so its specks keep their places whatever the order of the zones.</summary>
    private int Seed(Vector2 position) => (int)(Drift.Hash((int)position.X, (int)position.Y) * 1_000_000f);

    /// <summary>Spores drifting inside the zone, as many as its size on screen allows, each its own place, life and size.</summary>
    private void Specks(SpriteBatch sb, in Viewport view, Vector2 center, float radius, int seed, double time, Color color, float s)
    {
        int count = Drift.SporeCount(MathF.PI * radius * radius / (s * s));
        int first = seed;
        for (int i = 0; i < count; i++)
        {
            Speck speck = Drift.Spore(first + i, time);
            Vector2 at = center + new Vector2(speck.Offset.X, speck.Offset.Y) * radius;
            if (speck.Alpha > 0.02f && view.Contains(at))
            {
                pen.Disc(sb, at, (1.1f + 0.9f * speck.Size) * s, color * speck.Alpha);
            }
        }
    }

    /// <summary>
    /// Ripples over the whole current, small tilde strokes across the flow running with it; a still current (no force)
    /// gets none.
    /// </summary>
    private void Ripples(SpriteBatch sb, in Viewport view, Vector2 center, float radius, Vector2 force, double time, Color color, float width, float s)
    {
        if (force.LengthSquared() < 1e-6f)
        {
            return;
        }
        Vector2 along = Vector2.Normalize(new Vector2(force.X, -force.Y));
        Vector2 across = new(-along.Y, along.X);
        // At least 26 px apart, and at least a quarter radius: never more than about seventy ripples in a zone.
        float spacing = MathF.Max(26f * s, radius / 4f);
        float rows = spacing * 0.7f;
        int columns = (int)MathF.Ceiling(radius / spacing) + 1, lines = (int)MathF.Ceiling(radius / rows);
        double travel = time * RippleSpeed * s / spacing;
        float length = MathF.Min(spacing * 0.45f, 18f * s), lift = 2.2f * s;
        for (int row = -lines; row <= lines; row++)
        {
            for (int column = -columns - 1; column <= columns; column++)
            {
                Ripple ripple = Drift.Wave(column, row, spacing, rows, radius, travel);
                if (ripple.Alpha <= 0.02f)
                {
                    continue;
                }
                Vector2 middle = center + along * ripple.Along + across * ripple.Across;
                if (!view.Contains(middle))
                {
                    continue;
                }
                // A tilde: four strokes over one wavelength, rising and falling across the flow.
                Vector2 start = middle - along * (length / 2f);
                Vector2 previous = start;
                for (int k = 1; k <= 4; k++)
                {
                    Vector2 next = start + along * (length * k / 4f) + across * (lift * (k == 1 ? 1f : k == 3 ? -1f : 0f));
                    Vector2 a = previous, b = next;
                    if (view.ClipSegment(ref a, ref b))
                    {
                        pen.Line(sb, a, b, color * ripple.Alpha, width * 0.9f, shadow: false);
                    }
                    previous = next;
                }
            }
        }
    }

    /// <summary>
    /// A web: five strands from where it holds, spreading as they hang, with three threads across them that sag between
    /// strands; the loose ends sway a little, as the game's webs swing. Brighter while it holds something.
    /// </summary>
    private void Web(SpriteBatch sb, in Viewport view, in WebMark web, int index, double time, float width, float s)
    {
        Vector2 top = view.ToScreen(web.Top), bottom = view.ToScreen(web.Bottom);
        Vector2 down = bottom - top;
        float length = down.Length();
        if (length < 6f * s)
        {
            return;
        }
        down /= length;
        Vector2 side = new(-down.Y, down.X);
        float spread = MathF.Max(web.HalfWidth * view.Scale * 0.8f, 3f * s);
        float sway = MathF.Sin((float)time * 1.6f + index) * spread * 0.08f;
        Color color = Theme.Web * (web.Active ? 0.85f : 0.55f);
        float thin = width * 0.8f;
        const int Strands = 5;
        Span<Vector2> ends = stackalloc Vector2[Strands];
        for (int i = 0; i < Strands; i++)
        {
            float t = i / (Strands - 1f) * 2f - 1f;
            ends[i] = bottom + side * (t * spread + sway);
            Vector2 bend = Vector2.Lerp(top, ends[i], 0.5f) + side * (t * spread * 0.12f);
            Strand(sb, view, top, bend, color, thin);
            Strand(sb, view, bend, ends[i], color, thin);
        }
        ReadOnlySpan<float> heights = [0.35f, 0.6f, 0.85f];
        foreach (float h in heights)
        {
            for (int i = 0; i + 1 < Strands; i++)
            {
                Vector2 a = Vector2.Lerp(top, ends[i], h), b = Vector2.Lerp(top, ends[i + 1], h);
                Vector2 sag = (a + b) / 2f + down * (Vector2.Distance(a, b) * 0.18f);
                Strand(sb, view, a, sag, color * 0.8f, thin);
                Strand(sb, view, sag, b, color * 0.8f, thin);
            }
        }
    }

    private void Strand(SpriteBatch sb, in Viewport view, Vector2 a, Vector2 b, Color color, float width)
    {
        if (view.ClipSegment(ref a, ref b))
        {
            pen.Line(sb, a, b, color, width, shadow: false);
        }
    }
}
