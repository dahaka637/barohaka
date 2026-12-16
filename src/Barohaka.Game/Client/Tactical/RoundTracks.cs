using Barohaka.Aim;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace Barohaka.Tactical;

/// <summary>Who fired a round, decided when it was launched (entering a hull does not change it).</summary>
internal enum RoundSource : byte { Other, Own, Hostile }

/// <summary>
/// Rounds actually in flight, for the map, the sonar and the on-screen tracers: every launched projectile's observed
/// positions (the real curve it flew, not a prediction) and the short flash of instant rays. A round fired inside a
/// submarine keeps its points relative to it, so its trail moves with the submarine instead of smearing behind it.
/// Fixed-size buffers allocated once; the oldest track is reused when all are taken. Fed by the launch hooks; sampled
/// 30 times a second.
/// </summary>
internal sealed class RoundTracks
{
    public const int MaxTracks = 64, MaxPoints = 120, MaxFlashes = 32, MaxBursts = 32;

    /// <summary>How long a trail keeps its points, seconds: ordinary rounds, heavy ones (3 kg and up, railgun shells).
    /// Long enough to read on a map hundreds of metres wide.</summary>
    public const float TrailSeconds = 2f, HeavyTrailSeconds = 3.5f;

    /// <summary>How long an impact and an explosion show, seconds.</summary>
    public const float ImpactSeconds = 0.5f, ExplosionSeconds = 0.9f;

    /// <summary>How long an instant ray shows, seconds.</summary>
    public const float FlashSeconds = 0.25f, HeavyFlashSeconds = 0.45f;

    private const double SampleInterval = 1.0 / 30.0;

    public sealed class Track
    {
        public Item? Item;

        /// <summary>The submarine the round was fired inside, its points kept relative to it; null in open water.</summary>
        public Submarine? Frame;
        public RoundSource Source;
        public bool Heavy;
        public bool Flying;
        public readonly Vector2[] Points = new Vector2[MaxPoints];
        public readonly double[] Times = new double[MaxPoints];
        public int Start, Count;
        public double LaunchedAt;

        /// <summary>The i-th point, oldest first, world display units (where it is now, for a round fired inside a submarine).</summary>
        public Vector2 Point(int i) => Points[(Start + i) % MaxPoints] + Offset;

        /// <summary>The world offset of the points: the frame submarine's position now.</summary>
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

    /// <summary>Where a round stopped (impact) or something exploded, world display units; radius 0 for an impact.</summary>
    public struct Burst
    {
        public Vector2 At;
        public float Radius;
        public RoundSource Source;
        public double Time;
    }

    private readonly Burst[] bursts = new Burst[MaxBursts];
    private int nextBurst;

    public ReadOnlySpan<Burst> Bursts => bursts;

    /// <summary>An explosion (Explosion.Explode postfix): its reach, coloured by who caused it.</summary>
    public void Exploded(Vector2 at, float radius, Character? attacker, double now) => AddBurst(at, MathF.Max(radius, 1f), SourceOf(attacker), now);

    private void AddBurst(Vector2 at, float radius, RoundSource source, double now)
    {
        bursts[nextBurst] = new Burst { At = at, Radius = radius, Source = source, Time = now };
        nextBurst = (nextBurst + 1) % MaxBursts;
    }

    private readonly Track[] tracks = new Track[MaxTracks];
    private readonly Flash[] flashes = new Flash[MaxFlashes];
    private int nextFlash;
    private double sampledAt = double.NegativeInfinity;

    private readonly Hostility hostility;

    public RoundTracks(Hostility hostility)
    {
        this.hostility = hostility;
        for (int i = 0; i < MaxTracks; i++)
        {
            tracks[i] = new Track();
        }
    }

    public IReadOnlyList<Track> Tracks => tracks;

    public ReadOnlySpan<Flash> Flashes => flashes;

    public void Clear()
    {
        foreach (Track track in tracks)
        {
            track.Item = null;
            track.Frame = null;
            track.Flying = false;
            track.Count = 0;
        }
        Array.Clear(flashes);
        Array.Clear(bursts);
        sampledAt = double.NegativeInfinity;
    }

    /// <summary>A projectile was launched (Projectile.DoLaunch postfix: turrets and handheld weapons alike).</summary>
    public void Launched(Projectile projectile, Character? user, double now)
    {
        Item item = projectile.Item;
        if (projectile.Hitscan || item.body is null)
        {
            return; // instant rays arrive as flashes
        }
        // The same item again (relaunched), else a free track, else the oldest one.
        Track? slot = null, oldest = tracks[0];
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
        slot.Item = item;
        slot.Frame = item.Submarine;
        slot.Source = SourceOf(projectile, user);
        slot.Heavy = IsHeavy(item);
        slot.Flying = true;
        slot.Start = 0;
        slot.Count = 0;
        slot.LaunchedAt = now;
        Append(slot, item.WorldPosition, now);
    }

    /// <summary>An instant ray was traced (Projectile.LaunchProjSpecific postfix), world display units.</summary>
    public void Traced(Projectile projectile, Vector2 from, Vector2 to, double now)
    {
        flashes[nextFlash] = new Flash { From = from, To = to, Source = SourceOf(projectile, projectile.User), Heavy = IsHeavy(projectile.Item), At = now };
        nextFlash = (nextFlash + 1) % MaxFlashes;
    }

    /// <summary>Samples the rounds in flight; once per tick is enough, repeated calls in one tick do nothing.</summary>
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
            Item? item = track.Item;
            // Stopped, stuck, picked up or gone: the trail stays and fades, it is not extended.
            if (item is null || item.Removed || item.body is not { Enabled: true } body || item.ParentInventory is not null
                || body.LinearVelocity.LengthSquared() < 1f || item.GetComponent<Projectile>() is { IsStuckToTarget: true })
            {
                track.Flying = false;
                track.Item = null;
                if (track.Heavy && track.Count > 0)
                {
                    AddBurst(track.Point(track.Count - 1), 0f, track.Source, now); // where a heavy round stopped
                }
                continue;
            }
            Append(track, item.WorldPosition, now);
        }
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

    /// <summary>
    /// Who fired: a turret by its submarine (the own one or the own team's is own, another team's or a hostile crew's is
    /// hostile), a handheld weapon by its user.
    /// </summary>
    private RoundSource SourceOf(Projectile projectile, Character? user)
    {
        Character? me = Character.Controlled;
        if (me is null)
        {
            return RoundSource.Other;
        }
        if (user == me)
        {
            return RoundSource.Own;
        }
        Submarine? sub = projectile.Launcher?.Submarine ?? projectile.LaunchSub;
        if (sub is not null && projectile.Launcher?.GetComponent<Turret>() is not null)
        {
            if (sub == me.Submarine || sub.TeamID == me.TeamID)
            {
                return RoundSource.Own;
            }
            // The submarine's own verdict, the one the map and the aim show (its team, its crew, its guns on the players);
            // on a neutral one (or a place), whoever operates the turret.
            switch (hostility.Of(me, sub, Timing.TotalTime))
            {
                case Relation.Hostile:
                    return RoundSource.Hostile;
                case Relation.Friendly:
                    return RoundSource.Own;
            }
        }
        return SourceOf(user);
    }

    private RoundSource SourceOf(Character? user)
    {
        Character? me = Character.Controlled;
        if (user is null || me is null)
        {
            return RoundSource.Other;
        }
        return hostility.Of(me, user) switch
        {
            Relation.Friendly => RoundSource.Own,
            Relation.Hostile => RoundSource.Hostile,
            _ => RoundSource.Other,
        };
    }

    private static readonly Identifier RailgunAmmo = "railgunammo".ToIdentifier();

    private static bool IsHeavy(Item item) => item.body is { Mass: >= 3f } || item.HasTag(RailgunAmmo);
}
