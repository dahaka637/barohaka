namespace Barohaka.Core.Targeting;

/// <summary>How an ally stands after the blows exchanged with the player.</summary>
public enum Grudge : byte
{
    /// <summary>Nothing held against them.</summary>
    None,

    /// <summary>They struck the player lately: hostile for a while, in case it was an accident.</summary>
    Temporary,

    /// <summary>Hostile for the rest of the round: they kept at it, hurt the player badly, it became mutual, or the player kept at them.</summary>
    Lasting,
}

/// <summary>
/// The blows between the player and their allies, and what they amount to. Blows closer than <see cref="IncidentGap"/>
/// make one incident (a burst of fire, a flamethrower, a fire they lit), so a stream of small hits is never read as
/// persistence. One incident against the player makes the ally hostile for <see cref="CooldownSeconds"/>; it lasts for
/// the round when they strike <see cref="IncidentsToLast"/> times, or keep hurting the player badly (two incidents or
/// more with <see cref="DamageToLast"/> between them: one bad accident is still an accident) within <see cref="Window"/>,
/// when blows go both ways within <see cref="MutualWindow"/>, or when the player strikes them
/// <see cref="IncidentsToLast"/> times within <see cref="Window"/> (deliberately). A blow may also be only presumed
/// (a turret's round, a blast, another player's melee as a client predicts it): one presumed incident alone makes nobody
/// hostile, two do; it never makes a grudge mutual, its damage counts toward lasting only once two presumed incidents
/// agree, and presumed blows, theirs or the player's, count half toward persistence.
/// </summary>
public sealed class GrudgeBook<TKey> where TKey : notnull
{
    /// <summary>Blows closer than this belong to one incident, seconds.</summary>
    public const double IncidentGap = 1.0;

    /// <summary>How long one incident keeps the ally hostile, seconds after it.</summary>
    public const double CooldownSeconds = 20.0;

    /// <summary>What counts as persisting: incidents and damage within this many seconds.</summary>
    public const double Window = 30.0;

    /// <summary>Incidents within <see cref="Window"/> that make it last.</summary>
    public const int IncidentsToLast = 3;

    /// <summary>Damage to the player within <see cref="Window"/> that makes it last (a human has about 100).</summary>
    public const float DamageToLast = 35f;

    /// <summary>Blows both ways this close make it last, seconds.</summary>
    public const double MutualWindow = 20.0;

    private sealed class Incident
    {
        public double Start, End;
        public float Damage;
        public bool TheyStruck, Certain;
    }

    private sealed class Ledger
    {
        public readonly List<Incident> Incidents = [];
        public bool Lasting;
    }

    private readonly Dictionary<TKey, Ledger> ledgers = [];

    /// <summary>Allies with anything held against them.</summary>
    public int Count => ledgers.Count;

    /// <summary>
    /// A blow: <paramref name="theyStruck"/> when <paramref name="who"/> hurt the player, false when the player hurt them;
    /// <paramref name="certain"/> false when it is only presumed. True when this blow made the grudge last.
    /// </summary>
    public bool Note(TKey who, double now, float damage, bool theyStruck, bool certain = true)
    {
        if (!ledgers.TryGetValue(who, out Ledger? ledger))
        {
            ledger = new Ledger();
            ledgers[who] = ledger;
        }
        Incident? current = null;
        for (int i = ledger.Incidents.Count - 1; i >= 0; i--)
        {
            Incident incident = ledger.Incidents[i];
            if (incident.TheyStruck == theyStruck && now - incident.End <= IncidentGap && now >= incident.Start - IncidentGap)
            {
                current = incident;
                break;
            }
        }
        if (current is null)
        {
            current = new Incident { Start = now, End = now, TheyStruck = theyStruck };
            ledger.Incidents.Add(current);
        }
        current.End = Math.Max(current.End, now);
        current.Certain |= certain;
        current.Damage += MathF.Max(damage, 0f);
        ledger.Incidents.RemoveAll(i => now - i.End > Math.Max(Window, Math.Max(CooldownSeconds, MutualWindow)));
        if (ledger.Lasting)
        {
            return false;
        }
        ledger.Lasting = Persists(ledger.Incidents, now);
        return ledger.Lasting;
    }

    private static bool Persists(List<Incident> incidents, double now)
    {
        int theirs = 0, presumed = 0, mine = 0, minePresumed = 0;
        float certainDamage = 0f, damage = 0f;
        foreach (Incident incident in incidents)
        {
            if (now - incident.End > Window)
            {
                continue;
            }
            if (incident.TheyStruck)
            {
                theirs++;
                presumed += incident.Certain ? 0 : 1;
                damage += incident.Damage;
                certainDamage += incident.Certain ? incident.Damage : 0f;
            }
            else if (incident.Certain)
            {
                mine++;
            }
            else
            {
                minePresumed++;
            }
        }
        if (theirs - presumed + presumed / 2 >= IncidentsToLast || theirs >= 2 && (certainDamage >= DamageToLast || presumed >= 2 && damage >= DamageToLast)
            || mine + minePresumed / 2 >= IncidentsToLast)
        {
            return true;
        }
        foreach (Incident theirsIncident in incidents)
        {
            if (!theirsIncident.TheyStruck || !theirsIncident.Certain)
            {
                continue;
            }
            foreach (Incident mineIncident in incidents)
            {
                if (!mineIncident.TheyStruck && mineIncident.Certain && Math.Abs(mineIncident.Start - theirsIncident.Start) <= MutualWindow)
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>How <paramref name="who"/> stands now.</summary>
    public Grudge Of(TKey who, double now)
    {
        if (!ledgers.TryGetValue(who, out Ledger? ledger))
        {
            return Grudge.None;
        }
        if (ledger.Lasting)
        {
            return Grudge.Lasting;
        }
        int presumed = 0;
        foreach (Incident incident in ledger.Incidents)
        {
            if (incident.TheyStruck && now - incident.End <= CooldownSeconds && (incident.Certain || ++presumed >= 2))
            {
                return Grudge.Temporary;
            }
        }
        return Grudge.None;
    }

    /// <summary>How many allies are hostile now (temporarily or for the round).</summary>
    public int Active(double now)
    {
        int count = 0;
        foreach (TKey key in ledgers.Keys)
        {
            count += Of(key, now) != Grudge.None ? 1 : 0;
        }
        return count;
    }

    /// <summary>Drops what is held against allies that are gone, and incidents too old to matter.</summary>
    public void Prune(Func<TKey, bool> gone, double now)
    {
        List<TKey>? drop = null;
        foreach (var (key, ledger) in ledgers)
        {
            if (gone(key) || !ledger.Lasting && Of(key, now) == Grudge.None && ledger.Incidents.TrueForAll(i => now - i.End > Window))
            {
                (drop ??= []).Add(key);
            }
        }
        foreach (TKey key in drop ?? [])
        {
            ledgers.Remove(key);
        }
    }

    /// <summary>Forgets everything (the player's reset, a new round).</summary>
    public void Clear() => ledgers.Clear();
}
