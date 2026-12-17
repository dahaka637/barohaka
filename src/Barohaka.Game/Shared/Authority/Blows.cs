using Barohaka.Core.Relations;
using Barotrauma;
using Barotrauma.Items.Components;

namespace Barohaka.Authority;

/// <summary>
/// Grudges from blows the game confirms: the game calls each character's OnAttacked after its friendly-fire filter, so a
/// blow it would not let land never counts. Each blow is judged by <see cref="BlowRules"/> (only damage, only between
/// allies, certain only with a weapon in hand) into the books of the players it concerns. A handler is the game's
/// callback, so it catches what it throws; a removed character's handler and book go at the next prune.
/// </summary>
internal sealed class Blows(Func<double> clock, Action<Exception> report)
{
    private readonly Dictionary<Character, Character.OnAttackedHandler> handlers = [];
    private readonly Dictionary<Character, GrudgeBook<Character>> books = [];
    private readonly List<Character> gone = [];

    /// <summary>Listens to <paramref name="character"/>'s blows (each character once).</summary>
    public void Watch(Character character)
    {
        if (character.Removed || handlers.ContainsKey(character))
        {
            return;
        }
        Character.OnAttackedHandler handler = (attacker, result) =>
        {
            try
            {
                Landed(character, attacker, result.Damage);
            }
            catch (Exception e)
            {
                report(e);
            }
        };
        handlers[character] = handler;
        character.OnAttacked += handler;
    }

    /// <summary>What <paramref name="player"/>'s book holds against <paramref name="other"/>.</summary>
    public Grudge Of(Character player, Character other) => books.TryGetValue(player, out GrudgeBook<Character>? book) ? book.Of(other, clock()) : Grudge.None;

    /// <summary>Forgives everyone in <paramref name="player"/>'s book (the player's own reset).</summary>
    public void Forgive(Character player) => books.Remove(player);

    /// <summary>Lets go of removed characters (their handlers, their books) and drops the removed and dead from every book.</summary>
    public void Prune()
    {
        gone.Clear();
        foreach (Character character in handlers.Keys)
        {
            if (character.Removed)
            {
                gone.Add(character);
            }
        }
        foreach (Character character in gone)
        {
            character.OnAttacked -= handlers[character];
            handlers.Remove(character);
            books.Remove(character);
        }
        double now = clock();
        foreach (GrudgeBook<Character> book in books.Values)
        {
            book.Prune(c => c.Removed || c.IsDead, now);
        }
    }

    /// <summary>Stops listening and forgets everything.</summary>
    public void Stop()
    {
        foreach (var (character, handler) in handlers)
        {
            character.OnAttacked -= handler;
        }
        handlers.Clear();
        books.Clear();
    }

    private void Landed(Character victim, Character? attacker, float damage)
    {
        BlowVerdict verdict = BlowRules.Judge(new BlowFacts(
            HasAttacker: attacker is not null,
            SameCharacter: attacker == victim,
            Damage: damage,
            Allies: attacker is not null && Character.IsOnFriendlyTeam(victim, attacker),
            VictimIsPlayer: victim.IsPlayer,
            AttackerIsPlayer: attacker?.IsPlayer == true,
            AttackerHoldsWeapon: attacker is not null && HoldsWeapon(attacker),
            AttackerAtStation: attacker?.SelectedItem?.GetComponent<Controller>() is not null));
        if (!verdict.Counts)
        {
            return;
        }
        double now = clock();
        if (verdict.VictimsBook)
        {
            Book(victim).Note(attacker!, now, damage, theyStruck: true, verdict.Certain);
        }
        if (verdict.AttackersBook)
        {
            Book(attacker!).Note(victim, now, damage, theyStruck: false, verdict.Certain);
        }
    }

    private static bool HoldsWeapon(Character character)
    {
        foreach (Item held in character.HeldItems)
        {
            // A gun, or anything the game files as a weapon (the melee ones: its MeleeWeapon is internal).
            if (held.GetComponent<RangedWeapon>() is not null || held.Prefab.Category.HasFlag(MapEntityCategory.Weapon))
            {
                return true;
            }
        }
        return false;
    }

    private GrudgeBook<Character> Book(Character player)
    {
        if (!books.TryGetValue(player, out GrudgeBook<Character>? book))
        {
            books[player] = book = new GrudgeBook<Character>();
        }
        return book;
    }
}
