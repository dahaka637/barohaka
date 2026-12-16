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
/// Submarines, as the game's own turrets judge them (<c>Turret.IsAllowedToShootAtSub</c>): the own one and the own
/// team's are friendly; outposts, wrecks, ruins and beacon stations are places, never hostile as a whole (whoever is
/// inside is judged one by one); a submarine of a team hostile to the player's is hostile (pirates, PvP, the attacks on a
/// player's outpost, travelling ones included: team 2; the outpost defence's: no team); any other is hostile only while
/// someone aboard is hostile by the game's own state (<see cref="HostileByGame"/>), else neutral (the encounter
/// submarines: transports, patrols, raids, team FriendlyNPC).
/// </para>
/// <para>
/// A neutral crew turns on the players when they damage its submarine or its people, but only the server judges that
/// (a client applies no hull damage with an attacker, and an NPC's hostile teams are never sent): on a client the sign is
/// its guns. A round from another submarine's turret flying at the player's submarine, no creature or stranger in its
/// way, makes that submarine hostile for the round, as the game's turrets fire only on what their crew holds hostile.
/// Submarine verdicts are cached briefly; each change is written with its reason to hostility-log.txt.
/// </para>
/// </summary>
internal sealed class Hostility(AimLog? log = null)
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
    /// <summary>How far a submarine's round is followed toward the player's submarine, display units (1 km).</summary>
    private const float SubmarineFireRange = 100000f;

    private readonly Dictionary<Submarine, Verdict> submarines = new();
    private readonly Dictionary<Submarine, string> logged = new();
    private readonly HashSet<Submarine> firedAtUs = [];

    /// <summary>A submarine's relation, why, and its label (its name, and its mission's when it has one).</summary>
    private readonly record struct Verdict(Relation Relation, string Reason, string Label, double At);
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

    public Relation Of(Character me, Submarine sub, double now) => VerdictOf(me, sub, now).Relation;

    /// <summary>The submarine's name, and its mission's when it is an encounter's (the game's own name for it).</summary>
    public string Label(Character me, Submarine sub, double now) => VerdictOf(me, sub, now).Label;

    private Verdict VerdictOf(Character me, Submarine sub, double now)
    {
        if (submarines.TryGetValue(sub, out Verdict cached) && now - cached.At < SubmarineVerdictSeconds)
        {
            return cached;
        }
        Relation relation = Classify(me, sub, out string reason);
        SubmarineEncounterMission? mission = MissionOf(sub);
        string name = sub.Info?.DisplayName.Value ?? "";
        string label = mission is null ? name : $"{name} · {mission.Name.Value}";
        var verdict = new Verdict(relation, reason, label, now);
        submarines[sub] = verdict;
        Record(sub, verdict, mission);
        return verdict;
    }

    /// <summary>The encounter mission <paramref name="sub"/> belongs to (its submarine, or one docked to it), if any.</summary>
    private static SubmarineEncounterMission? MissionOf(Submarine sub)
    {
        foreach (Mission mission in GameMain.GameSession?.Missions ?? [])
        {
            if (mission is SubmarineEncounterMission { MissionSub: { } own } encounter && (own == sub || own.DockedTo.Contains(sub)))
            {
                return encounter;
            }
        }
        return null;
    }

    /// <summary>Closes hostility-log.txt (the runtime stopping): a copy started later opens it again.</summary>
    public void Close() => log?.Close();

    /// <summary>A line in hostility-log.txt when a submarine's verdict or its reason changes.</summary>
    private void Record(Submarine sub, in Verdict verdict, SubmarineEncounterMission? mission)
    {
        string key = $"{verdict.Relation}|{verdict.Reason}";
        if (log is null || logged.TryGetValue(sub, out string? before) && before == key)
        {
            return;
        }
        logged[sub] = key;
        log.Begin("submarine").Append(" name=").Append(sub.Info?.Name).Append(" id=").Append(sub.ID)
            .Append(" type=").Append(sub.Info?.Type).Append(" team=").Append(sub.TeamID)
            .Append(" mission=").Append(mission?.Prefab.Identifier.Value ?? "-").Append(" missionTeam=").Append(mission?.Team.ToString() ?? "-")
            .Append(" player=").Append(Character.Controlled?.TeamID)
            .Append(" -> ").Append(verdict.Relation).Append(" (").Append(verdict.Reason).Append(')');
        log.Flush();
    }

    /// <summary>Hostile whatever happened: a husk to the undisguised, or a team the player's is not friendly with.</summary>
    private static bool HostileByNature(Character me, Character other) =>
        other.IsHusk && !me.IsDisguisedAsHusk || !Character.IsOnFriendlyTeam(me.TeamID, other.TeamID);

    public void Clear()
    {
        submarines.Clear();
        logged.Clear();
        firedAtUs.Clear();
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
        firedAtUs.Clear();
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

    private Relation Classify(Character me, Submarine sub, out string reason)
    {
        if (sub == me.Submarine || sub.TeamID == me.TeamID && sub.TeamID != CharacterTeamType.None)
        {
            reason = "own side";
            return Relation.Friendly;
        }
        if (IsPlace(sub))
        {
            reason = "a place";
            return Relation.Neutral;
        }
        if (sub.TeamID is not CharacterTeamType.None && !Character.IsOnFriendlyTeam(me.TeamID, sub.TeamID))
        {
            reason = "enemy team";
            return Relation.Hostile;
        }
        if (sub.Info?.Type == SubmarineType.AIControlled && sub.TeamID == CharacterTeamType.None)
        {
            reason = "AI submarine without a team";
            return Relation.Hostile;
        }
        if (firedAtUs.Contains(sub))
        {
            reason = "its guns fired at the player's submarine";
            return Relation.Hostile;
        }
        foreach (Character character in Character.CharacterList)
        {
            if (character.Submarine == sub && !character.IsDead && character.IsHuman && HostileByGame(me, character, out string why))
            {
                reason = $"aboard: {character.Name}, {why}";
                return Relation.Hostile;
            }
        }
        reason = "no one hostile aboard";
        return Relation.Neutral;
    }

    /// <summary>
    /// Someone aboard another submarine hostile by the game's own state: an enemy team (an event changed it, or a boarder),
    /// or the game's rule (a hostile faction it does not ignore, a team it holds hostile). The mod's own reading of one
    /// person (an aim, a shot, blows) marks that person only: it never turns a neutral submarine as a whole, so its guns,
    /// the map and the fire-control framing leave a neutral crew alone for one sailor's sake.
    /// </summary>
    private static bool HostileByGame(Character me, Character other, out string why)
    {
        if (!Character.IsOnFriendlyTeam(me.TeamID, other.TeamID))
        {
            why = "enemy team";
            return true;
        }
        if (other.TeamID != me.TeamID && !other.IsPet && !other.IsEscorted && !HumanAIController.IsFriendly(me, other))
        {
            why = "the game's rule (hostile faction, or holds the player's team hostile)";
            return true;
        }
        why = "";
        return false;
    }

    /// <summary>Outposts, wrecks, ruins and beacon stations: places, never hostile as a whole.</summary>
    private static bool IsPlace(Submarine sub) =>
        sub.Info is { } info && (info.IsOutpost || info.Type is SubmarineType.Wreck or SubmarineType.Ruin or SubmarineType.BeaconStation);

    /// <summary>
    /// A round was launched (DoLaunch postfix): an NPC firing it toward the player or the crew, nobody else in its way,
    /// turns hostile; a turret of another submarine firing it at the player's submarine turns that submarine hostile.
    /// </summary>
    public void NoteLaunch(Projectile projectile)
    {
        Character? me = Character.Controlled;
        if (me is null || projectile.Item.body is not { } body || body.LinearVelocity.LengthSquared() <= 1e-4f)
        {
            return;
        }
        Vector2 velocity = body.LinearVelocity;
        Character? user = projectile.User;
        if (user is not null && user != me && Provokable(me, user) && AimedAtCrew(me, projectile.Item.WorldPosition, velocity, ShotCone, ShotRange, user))
        {
            Provoke(user);
        }
        NoteSubmarineFire(me, projectile, velocity);
    }

    /// <summary>
    /// A round from a turret of another submarine (not the player's side, not a place) whose line meets the player's
    /// submarine's hull within <see cref="SubmarineFireRange"/>, tested as the game's turrets test their own line of fire
    /// (<c>Submarine.PickBody</c> on the submarine's collision body), with no creature, stranger or turret target (eggs,
    /// anomalies) near that line up to a little past the hull: that submarine is fighting the players. A crew of the
    /// friendly-NPC team never fires through a hull it holds friendly, so a round that meets the player's hull was meant
    /// for it or for something on it.
    /// </summary>
    private void NoteSubmarineFire(Character me, Projectile projectile, Vector2 velocity)
    {
        Submarine? shooter = projectile.Launcher?.Submarine;
        Submarine? ours = me.Submarine ?? Submarine.MainSub;
        if (shooter is null || ours is null || shooter == ours || shooter.TeamID == me.TeamID || IsPlace(shooter) || firedAtUs.Contains(shooter)
            || ours.DockedTo.Contains(shooter) || projectile.Launcher!.GetComponent<Turret>() is null)
        {
            return;
        }
        Vector2 from = projectile.Item.WorldPosition, direction = Vector2.Normalize(velocity);
        Vector2 start = FarseerPhysics.ConvertUnits.ToSimUnits(from), end = FarseerPhysics.ConvertUnits.ToSimUnits(from + direction * SubmarineFireRange);
        if (Submarine.PickBody(start, end, null, FarseerPhysics.Dynamics.Category.Cat1, ignoreSensors: true, f => f.Body.UserData == ours) is null)
        {
            return;
        }
        float reach = FarseerPhysics.ConvertUnits.ToDisplayUnits(Vector2.Distance(start, Submarine.LastPickedPosition)) + HullMargin;
        if (Line(me, from, direction, ShotCone, reach, projectile.User, aboard: shooter).Others || TurretTargetNear(from, direction, reach, shooter))
        {
            return;
        }
        firedAtUs.Add(shooter);
        submarines.Remove(shooter);
    }

    /// <summary>Past the point a round meets the hull, how far something clinging to it may be, display units (5 m).</summary>
    private const float HullMargin = 500f;

    /// <summary>An item turrets fire at (a crawler egg, an anomaly) near the line, not aboard the shooter.</summary>
    private static bool TurretTargetNear(Vector2 from, Vector2 direction, float range, Submarine shooter)
    {
        float spread = MathF.Tan(ShotCone);
        foreach (Item item in Item.TurretTargetItems)
        {
            if (item.Removed || item.Submarine == shooter)
            {
                continue;
            }
            Vector2 toward = item.WorldPosition - from;
            float along = Vector2.Dot(toward, direction);
            if (along >= 0f && along <= range && (toward - direction * along).Length() <= 100f + along * spread)
            {
                return true;
            }
        }
        return false;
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
    private static (bool Crew, bool Others) Line(Character me, Vector2 from, Vector2 direction, float cone, float range, Character? exclude, Character? alsoExclude = null,
        Submarine? aboard = null)
    {
        direction.Normalize();
        float spread = MathF.Tan(cone);
        double now = Timing.TotalTime;
        bool crew = false, others = false;
        foreach (Character other in Character.CharacterList)
        {
            bool isCrew = (other == me || other.TeamID == me.TeamID) && !other.IsDead && !other.Removed && other != exclude && other != alsoExclude;
            if (!isCrew && !Fought(me, other, exclude, alsoExclude, now) || aboard is not null && other.Submarine == aboard)
            {
                continue; // (the shooter's own people are no one it shoots at)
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
