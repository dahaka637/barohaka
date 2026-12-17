using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Client.World;
using Barohaka.Core.Combat;
using Barohaka.Core.Runtime;
using Barohaka.Core.Settings;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Tracers;

/// <summary>
/// Tracers, part of smart vision's visor (an option, Hud.Tracers): each round in flight draws a short trail fading
/// behind it in its shooter's colour (the own side green, hostiles red, anyone else steel), with a small bright head
/// while it flies; an instant ray a brief thin streak. Thin, short-lived and faint toward the tail, to follow where the
/// fire comes from and goes without covering the scene. The rounds are the shared tracks (<see cref="RoundTracks"/>).
/// </summary>
internal sealed class TracerFeature(ClientContext context) : Feature, IHudDrawer
{
    /// <summary>How long a trail shows behind a round, seconds: ordinary rounds and heavy ones.</summary>
    private const float TrailSeconds = 0.6f, HeavyTrailSeconds = 1.2f;

    /// <summary>A trail's opacity at its head, and an instant ray's streak at its start.</summary>
    private const float HeadAlpha = 0.55f, StreakAlpha = 0.5f;

    public override string Name => "tracers";

    public override bool IsWanted(ModSettings settings) => settings.Hud.Tracers;

    public void Plan(HudFrame hud)
    {
    }

    public void Draw(SpriteBatch sb, HudFrame hud)
    {
        if (!context.SmartVisionOn)
        {
            return;
        }
        float s = hud.Scale, width = MathF.Max(1f, Theme.Stroke * s);
        foreach (RoundTracks.Track track in context.Rounds.Tracks)
        {
            float keep = track.Heavy ? HeavyTrailSeconds : TrailSeconds;
            if (track.Count == 0 || hud.Now - track.Time(track.Count - 1) > keep && !track.Flying)
            {
                continue;
            }
            Color color = ColorOf(track.Source);
            float lineWidth = track.Heavy ? width * 1.6f : width;
            Vector2 previous = hud.Camera.WorldToScreen(track.Point(0));
            for (int i = 1; i < track.Count; i++)
            {
                Vector2 next = hud.Camera.WorldToScreen(track.Point(i));
                float fade = 1f - (float)(hud.Now - track.Time(i)) / keep;
                if (fade > 0f && Visible(hud.Screen, previous, next))
                {
                    hud.Pen.Line(sb, previous, next, color * (HeadAlpha * fade * fade), lineWidth, shadow: false);
                }
                previous = next;
            }
            // The head runs from the last sample to where the round is drawn now, so it never lags the samples.
            if (track.Flying && track.Item is { Removed: false } round)
            {
                Vector2 head = hud.Camera.WorldToScreen(round.DrawPosition);
                if (Visible(hud.Screen, previous, head))
                {
                    hud.Pen.Line(sb, previous, head, color * HeadAlpha, lineWidth, shadow: false);
                    hud.Pen.Dot(sb, head, (track.Heavy ? 2.4f : 1.6f) * s, color * 0.9f, shadow: false);
                }
            }
        }
        foreach (RoundTracks.Flash flash in context.Rounds.Flashes)
        {
            float life = flash.Heavy ? RoundTracks.HeavyFlashSeconds : RoundTracks.FlashSeconds;
            float age = (float)(hud.Now - flash.At);
            if (flash.At <= 0 || age < 0f || age > life)
            {
                continue;
            }
            Vector2 a = hud.Camera.WorldToScreen(flash.From), b = hud.Camera.WorldToScreen(flash.To);
            if (Visible(hud.Screen, a, b))
            {
                hud.Pen.Line(sb, a, b, ColorOf(flash.Source) * (StreakAlpha * (1f - age / life)), flash.Heavy ? width * 1.6f : width * 0.8f, shadow: false);
            }
        }
    }

    /// <summary>What fired, as a colour: the own side green, hostiles red, anyone else steel (the map's trails too).</summary>
    public static Color ColorOf(RoundSource source) => source switch
    {
        RoundSource.Own => Theme.Friendly,
        RoundSource.Hostile => Theme.Hostile,
        _ => Theme.Steel,
    };

    /// <summary>True when the segment's box meets the screen (a cheap cull; the line itself is not clipped).</summary>
    private static bool Visible(Rectangle screen, Vector2 a, Vector2 b) =>
        MathF.Max(a.X, b.X) >= screen.Left && MathF.Min(a.X, b.X) <= screen.Right && MathF.Max(a.Y, b.Y) >= screen.Top && MathF.Min(a.Y, b.Y) <= screen.Bottom;
}
