using Barohaka.Client.Platform;
using Barohaka.Core.Combat;
using Barohaka.Core.Relations;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.World;

/// <summary>
/// Rounds actually in flight, for the tracers, the map and the sonar: every launched projectile's observed positions (the
/// real curve it flew, not a prediction), the short flash of instant rays, impacts and explosions. A round fired inside
/// a submarine keeps its points relative to it, so its trail moves with the submarine. Fixed buffers made once; the
/// oldest track is reused when all are taken. Fed by the launch hooks; sampled 30 times a second.
/// </summary>
internal sealed class RoundTracks
{
    public const int MaxTracks = 64, MaxPoints = 120, MaxFlashes = 32, MaxBursts = 32;

    /// <summary>How long a trail keeps its points, seconds: ordinary rounds and heavy ones (long enough for a wide map).</summary>
    public const float TrailSeconds = 2f, HeavyTrailSeconds = 3.5f;

    /// <summary>How long an impact and an explosion show, seconds.</summary>
    public const float ImpactSeconds = 0.5f, ExplosionSeconds = 0.9f;

    /// <summary>How long an instant ray shows, seconds.</summary>
    public const float FlashSeconds = 0.25f, HeavyFlashSeconds = 0.45f;

    private const double SampleInterval = 1.0 / 30.0;
    private static readonly Identifier RailgunAmmo = "railgunammo".ToIdentifier();

    public sealed class Track
    {
        public Item? Item;

        /// <summary>The submarine the round was fired inside, its points kept relative to it; null in open water.</summary>
        public Submarine? Frame;
        public RoundSource Source;
        public bool Heavy, Flying;
        public readonly Vector2[] Points = new Vector2[MaxPoints];
        public readonly double[] Times = new double[MaxPoints];
        public int Start, Count;
        public double LaunchedAt;

        /// <summary>The i-th point, oldest first, world display units (where it is now, for a round fired inside a submarine).</summary>
        public Vector2 Point(int i) => Points[(Start + i) % MaxPoints] + Offset;

        public Vector2 Offset => Frame is { Removed: false } frame ? frame.Position : Vector2.Zero;

        public double Time(int i) => Times[(Start + i) % MaxPoints];
    }

    public struct Flash
    {
        public Vector2 From, To;
        public RoundSource Source;
        public bool Heavy;
        public double At;
    }

    /// <summary>Where a heavy round stopped (radius 0) or something exploded, world display units.</summary>
    public struct Burst
    {
        public Vector2 At;
        public float Radius;
        public RoundSource Source;
        public double Time;
    }

    private readonly RelationsView relations;
    private readonly Track[] tracks = new Track[MaxTracks];
    private readonly Flash[] flashes = new Flash[MaxFlashes];
    private readonly Burst[] bursts = new Burst[MaxBursts];
    private int nextFlash, nextBurst;
    private double sampledAt = double.NegativeInfinity;

    public RoundTracks(RelationsView relations)
    {
        this.relations = relations;
        for (int i = 0; i < MaxTracks; i++)
        {
            tracks[i] = new Track();
        }
    }

    public ReadOnlySpan<Track> Tracks => tracks;

    public ReadOnlySpan<Flash> Flashes => flashes;

    public ReadOnlySpan<Burst> Bursts => bursts;

    /// <summary>Sonar pings, which Real Sonar sends as explosions: not blasts, drawn apart.</summary>
    public SonarPings Pings { get; } = new();

    public void Clear()
    {
        foreach (Track track in tracks)
        {
            (track.Item, track.Frame, track.Flying, track.Count) = (null, null, false, 0);
        }
        Array.Clear(flashes);
        Array.Clear(bursts);
        Pings.Clear();
        sampledAt = double.NegativeInfinity;
    }

    /// <summary>A projectile was launched (Projectile.DoLaunch: turrets and held weapons alike; instant rays come as flashes).</summary>
    public void Launched(Projectile projectile, double now)
    {
        Item item = projectile.Item;
        if (projectile.Hitscan || item.body is null)
        {
            return;
        }
        // The same item again (relaunched), else a free track, else the oldest one.
        Track? slot = null;
        Track oldest = tracks[0];
        foreach (Track track in tracks)
        {
            if (track.Item == item)
            {
                slot = track;
                break;
            }
            if (slot is null && !track.Flying && track.Count == 0)
            {
                slot = track;
            }
            if (track.LaunchedAt < oldest.LaunchedAt)
            {
                oldest = track;
            }
        }
        slot ??= oldest;
        (slot.Item, slot.Frame, slot.Source, slot.Heavy, slot.Flying) = (item, item.Submarine, SourceOf(projectile), IsHeavy(item), true);
        (slot.Start, slot.Count, slot.LaunchedAt) = (0, 0, now);
        Append(slot, item.WorldPosition, now);
    }

    /// <summary>An instant ray was traced (Projectile.LaunchProjSpecific); its ends may be in a submarine's own space, as the game's tracer has them.</summary>
    public void Traced(Projectile projectile, Vector2 from, Vector2 to, double now)
    {
        flashes[nextFlash] = new Flash { From = ToWorld(from), To = ToWorld(to), Source = SourceOf(projectile), Heavy = IsHeavy(projectile.Item), At = now };
        nextFlash = (nextFlash + 1) % MaxFlashes;
    }

    /// <summary>
    /// An explosion (Explosion.Explode): its reach, coloured by who caused it; one that harms nothing (a turret's shot)
    /// shows as an impact, not a blast.
    /// </summary>
    public void Exploded(Vector2 at, float radius, bool harms, Character? attacker, double now) => AddBurst(at, harms ? MathF.Max(radius, 1f) : 0f, SourceOf(attacker), now);

    /// <summary>Samples the rounds in flight; repeated calls within a sample do nothing.</summary>
    public void Update(double now)
    {
        if (now - sampledAt < SampleInterval)
        {
            return;
        }
        sampledAt = now;
        foreach (Track track in tracks)
        {
            if (track.Count == 0)
            {
                continue;
            }
            float keep = track.Heavy ? HeavyTrailSeconds : TrailSeconds;
            while (track.Count > 0 && now - track.Time(0) > keep)
            {
                track.Start = (track.Start + 1) % MaxPoints;
                track.Count--;
            }
            if (!track.Flying)
            {
                continue;
            }
            // Stopped, stuck, picked up or gone: the trail stays and fades, it is not extended.
            if (track.Item is not { Removed: false, body: { Enabled: true } body, ParentInventory: null } item
                || body.LinearVelocity.LengthSquared() < 1f || item.GetComponent<Projectile>() is { IsStuckToTarget: true })
            {
                (track.Flying, track.Item) = (false, null);
                if (track.Heavy && track.Count > 0)
                {
                    AddBurst(track.Point(track.Count - 1), 0f, track.Source, now);
                }
                continue;
            }
            Append(track, item.WorldPosition, now);
        }
    }

    private void AddBurst(Vector2 at, float radius, RoundSource source, double now)
    {
        bursts[nextBurst] = new Burst { At = at, Radius = radius, Source = source, Time = now };
        nextBurst = (nextBurst + 1) % MaxBursts;
    }

    private static void Append(Track track, Vector2 point, double now)
    {
        int index = (track.Start + track.Count) % MaxPoints;
        if (track.Count == MaxPoints)
        {
            track.Start = (track.Start + 1) % MaxPoints;
        }
        else
        {
            track.Count++;
        }
        track.Points[index] = point - track.Offset;
        track.Times[index] = now;
    }

    private RoundSource SourceOf(Projectile projectile)
    {
        Character? me = Character.Controlled;
        if (me is null)
        {
            return RoundSource.Other;
        }
        Submarine? sub = projectile.Launcher?.Submarine ?? projectile.LaunchSub;
        bool turret = sub is not null && projectile.Launcher?.GetComponent<Turret>() is not null;
        return RoundRules.Source(projectile.User == me, turret && (sub == me.Submarine || sub!.TeamID == me.TeamID),
            turret ? relations.Of(sub!).Relation : null, projectile.User is { } user ? relations.Of(user).Relation : null);
    }

    private RoundSource SourceOf(Character? attacker) =>
        Character.Controlled is null ? RoundSource.Other : RoundRules.Source(attacker == Character.Controlled, false, null, attacker is null ? null : relations.Of(attacker).Relation);

    private static bool IsHeavy(Item item) => RoundRules.Heavy(item.body?.Mass ?? 0f, item.HasTag(RailgunAmmo));

    private static Vector2 ToWorld(Vector2 position) =>
        Submarine.FindContainingInLocalCoordinates(position) is { } containing ? position + containing.Position : position;
}
