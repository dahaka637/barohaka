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
/// Rounds in flight and what they did on the maps, coloured by who fired: each round's observed path as a tail fading
/// from its head (heavy rounds wider, a diamond head), instant rays as a short flash, a ring where a round stopped, and an
/// explosion as rings growing to its real reach.
/// </summary>
internal sealed class TrailPainter(Pen pen)
{
    /// <summary>
    /// Rounds in flight and what they did, coloured by who fired (own team green, hostile red, others grey): each round's
    /// observed path as a tail that fades from its head back (heavy rounds wider, a diamond head; others a dot with a
    /// small halo), instant rays as a short flash, a quick ring where a round stopped, and an explosion as rings growing to
    /// its real reach.
    /// </summary>
    public void Draw(SpriteBatch sb, RoundTracks tracks, in Viewport view, float width, float s)
    {
        double now = Barotrauma.Timing.TotalTime;
        for (int n = 0; n < tracks.Tracks.Length; n++)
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
                    pen.Line(sb, a, b, color * alpha, lineWidth, shadow: false);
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
                pen.Diamond(sb, head, 4.5f * s, color, width);
                pen.Dot(sb, head, 1.8f * s, Theme.Ink);
            }
            else
            {
                pen.Dot(sb, head, 2.4f * s, color);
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
                pen.Line(sb, a, b, TrailColor(flash.Source) * (1f - age / life), flash.Heavy ? width * 2f : width, shadow: false);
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
            float grow = Pen.EaseOut(t), fade = 1f - t;
            if (explosion)
            {
                // The blast: a hot core that fades fast, a ring out to the real reach and a fainter one behind it.
                float reach = MathF.Max(burst.Radius * view.Scale, 6f * s);
                pen.Dot(sb, center, MathF.Max(3f * s, reach * 0.3f) * (1f - grow), Theme.Vent * (fade * 0.8f), shadow: false);
                pen.Ring(sb, center, reach * grow, color * fade, width * 1.4f, 32);
                pen.Ring(sb, center, reach * grow * 0.6f, Theme.Vent * (fade * 0.6f), width, 24);
            }
            else
            {
                pen.Ring(sb, center, (2f + 6f * grow) * s, color * fade, width, 12);
            }
        }
    }

    public static Color TrailColor(RoundSource source) => source switch
    {
        RoundSource.Own => Theme.Friendly,
        RoundSource.Hostile => Theme.Hostile,
        _ => Theme.Steel,
    };
}
