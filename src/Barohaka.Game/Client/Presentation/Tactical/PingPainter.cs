using Barohaka.Client.World;
using Barohaka.Core.World;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Presentation.Tactical;

/// <summary>
/// Sonar pings on the map (<see cref="SonarPings"/>; not on the sonar's display, where the game draws its own): one faint wave moving evenly out to the sonar's range, fainter as
/// the ping weakens and outside a directional ping's cone, that passes around the rooms it cannot reach (no line inside a
/// room) and through the water it does; that water glowing a moment as the wave passes it.
/// </summary>
internal sealed class PingPainter(Pen pen)
{
    private const int Segments = 96;

    /// <summary>The wave's opacity at the sonar, the exposed water's fill and its surface's at full glow.</summary>
    public const float WaveAlpha = 0.4f, FillAlpha = 0.16f, SurfaceAlpha = 0.55f;

    private readonly List<Hull> crossed = [];

    public void Draw(SpriteBatch sb, SonarPings pings, in Viewport view, float width)
    {
        double now = Timing.TotalTime;
        foreach (SonarPings.Ping ping in pings.All)
        {
            if (!ping.Shown(now))
            {
                continue;
            }
            foreach (ExposedWater water in ping.Water)
            {
                float glow = SonarPings.Glow(ping, water, now);
                if (glow <= 0f)
                {
                    continue;
                }
                var (min, max) = SonarPings.Band(water);
                Vector2 a = view.ToScreen(new Vector2(min.X, max.Y)), b = view.ToScreen(new Vector2(max.X, min.Y));
                if (view.Contains((a + b) / 2f))
                {
                    Water(pen, sb, Inside(view, a), Inside(view, b), glow, width);
                }
            }
            if (ping.Age(now) <= SonarPingRules.WaveSeconds)
            {
                Wave(sb, ping, SonarPingRules.Front(ping.Age(now), ping.Range), view, width);
            }
        }
    }

    /// <summary>Exposed water between its surface's left end and its floor's right end, on screen: a faint fill under a brighter surface.</summary>
    private static void Water(Pen pen, SpriteBatch sb, Vector2 surfaceLeft, Vector2 floorRight, float glow, float width)
    {
        pen.Fill(sb, surfaceLeft, floorRight, Theme.Readout * (FillAlpha * glow));
        pen.Line(sb, surfaceLeft, new Vector2(floorRight.X, surfaceLeft.Y), Theme.Readout * (SurfaceAlpha * glow), width, shadow: false);
    }

    private void Wave(SpriteBatch sb, SonarPings.Ping ping, float front, in Viewport view, float width)
    {
        float strength = SonarPingRules.Strength(front, ping.Range);
        if (front < 1f || strength <= 0f)
        {
            return;
        }
        // The rooms the wave front passes through now: only those can hide a piece of it.
        crossed.Clear();
        foreach (Hull hull in Hull.HullList)
        {
            if (!hull.Removed && Crosses(hull.WorldRect, ping.At, front))
            {
                crossed.Add(hull);
            }
        }
        float step = MathHelper.TwoPi / Segments;
        Vector2 from = ping.At + new Vector2(front, 0f);
        for (int i = 1; i <= Segments; i++)
        {
            Vector2 to = ping.At + front * new Vector2(MathF.Cos(i * step), MathF.Sin(i * step));
            Vector2 middle = (from + to) / 2f;
            if (Open(ping, middle))
            {
                Vector2 a = view.ToScreen(from), b = view.ToScreen(to);
                if (view.ClipSegment(ref a, ref b))
                {
                    pen.Line(sb, a, b, Theme.Readout * (WaveAlpha * strength * ping.Toward(middle)), width, shadow: false);
                }
            }
            from = to;
        }
    }

    /// <summary>The wave shows at a point in the sea or in water it reaches, not in a room it cannot reach.</summary>
    private bool Open(SonarPings.Ping ping, Vector2 at)
    {
        foreach (Hull hull in crossed)
        {
            if (!Within(hull.WorldRect, at))
            {
                continue;
            }
            foreach (ExposedWater water in ping.Water)
            {
                if (water.Room != hull)
                {
                    continue;
                }
                var (min, max) = SonarPings.Band(water);
                if (at.Y >= min.Y && at.Y <= max.Y)
                {
                    return true;
                }
            }
            return false;
        }
        return true;
    }

    private static bool Within(Rectangle r, Vector2 at) => at.X >= r.X && at.X <= r.Right && at.Y <= r.Y && at.Y >= r.Y - r.Height;

    /// <summary>Whether a circle's line passes through the rectangle (world, Y up): its nearest point inside the circle, its farthest outside.</summary>
    private static bool Crosses(Rectangle r, Vector2 center, float radius)
    {
        float nearX = Math.Clamp(center.X, r.X, r.Right) - center.X, nearY = Math.Clamp(center.Y, r.Y - r.Height, r.Y) - center.Y;
        float farX = MathF.Max(MathF.Abs(r.X - center.X), MathF.Abs(r.Right - center.X)), farY = MathF.Max(MathF.Abs(r.Y - center.Y), MathF.Abs(r.Y - r.Height - center.Y));
        float r2 = radius * radius;
        return nearX * nearX + nearY * nearY <= r2 && farX * farX + farY * farY >= r2;
    }

    /// <summary>A point pulled inside the view's box (a band on a circular display's edge spills a little at most).</summary>
    private static Vector2 Inside(in Viewport view, Vector2 point) =>
        Vector2.Clamp(point, view.ScreenCenter - view.HalfSize, view.ScreenCenter + view.HalfSize);
}
