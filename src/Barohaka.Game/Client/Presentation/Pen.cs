using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Presentation;

/// <summary>
/// Allocation-free primitives drawn with the game's white texture in an already-open sprite batch. One pen per runtime:
/// its render parameters (<see cref="Scale"/>, <see cref="Opacity"/>) are set every frame, and disposing of it releases
/// the disc texture. Every stroke can carry a one-pixel
/// shadow underlay so marks stay legible over bright water and explosions. Colours go to the batch as they are: the game's
/// batches, the sonar's included, blend non-premultiplied (MonoGame's SpriteBatch.Begin defaults to it in the game's build).
/// </summary>
internal sealed class Pen : IDisposable
{
    private const int CircleSegments = 48;
    private static readonly Vector2[] UnitCircle = BuildCircle();

    private static Vector2[] BuildCircle()
    {
        var points = new Vector2[CircleSegments + 1];
        for (int i = 0; i <= CircleSegments; i++)
        {
            float angle = MathHelper.TwoPi * i / CircleSegments;
            points[i] = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        }
        return points;
    }

    /// <summary>UI scale for overlay marks: the game's HUD scale times the player's overlay scale.</summary>
    public float Scale { get; set; } = 1f;

    /// <summary>Global opacity for overlay marks.</summary>
    public float Opacity { get; set; } = 1f;

    /// <summary>Side of the disc texture, pixels: enough for a smooth edge on the largest disc a map draws.</summary>
    private const int DiscSize = 64;

    // Created on first use on the main thread (the draw), released by Reset: a bounded cache owned by the runtime.
    private Texture2D? disc;

    /// <summary>Releases the disc texture (runtime stop).</summary>
    public void Dispose()
    {
        disc?.Dispose();
        disc = null;
    }

    /// <summary>A solid round disc with a one-pixel soft edge, for bodies and specks that must read as round.</summary>
    public void Disc(SpriteBatch sb, Vector2 center, float radius, Color color)
    {
        if (radius <= 0.25f)
        {
            return;
        }
        Texture2D texture = disc ??= BuildDisc(sb.GraphicsDevice);
        sb.Draw(texture, center, null, color * Opacity, 0f, new Vector2(DiscSize / 2f), radius * 2f / DiscSize, SpriteEffects.None, 0f);
    }

    /// <summary>A rectangle of <paramref name="size"/> centred on <paramref name="center"/>, turned by <paramref name="rotation"/> (screen, clockwise).</summary>
    public void Box(SpriteBatch sb, Vector2 center, Vector2 size, float rotation, Color color) =>
        sb.Draw(GUI.WhiteTexture, center, null, color * Opacity, rotation, new Vector2(0.5f), size, SpriteEffects.None, 0f);

    private static Texture2D BuildDisc(GraphicsDevice graphics)
    {
        var pixels = new Color[DiscSize * DiscSize];
        float radius = DiscSize / 2f;
        for (int y = 0; y < DiscSize; y++)
        {
            for (int x = 0; x < DiscSize; x++)
            {
                float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(radius));
                pixels[y * DiscSize + x] = Color.White * Math.Clamp(radius - distance, 0f, 1f);
            }
        }
        var texture = new Texture2D(graphics, DiscSize, DiscSize);
        texture.SetData(pixels);
        return texture;
    }

    public void Line(SpriteBatch sb, Vector2 a, Vector2 b, Color color, float width, bool shadow = true)
    {
        Vector2 delta = b - a;
        float length = delta.Length();
        if (length < 0.5f)
        {
            return;
        }
        float angle = MathF.Atan2(delta.Y, delta.X);
        if (shadow)
        {
            Segment(sb, a + Vector2.One, angle, length, Theme.Shadow * (Theme.ShadowAlpha * Opacity * color.A / 255f), width);
        }
        Segment(sb, a, angle, length, color * Opacity, width);
    }

    private void Segment(SpriteBatch sb, Vector2 start, float angle, float length, Color color, float width) =>
        sb.Draw(GUI.WhiteTexture, start, null, color, angle, new Vector2(0f, 0.5f), new Vector2(length, width), SpriteEffects.None, 0f);

    /// <summary>A solid axis-aligned rectangle (panel backdrops, water levels).</summary>
    public void Fill(SpriteBatch sb, Vector2 min, Vector2 max, Color color) =>
        sb.Draw(GUI.WhiteTexture, min, null, color * Opacity, 0f, Vector2.Zero, max - min, SpriteEffects.None, 0f);

    public void Dashed(SpriteBatch sb, Vector2 a, Vector2 b, Color color, float width, float dash, float gap, float phase = 0f)
    {
        Vector2 delta = b - a;
        float length = delta.Length();
        if (length < 1f)
        {
            return;
        }
        Vector2 direction = delta / length;
        float period = dash + gap;
        // Only the stretch on screen is walked (a turret's path runs hundreds of metres off it), the dash pattern kept.
        if (!OnScreen(a, delta, out float from, out float to))
        {
            return;
        }
        from *= length;
        to *= length;
        float first = -(phase % period);
        first += MathF.Floor((from - first) / period) * period;
        for (float s = first; s < to; s += period)
        {
            float start = MathF.Max(s, 0f);
            float end = MathF.Min(s + dash, length);
            if (end > start)
            {
                Line(sb, a + direction * start, a + direction * end, color, width);
            }
        }
    }

    /// <summary>The part of a + t·delta (t in 0..1) on the screen, with a small margin (Liang–Barsky); false when none is.</summary>
    private static bool OnScreen(Vector2 a, Vector2 delta, out float from, out float to)
    {
        const float Margin = 16f;
        from = 0f;
        to = 1f;
        Span<float> p = stackalloc float[] { -delta.X, delta.X, -delta.Y, delta.Y };
        Span<float> q = stackalloc float[] { a.X + Margin, GameMain.GraphicsWidth + Margin - a.X, a.Y + Margin, GameMain.GraphicsHeight + Margin - a.Y };
        for (int i = 0; i < 4; i++)
        {
            if (MathF.Abs(p[i]) < 1e-6f)
            {
                if (q[i] < 0f)
                {
                    return false;
                }
                continue;
            }
            float t = q[i] / p[i];
            if (p[i] < 0f)
            {
                from = MathF.Max(from, t);
            }
            else
            {
                to = MathF.Min(to, t);
            }
        }
        return from < to;
    }

    public void Ring(SpriteBatch sb, Vector2 center, float radius, Color color, float width, int segments = 32)
    {
        segments = Math.Clamp(segments, 8, CircleSegments);
        int step = CircleSegments / segments;
        for (int i = 0; i < CircleSegments; i += step)
        {
            int next = Math.Min(i + step, CircleSegments);
            Line(sb, center + UnitCircle[i] * radius, center + UnitCircle[next] * radius, color, width);
        }
    }

    /// <summary>Arc from <paramref name="start"/> radians sweeping <paramref name="sweep"/> radians (screen space, Y down).</summary>
    public void Arc(SpriteBatch sb, Vector2 center, float radius, float start, float sweep, Color color, float width, int segments = 16)
    {
        Vector2 previous = center + new Vector2(MathF.Cos(start), MathF.Sin(start)) * radius;
        for (int i = 1; i <= segments; i++)
        {
            float angle = start + sweep * i / segments;
            Vector2 point = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
            Line(sb, previous, point, color, width);
            previous = point;
        }
    }

    /// <summary>Four L-shaped corners around a rectangle; <paramref name="corner"/> is the leg length.</summary>
    public void Brackets(SpriteBatch sb, Vector2 min, Vector2 max, float corner, Color color, float width)
    {
        float legX = MathF.Min(corner, (max.X - min.X) / 2f);
        float legY = MathF.Min(corner, (max.Y - min.Y) / 2f);
        Line(sb, min, new Vector2(min.X + legX, min.Y), color, width);
        Line(sb, min, new Vector2(min.X, min.Y + legY), color, width);
        Line(sb, new Vector2(max.X, min.Y), new Vector2(max.X - legX, min.Y), color, width);
        Line(sb, new Vector2(max.X, min.Y), new Vector2(max.X, min.Y + legY), color, width);
        Line(sb, new Vector2(min.X, max.Y), new Vector2(min.X + legX, max.Y), color, width);
        Line(sb, new Vector2(min.X, max.Y), new Vector2(min.X, max.Y - legY), color, width);
        Line(sb, max, new Vector2(max.X - legX, max.Y), color, width);
        Line(sb, max, new Vector2(max.X, max.Y - legY), color, width);
    }

    /// <summary>Marks that share one label, joined: a bar at <paramref name="barY"/> across <paramref name="points"/>, a tooth down to each.</summary>
    public void Comb(SpriteBatch sb, ReadOnlySpan<Vector2> points, float barY, Color color, float width)
    {
        float left = float.MaxValue, right = float.MinValue;
        foreach (Vector2 point in points)
        {
            left = MathF.Min(left, point.X);
            right = MathF.Max(right, point.X);
            Line(sb, new Vector2(point.X, barY), point, color, width);
        }
        if (right > left)
        {
            Line(sb, new Vector2(left, barY), new Vector2(right, barY), color, width);
        }
    }

    public void Diamond(SpriteBatch sb, Vector2 center, float size, Color color, float width)
    {
        Vector2 up = new(0f, -size), right = new(size, 0f);
        Line(sb, center + up, center + right, color, width);
        Line(sb, center + right, center - up, color, width);
        Line(sb, center - up, center - right, color, width);
        Line(sb, center - right, center + up, color, width);
    }

    /// <summary>A solid square dot.</summary>
    public void Dot(SpriteBatch sb, Vector2 center, float size, Color color, bool shadow = true)
    {
        if (shadow)
        {
            sb.Draw(GUI.WhiteTexture, center + Vector2.One, null, Theme.Shadow * (Theme.ShadowAlpha * Opacity * color.A / 255f), 0f, new Vector2(0.5f), size, SpriteEffects.None, 0f);
        }
        sb.Draw(GUI.WhiteTexture, center, null, color * Opacity, 0f, new Vector2(0.5f), size, SpriteEffects.None, 0f);
    }

    /// <summary>A chevron pointing along <paramref name="direction"/> (unit, screen space).</summary>
    public void Chevron(SpriteBatch sb, Vector2 tip, Vector2 direction, float size, Color color, float width, bool shadow = true)
    {
        Vector2 back = -direction * size;
        Vector2 side = new Vector2(-direction.Y, direction.X) * (size * 0.6f);
        Line(sb, tip + back + side, tip, color, width, shadow);
        Line(sb, tip + back - side, tip, color, width, shadow);
    }

    /// <summary>A warning triangle with a centre dot.</summary>
    public void Warning(SpriteBatch sb, Vector2 at, float size, Color color, float width)
    {
        Vector2 top = at + new Vector2(0f, -size), left = at + new Vector2(-size * 0.9f, size * 0.6f), right = at + new Vector2(size * 0.9f, size * 0.6f);
        Line(sb, top, left, color, width);
        Line(sb, left, right, color, width);
        Line(sb, right, top, color, width);
        Dot(sb, at + new Vector2(0f, size * 0.15f), MathF.Max(2f, size * 0.25f), color, shadow: false);
    }

    /// <summary>Text with a one-pixel shadow. <paramref name="anchor"/> (0..1, 0..1) picks the reference point inside the text box.</summary>
    public void Text(SpriteBatch sb, GUIFont font, string text, Vector2 position, Color color, Vector2 anchor, Vector2 size)
    {
        Vector2 origin = new(MathF.Round(position.X - size.X * anchor.X), MathF.Round(position.Y - size.Y * anchor.Y));
        font.DrawString(sb, text, origin + Vector2.One, Theme.Shadow * (Theme.ShadowAlpha * Opacity * color.A / 255f));
        font.DrawString(sb, text, origin, color * Opacity);
    }

    /// <summary>Cubic ease-out, 0..1.</summary>
    public static float EaseOut(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        float inverse = 1f - t;
        return 1f - inverse * inverse * inverse;
    }
}
