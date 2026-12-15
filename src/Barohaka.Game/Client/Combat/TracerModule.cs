using Barohaka.Core.Settings;
using Barohaka.Rendering;
using Barohaka.Runtime;
using Barohaka.Tactical;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Combat;

/// <summary>
/// Tracers on the game's screen: each round in flight draws a short trail fading behind it, in its shooter's colour
/// (green for the own side, red for hostiles, grey for anyone else), with a small bright head while it flies; an instant
/// ray draws a brief thin streak. Thin, short-lived and faint toward the tail, to follow where the fire comes from and
/// goes without covering the scene. The rounds are those the map records (<see cref="RoundTracks"/>), sampled here too.
/// </summary>
internal sealed class TracerModule(ClientContext context) : Module, IUpdates, IDrawsHud
{
    /// <summary>How long a trail shows behind a round, seconds: ordinary rounds and heavy ones.</summary>
    private const float TrailSeconds = 0.6f, HeavyTrailSeconds = 1.2f;

    /// <summary>A trail's opacity at its head, and an instant ray's streak at its start.</summary>
    private const float HeadAlpha = 0.55f, StreakAlpha = 0.5f;

    public override string Name => "tracers";

    /// <summary>Part of the smart vision's visor: only while it is on.</summary>
    public override bool IsWanted(BarohakaSettings settings) =>
        settings.General.Vision && settings.Hud.Tracers && settings.Camera.Sight == SightMode.NightVision;

    public void Update(float deltaTime) => context.Scene.Tracks.Update(Timing.TotalTime);

    public void DrawHud(SpriteBatch spriteBatch, Camera cam)
    {
        RoundTracks tracks = context.Scene.Tracks;
        double now = Timing.TotalTime;
        float s = Draw.Scale;
        float width = MathF.Max(1f, Theme.Stroke * s);
        var screen = new Rectangle(0, 0, GameMain.GraphicsWidth, GameMain.GraphicsHeight);
        foreach (RoundTracks.Track track in tracks.Tracks)
        {
            float keep = track.Heavy ? HeavyTrailSeconds : TrailSeconds;
            if (track.Count == 0 || now - track.Time(track.Count - 1) > keep && !track.Flying)
            {
                continue;
            }
            Color color = TacticalRenderer.TrailColor(track.Source);
            float lineWidth = track.Heavy ? width * 1.6f : width;
            Vector2 previous = cam.WorldToScreen(track.Point(0));
            for (int i = 1; i < track.Count; i++)
            {
                Vector2 next = cam.WorldToScreen(track.Point(i));
                float fade = 1f - (float)(now - track.Time(i)) / keep;
                if (fade > 0f && Visible(screen, previous, next))
                {
                    Draw.Line(spriteBatch, previous, next, color * (HeadAlpha * fade * fade), lineWidth, shadow: false);
                }
                previous = next;
            }
            // The head runs from the last sample to where the round is drawn now, so it never lags the samples.
            if (track.Flying && track.Item is { Removed: false } round)
            {
                Vector2 head = cam.WorldToScreen(round.DrawPosition);
                if (Visible(screen, previous, head))
                {
                    Draw.Line(spriteBatch, previous, head, color * HeadAlpha, lineWidth, shadow: false);
                    Draw.Dot(spriteBatch, head, (track.Heavy ? 2.4f : 1.6f) * s, color * 0.9f, shadow: false);
                }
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
            Vector2 a = cam.WorldToScreen(flash.From), b = cam.WorldToScreen(flash.To);
            if (Visible(screen, a, b))
            {
                Draw.Line(spriteBatch, a, b, TacticalRenderer.TrailColor(flash.Source) * (StreakAlpha * (1f - age / life)),
                    flash.Heavy ? width * 1.6f : width * 0.8f, shadow: false);
            }
        }
    }

    /// <summary>True when the segment's box meets the screen (cheap cull; the line itself is not clipped).</summary>
    private static bool Visible(Rectangle screen, Vector2 a, Vector2 b) =>
        MathF.Max(a.X, b.X) >= screen.Left && MathF.Min(a.X, b.X) <= screen.Right
        && MathF.Max(a.Y, b.Y) >= screen.Top && MathF.Min(a.Y, b.Y) <= screen.Bottom;
}
