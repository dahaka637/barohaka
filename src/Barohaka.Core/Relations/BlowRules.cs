namespace Barohaka.Core.Relations;

/// <summary>What the game says of one blow that landed (its OnAttacked, after the friendly-fire filter).</summary>
/// <param name="HasAttacker">Someone dealt it (not fire, pressure, a machine).</param>
/// <param name="SameCharacter">The attacker is the victim.</param>
/// <param name="Damage">The damage the game counted (0 or less: care, or a karma-only result).</param>
/// <param name="Allies">Victim and attacker are on friendly teams (a hostile's blow makes no grudge: it is hostile already).</param>
/// <param name="VictimIsPlayer">The victim is a player.</param>
/// <param name="AttackerIsPlayer">The attacker is a player.</param>
/// <param name="AttackerHoldsWeapon">The attacker holds a hand weapon (a gun or a melee weapon).</param>
/// <param name="AttackerAtStation">The attacker operates a station (a turret's periscope): the round is the turret's.</param>
public readonly record struct BlowFacts(bool HasAttacker, bool SameCharacter, float Damage, bool Allies, bool VictimIsPlayer, bool AttackerIsPlayer,
    bool AttackerHoldsWeapon, bool AttackerAtStation);

/// <summary>Where a blow goes: each player's grudge book it concerns, and whether it is certain or only presumed.</summary>
public readonly record struct BlowVerdict(bool VictimsBook, bool AttackersBook, bool Certain)
{
    /// <summary>It goes into some book.</summary>
    public bool Counts => VictimsBook || AttackersBook;
}

/// <summary>
/// Judges a blow between allies for the grudge rules. Only damage counts (care heals), only between allies, and only into
/// a player's book. What the attacker does with a weapon in hand is certain; a round from a turret the attacker operates,
/// or a blow with nothing in hand (a thrown grenade's blast), is only presumed, so one stray hit is forgiven
/// (<see cref="GrudgeBook{TKey}"/>).
/// </summary>
public static class BlowRules
{
    /// <summary>The verdict.</summary>
    public static BlowVerdict Judge(in BlowFacts f)
    {
        if (!f.HasAttacker || f.SameCharacter || f.Damage <= 0f || !f.Allies)
        {
            return default;
        }
        return new BlowVerdict(f.VictimIsPlayer, f.AttackerIsPlayer, Certain: f.AttackerHoldsWeapon && !f.AttackerAtStation);
    }
}
