using Barohaka.Core.Targeting;
using Barohaka.Localization;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace Barohaka.Aim;

/// <summary>How a contact relates to the local character.</summary>
internal enum Relation : byte { Hostile, Neutral, Friendly }

/// <summary>
/// Who is hostile, neutral or friendly, from what this client sees alone (the game's own turned-hostile state lives on the
/// server and is never sent; nothing here asks the server, whatever it runs).
/// <para>
/// People and creatures: a team the player's team is not friendly with is hostile (PvP enemies, pirates and bandits,
/// monsters, NPCs whose team the game changed: terrorists, escaped prisoners, breakdowns). The same team, pets and
/// escorted people are friendly. The friendly-NPC team (outposts, traders, hostages, crews of neutral encounter
/// submarines) is neutral, unless the game's own rule turns it (a hostile faction, the husk disguise) or it turned on the
/// crew here: an NPC that keeps a gun aimed at the player or the crew, raises a melee weapon or restraints at them up
/// close, fires at them, or was hurt by the players more than the game lets pass, counts as hostile for
/// <see cref="ProvokedSeconds"/>.
/// </para>
/// <para>
/// Allies (the crew, other players, bots, friendly NPCs) who strike the player turn hostile too, as the
/// <see cref="GrudgeBook{TKey}"/> rules: for a while after one blow (it may have been an accident), for the round when
/// they keep at it, keep hurting the player badly, when it becomes mutual, or when the player keeps at them. What a blow
/// was is judged by <see cref="Intel.Blows"/>: only what an attacker does with what they hold is certain; a turret's
/// round, a blast and another player's melee (which this client predicts) are presumed; care, work tools, afflictions
/// burning on, fires and machines are no blow.
/// </para>
/// <para>
/// No false hostility is worth a true one missed: a blow dealt in a fight (anyone not of the crew close to whoever was
/// hit, or in the attacker's line of aim short of a little past them) never counts, nor an aim with anyone but the crew in
/// its line. The player can forgive everyone (the free camera's menu).
/// </para>
/// <para>
/// Submarines: the own one and the own team's are friendly; outposts, wrecks, ruins and beacon stations are places,
/// never hostile as a whole (whoever is inside is judged one by one); a submarine of a team hostile to the player's is
/// hostile (pirate encounters, PvP); any other is hostile only while a hostile person is aboard (a provoked encounter
/// crew), else neutral (the new neutral encounter submarines, traders). Submarine verdicts are cached briefly.
/// </para>
/// </summary>
internal sealed class Hostility
{
    /// <summary>How long a submarine verdict stays valid, seconds.</summary>
    public const double SubmarineVerdictSeconds = 1.0;

    /// <summary>How long a provoked neutral stays hostile after the last provocation, seconds.</summary>
    public const double ProvokedSeconds = 60.0;

    /// <summary>How often aims are watched, seconds; an aim must hold for two watches in a row.</summary>
    private const double WatchInterval = 0.25;

    /// <summary>A gun aimed within this angle of a crew member, radians (10°), within this range (display units, 60 m), is a threat.</summary>
    private const float AimCone = 0.1745f, AimRange = 6000f;

    /// <summary>A melee weapon or restraints raised within this angle (30°) and reach (4 m) of a crew member is a threat.</summary>
    private const float ThreatCone = 0.524f, ThreatReach = 400f;

    /// <summary>A round launched within this angle of a crew member (12°), within this range (30 m), is fired at them; an attacker aiming this close to someone else is fighting them.</summary>
    private const float ShotCone = 0.2094f, ShotRange = 3000f;

    /// <summary>Anyone not of the crew this close to whoever was hit (display units, 5 m) makes the blow part of a fight with them.</summary>
    private const float FightReach = 500f;

    /// <summary>The line of a blow's aim reaches this far past whoever was hit (10 m): a fight far behind them does not excuse a shot at them.</summary>
    private const float FightBeyond = 1000f;

    /// <summary>Damage from the players an NPC lets pass, as the game does (<c>HumanAIController</c>: 5 and less, no reaction).</summary>
    private const float Tolerated = 5f;

    /// <summary>Someone killed this recently, seconds, still counts as fought (the blast that killed them may hit a friend too).</summary>
    private const double JustKilled = 2.0;

    private readonly Dictionary<Character, double> provokedUntil = new();
    private readonly Dictionary<Character, float> hurtByPlayers = new();
    private readonly Dictionary<Character, int> aimingAtCrew = new();
    private readonly List<Character> stale = [];
    private readonly GrudgeBook<Character> grudges = new();
    private readonly Dictionary<Submarine, (Relation Relation, double At)> submarines = new();
    private double watchedAt = double.NegativeInfinity;
    private Character? watchedFor;

    public Relation Of(Character me, Character other)
    {
        if (other.IsDead || other == me)
        {
            return Relation.Friendly;
        }
        if (HostileByNature(me, other))
        {
            return Relation.Hostile;
        }
        if (Provoked(other) || grudges.Of(other, Timing.TotalTime) != Grudge.None)
        {
            return Relation.Hostile;
        }
        if (other.TeamID == me.TeamID || other.IsPet || other.IsEscorted)
        {
            return Relation.Friendly;
        }
        // The friendly-NPC team: neutral, unless the game's own rule (a hostile faction) makes it an enemy.
        return HumanAIController.IsFriendly(me, other) ? Relation.Neutral : Relation.Hostile;
    }

    public Relation Of(Character me, Submarine sub, double now)
    {
        if (submarines.TryGetValue(sub, out var cached) && now - cached.At < SubmarineVerdictSeconds)
        {
            return cached.Relation;
        }
        Relation relation = Classify(me, sub);
        submarines[sub] = (relation, now);
        return relation;
    }

    /// <summary>Hostile whatever happened: a husk to the undisguised, or a team the player's is not friendly with.</summary>
    private static bool HostileByNature(Character me, Character other) =>
        other.IsHusk && !me.IsDisguisedAsHusk || !Character.IsOnFriendlyTeam(me.TeamID, other.TeamID);

    public void Clear()
    {
        submarines.Clear();
        provokedUntil.Clear();
        hurtByPlayers.Clear();
        aimingAtCrew.Clear();
        grudges.Clear();
    }

    /// <summary>How many allies and NPCs are hostile now for what they did (the reset shows it).</summary>
    public int Grudges
    {
        get
        {
            double now = Timing.TotalTime;
            int provoked = 0;
            foreach (double until in provokedUntil.Values)
            {
                provoked += now < until ? 1 : 0;
            }
            return grudges.Active(now) + provoked;
        }
    }

    /// <summary>Forgives every ally and provoked NPC: the player's own reset of deliberate hostility.</summary>
    public void Forgive()
    {
        grudges.Clear();
        provokedUntil.Clear();
        hurtByPlayers.Clear();
        submarines.Clear();
    }

    private bool Provoked(Character character) =>
        provokedUntil.TryGetValue(character, out double until) && Timing.TotalTime < until;

    private void Provoke(Character character) => provokedUntil[character] = Timing.TotalTime + ProvokedSeconds;

    /// <summary>An NPC that turns on the crew when provoked: a person of the friendly-NPC team, not a pet or someone escorted.</summary>
    private static bool Provokable(Character me, Character other) =>
        IsNeutralTeam(me, other) && other.IsHuman && !other.IsPet && !other.IsEscorted && other.Enabled;

    /// <summary>
    /// Character.AddAttacker postfix: damage this client dealt, judged by what the game was doing (<see cref="Intel.Blows"/>).
    /// A blow dealt in a fight is left out; an NPC hurt by the players beyond what the game lets pass turns on the crew;
    /// a blow between the player and an ally goes in the book.
    /// </summary>
    public void NoteBlow(Character victim, Character? attacker, float damage)
    {
        if (attacker is null || damage <= 0f || victim == attacker || Character.Controlled is not { } me)
        {
            return;
        }
        bool byPlayers = attacker == me || attacker.IsPlayer && attacker.TeamID == me.TeamID;
        bool provokes = byPlayers && Provokable(me, victim) && !victim.IsDead;
        if (!provokes && victim != me && attacker != me)
        {
            return; // none of the player's business
        }
        Intel.Blow blow = Intel.Blows.Judge(attacker);
        if (blow == Intel.Blow.None || InFight(me, victim, attacker))
        {
            return;
        }
        if (provokes && blow == Intel.Blow.Certain)
        {
            float total = (hurtByPlayers.TryGetValue(victim, out float before) ? before : 0f) + damage;
            hurtByPlayers[victim] = total;
            if (total > Tolerated)
            {
                Provoke(victim);
            }
        }
        Note(victim, attacker, damage, certain: blow == Intel.Blow.Certain);
    }

    private void Note(Character victim, Character attacker, float damage, bool certain)
    {
        if (Character.Controlled is not { } me || victim == attacker)
        {
            return;
        }
        bool theyStruck = victim == me;
        Character other = theyStruck ? attacker : victim;
        if (!theyStruck && attacker != me || other.IsDead || other.Removed || HostileByNature(me, other))
        {
            return;
        }
        if (grudges.Note(other, Timing.TotalTime, damage, theyStruck, certain))
        {
            GUI.AddMessage(Texts.Localizer.Format(theyStruck ? "hostility.lasting" : "hostility.lasting.mine", other.DisplayName), Color.OrangeRed, 5f);
        }
        submarines.Clear(); // a hostile person aboard can turn their submarine
    }

    /// <summary>
    /// The blow came in a fight: anyone not of the crew (but the two of them) close to whoever was hit, or in the
    /// attacker's line of aim up to a little past whoever was hit (a round through a friend on its way to someone else).
    /// </summary>
    private static bool InFight(Character me, Character victim, Character attacker)
    {
        double now = Timing.TotalTime;
        foreach (Character other in Character.CharacterList)
        {
            if (Fought(me, other, victim, attacker, now)
                && Vector2.Distance(other.WorldPosition, victim.WorldPosition) <= FightReach + Extent(other))
            {
                return true;
            }
        }
        var (from, aim) = AimOf(attacker);
        return aim.LengthSquared() > 1f && Line(me, from, aim, ShotCone, Vector2.Distance(from, victim.WorldPosition) + FightBeyond, attacker, victim).Others;
    }

    /// <summary>Someone a blow or an aim may have been meant for: anyone alive (or killed a moment ago) not of the crew, but the ones excluded.</summary>
    private static bool Fought(Character me, Character other, Character? exclude, Character? alsoExclude, double now) =>
        other != exclude && other != alsoExclude && !other.Removed && other.Enabled && other != me && other.TeamID != me.TeamID
        && (!other.IsDead || now - other.LastDamageTime < JustKilled);

    /// <summary>How far someone's body reaches from its centre (a person about half a metre; a large creature its farthest limb).</summary>
    private static float Extent(Character character)
    {
        float extent = 50f;
        if (!character.IsHuman && character.AnimController?.Limbs is { } limbs)
        {
            foreach (Limb limb in limbs)
            {
                if (limb is { IsSevered: false })
                {
                    extent = MathF.Max(extent, Vector2.Distance(limb.WorldPosition, character.WorldPosition) + 30f);
                }
            }
        }
        return extent;
    }

    /// <summary>Where <paramref name="character"/> aims from (the weapon or the turret they operate) and toward, world display units.</summary>
    private static (Vector2 From, Vector2 Aim) AimOf(Character character)
    {
        Vector2 reference = character.AimRefPosition;
        return (reference + (character.WorldPosition - character.Position), character.CursorPosition - reference);
    }

    private Relation Classify(Character me, Submarine sub)
    {
        if (sub == me.Submarine || sub.TeamID == me.TeamID && sub.TeamID != CharacterTeamType.None)
        {
            return Relation.Friendly;
        }
        if (sub.Info is { } info && (info.IsOutpost || info.Type is SubmarineType.Wreck or SubmarineType.Ruin or SubmarineType.BeaconStation))
        {
            return Relation.Neutral;
        }
        if (sub.TeamID is not CharacterTeamType.None && !Character.IsOnFriendlyTeam(me.TeamID, sub.TeamID))
        {
            return Relation.Hostile;
        }
        if (sub.Info?.Type == SubmarineType.AIControlled && sub.TeamID == CharacterTeamType.None)
        {
            return Relation.Hostile;
        }
        foreach (Character character in Character.CharacterList)
        {
            if (character.Submarine == sub && !character.IsDead && character.IsHuman && Of(me, character) == Relation.Hostile)
            {
                return Relation.Hostile;
            }
        }
        return Relation.Neutral;
    }

    /// <summary>A round was launched (DoLaunch postfix): an NPC firing it toward the player or the crew, nobody else in its way, turns hostile.</summary>
    public void NoteLaunch(Projectile projectile)
    {
        Character? me = Character.Controlled;
        Character? user = projectile.User;
        if (me is null || user is null || user == me || !Provokable(me, user) || projectile.Item.body is not { } body)
        {
            return;
        }
        Vector2 velocity = body.LinearVelocity;
        if (velocity.LengthSquared() > 1e-4f && AimedAtCrew(me, projectile.Item.WorldPosition, velocity, ShotCone, ShotRange, user))
        {
            Provoke(user);
        }
    }

    /// <summary>
    /// A few times a second: an NPC keeping a gun aimed at the player or the crew, or raising a melee weapon or restraints
    /// at them up close, with nobody else in that line, two watches in a row, turns hostile. Also: a new character
    /// controlled in singleplayer starts with nothing held against anyone (the grudges were the other one's).
    /// </summary>
    public void Watch(Character me, double now)
    {
        if (now - watchedAt < WatchInterval)
        {
            return;
        }
        watchedAt = now;
        if (watchedFor != me)
        {
            if (watchedFor is not null && GameMain.Client is null)
            {
                grudges.Clear();
            }
            watchedFor = me;
        }
        grudges.Prune(character => character.Removed || character.IsDead, now);
        foreach (Character other in Character.CharacterList)
        {
            if (other == me || other.IsDead || other.Removed || !Provokable(me, other))
            {
                continue;
            }
            bool threat = false;
            if (other.IsKeyDown(InputType.Aim))
            {
                var (from, aim) = AimOf(other);
                // A gun aimed at the crew; a baton, a blade or handcuffs raised at them up close (security coming to arrest).
                threat = aim.LengthSquared() > 1f
                    && (HoldsRangedWeapon(other) && AimedAtCrew(me, from, aim, AimCone, AimRange, other)
                        || HoldsMelee(other) && AimedAtCrew(me, from, aim, ThreatCone, ThreatReach, other));
            }
            if (!threat)
            {
                aimingAtCrew.Remove(other);
            }
            else if (aimingAtCrew.TryGetValue(other, out int watches) && watches >= 1)
            {
                Provoke(other);
            }
            else
            {
                aimingAtCrew[other] = 1;
            }
        }
        stale.Clear();
        foreach (var (character, until) in provokedUntil)
        {
            if (character.Removed || character.IsDead || now > until)
            {
                stale.Add(character);
            }
        }
        foreach (Character character in stale)
        {
            provokedUntil.Remove(character);
        }
        stale.Clear();
        foreach (Character character in hurtByPlayers.Keys)
        {
            if (character.Removed || character.IsDead)
            {
                stale.Add(character);
            }
        }
        foreach (Character character in aimingAtCrew.Keys)
        {
            if (character.Removed || character.IsDead)
            {
                stale.Add(character);
            }
        }
        foreach (Character character in stale)
        {
            hurtByPlayers.Remove(character);
            aimingAtCrew.Remove(character);
        }
    }

    /// <summary>On a team friendly to the player's but not the player's own: the friendly-NPC team.</summary>
    private static bool IsNeutralTeam(Character me, Character other) =>
        other.TeamID != me.TeamID && Character.IsOnFriendlyTeam(me.TeamID, other.TeamID);

    /// <summary>
    /// Whether the player or a crew member, and whether anyone else (alive or just killed, not <paramref name="exclude"/>
    /// nor <paramref name="alsoExclude"/>), is in the line of <paramref name="direction"/> from <paramref name="from"/>:
    /// within the cone's widening and the body's own reach of it, up to <paramref name="range"/>.
    /// </summary>
    private static (bool Crew, bool Others) Line(Character me, Vector2 from, Vector2 direction, float cone, float range, Character? exclude, Character? alsoExclude = null)
    {
        direction.Normalize();
        float spread = MathF.Tan(cone);
        double now = Timing.TotalTime;
        bool crew = false, others = false;
        foreach (Character other in Character.CharacterList)
        {
            bool isCrew = (other == me || other.TeamID == me.TeamID) && !other.IsDead && !other.Removed && other != exclude && other != alsoExclude;
            if (!isCrew && !Fought(me, other, exclude, alsoExclude, now))
            {
                continue;
            }
            float extent = isCrew ? 50f : Extent(other);
            Vector2 toward = other.WorldPosition - from;
            float along = Vector2.Dot(toward, direction);
            if (along < -extent || along > range + extent)
            {
                continue;
            }
            float side = (toward - direction * along).Length();
            if (side <= extent + MathF.Max(along, 0f) * spread)
            {
                crew |= isCrew;
                others |= !isCrew;
            }
        }
        return (crew, others);
    }

    /// <summary>The player or a crew member is in the line, and nobody else anywhere in it (a guard aiming at a prisoner past the crew is not aiming at the crew).</summary>
    private static bool AimedAtCrew(Character me, Vector2 from, Vector2 direction, float cone, float range, Character aimer)
    {
        var (crew, others) = Line(me, from, direction, cone, range, aimer);
        return crew && !others;
    }

    private static bool HoldsMelee(Character character)
    {
        foreach (Item held in character.HeldItems)
        {
            if (Intel.Blows.MeleeOrRestraints(held, restraints: true))
            {
                return true;
            }
        }
        return false;
    }

    private static bool HoldsRangedWeapon(Character character)
    {
        foreach (Item held in character.HeldItems)
        {
            if (held.GetComponent<RangedWeapon>() is not null)
            {
                return true;
            }
        }
        return false;
    }
}
