using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Core.Vision;
using Barohaka.Core.World;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Vision.Hud;

/// <summary>
/// The visor's own readouts, reserves in the layout: its panel under the game's crew and command buttons (its name, the
/// hostiles in view, the light meter as a bar of five with its word) and, standing inside a harmful zone, a pulsing
/// alert at the top with its kind.
/// </summary>
internal sealed class VisorPanel(VisionWords words)
{
    private Vector2 panelMax;

    public void Plan(HudFrame hud, int hostiles, HazardKind? inside)
    {
        float s = hud.Scale;
        Vector2 at = Origin(s);
        Vector2 title = hud.Texts.Measure(words.Title), count = hud.Texts.Number(words.Hostiles, hostiles).Size, light = hud.Texts.Measure(words.Light);
        float wordWidth = MathF.Max(hud.Texts.Measure(words.Shadow).X, MathF.Max(hud.Texts.Measure(words.Dim).X, hud.Texts.Measure(words.Lit).X));
        panelMax = at + new Vector2(MathF.Max(MathF.Max(title.X, count.X), light.X + 44f * s + wordWidth), title.Y + count.Y + 3f * s + light.Y);
        hud.Layout.Reserve(Callouts.Num(at), Callouts.Num(panelMax));
        if (inside is { } kind)
        {
            var (min, max) = AlertBox(hud, kind);
            hud.Layout.Reserve(Callouts.Num(min), Callouts.Num(max));
        }
    }

    public void Draw(SpriteBatch sb, HudFrame hud, int hostiles, float exposure, HazardKind? inside)
    {
        float s = hud.Scale;
        Vector2 at = Origin(s);
        Vector2 titleSize = hud.Texts.Measure(words.Title);
        hud.Pen.Text(sb, GUIStyle.SmallFont, words.Title, at, Theme.Readout * 0.85f, Vector2.Zero, titleSize);
        at.Y += titleSize.Y;
        var (count, countSize) = hud.Texts.Number(words.Hostiles, hostiles);
        hud.Pen.Text(sb, GUIStyle.SmallFont, count, at, hostiles > 0 ? Theme.OutlineHostile : Theme.Ink * 0.65f, Vector2.Zero, countSize);
        at.Y += countSize.Y + 3f * s;
        Vector2 lightSize = hud.Texts.Measure(words.Light);
        hud.Pen.Text(sb, GUIStyle.SmallFont, words.Light, at, Theme.Ink * 0.65f, Vector2.Zero, lightSize);
        float level = Math.Clamp(exposure, 0f, 1f);
        Exposure band = VisionRules.Band(level);
        Color tone = band switch { Exposure.Shadow => Theme.Shade, Exposure.Dim => Theme.Dim, _ => Theme.Lit };
        string word = band switch { Exposure.Shadow => words.Shadow, Exposure.Dim => words.Dim, _ => words.Lit };
        float x = at.X + lightSize.X + 6f * s, mid = at.Y + lightSize.Y / 2f;
        for (int i = 0; i < 5; i++)
        {
            var min = new Vector2(x + i * 7f * s, mid - 3f * s);
            hud.Pen.Fill(sb, min, min + new Vector2(5f * s, 6f * s), level > i / 5f + 0.02f ? tone : Theme.Ink * 0.15f);
        }
        hud.Pen.Text(sb, GUIStyle.SmallFont, word, new Vector2(x + 38f * s, at.Y), tone, Vector2.Zero, hud.Texts.Measure(word));
        if (inside is { } kind)
        {
            Alert(sb, hud, kind);
        }
    }

    private static Vector2 Origin(float s) => new(16f * s, 72f * s);

    private void Alert(SpriteBatch sb, HudFrame hud, HazardKind kind)
    {
        float s = hud.Scale;
        string text = words.Alert(kind);
        Color color = HazardTags.ColorOf(kind) * (0.7f + 0.3f * MathF.Sin((float)hud.Now * 6f));
        Vector2 size = hud.Texts.Measure(text);
        var at = new Vector2(hud.Screen.Width / 2f, 110f * s);
        var (min, max) = AlertBox(hud, kind);
        hud.Pen.Fill(sb, min + new Vector2(14f * s, 0f), max, Theme.Shadow * 0.55f);
        hud.Pen.Warning(sb, at + new Vector2(-size.X / 2f - 20f * s, size.Y / 2f), 6f * s, color, MathF.Max(1f, Theme.Stroke * s));
        hud.Pen.Text(sb, GUIStyle.SmallFont, text, at, color, new Vector2(0.5f, 0f), size);
    }

    /// <summary>The alert's box, its warning sign to the left included.</summary>
    private (Vector2 Min, Vector2 Max) AlertBox(HudFrame hud, HazardKind kind)
    {
        float s = hud.Scale;
        Vector2 size = hud.Texts.Measure(words.Alert(kind));
        var at = new Vector2(hud.Screen.Width / 2f, 110f * s);
        return (at - new Vector2(size.X / 2f + 24f * s, 3f * s), at + new Vector2(size.X / 2f + 10f * s, size.Y + 3f * s));
    }
}
