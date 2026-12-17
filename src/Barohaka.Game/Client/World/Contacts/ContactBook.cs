using Barohaka.World.Contacts;
using Barohaka.Client.Platform;
using Barohaka.World.Weapon;
using Barohaka.Core.Aim;
using Barohaka.Core.Relations;
using Barohaka.Core.Settings;
using Barohaka.Core.Targeting;
using Barohaka.World;
using Barotrauma;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Client.World.Contacts;

/// <summary>
/// The contacts the weapon could shoot: discovered a few times a second from the world read this tick, with each one's
/// relation from the authority (RelationsView), and forgotten by the core's rules. Reading where each is happens every
/// tick, for the ones in use only (<see cref="ContactReading"/>).
/// </summary>
internal sealed class ContactBook(WorldFrame frame, RelationsView relations)
{
    private readonly Dictionary<int, Contact> contacts = new();
    private readonly List<Contact> list = [];
    private readonly List<int> forget = [];
    private double nextScan;

    /// <summary>The contacts known now.</summary>
    public List<Contact> Contacts => list;

    /// <summary>Who counts as a target (the settings' choice).</summary>
    public TargetFilter Filter { get; set; }

    /// <summary>
    /// Only targets in sight (some of them on screen) are seen: the aim then predicts and locks nothing off screen. One that
    /// leaves the screen is let go as anyone unseen is (ContactRules.ForgetAfter), so one skimming the edge keeps the lock.
    /// </summary>
    public bool SightOnly { get; set; }

    /// <summary>The one kept while down in the critical stage (the player firing at it with the lock on it), or -1.</summary>
    public int KeepWhileDown { get; set; } = -1;

    public bool TryGet(int id, out Contact contact) => contacts.TryGetValue(id, out contact!);

    public void Clear()
    {
        contacts.Clear();
        list.Clear();
        nextScan = 0;
    }

    /// <summary>
    /// Discovers contacts when due; always forgets the stale. <paramref name="reachable"/> says whether a held weapon's round
    /// reaches someone in another physics space (through a breach or an open hatch).
    /// </summary>
    public void Update(Character me, in WeaponState weapon, double now, Predicate<Character> reachable)
    {
        if (now >= nextScan)
        {
            nextScan = now + ContactRules.ScanInterval;
            if (weapon.Kind == WeaponKind.Handheld)
            {
                DiscoverForHandheld(me, weapon, now, reachable);
            }
            else
            {
                DiscoverForTurret(me, weapon, now);
            }
        }
        forget.Clear();
        foreach (Contact contact in list)
        {
            Character? character = contact.Character;
            if (ContactRules.Forget(contact.LastSeen, now, gone: contact.Entity.Removed, dead: character is { IsDead: true },
                down: character is not null && ContactRules.Down(character.Vitality, character.ID, KeepWhileDown)))
            {
                forget.Add(contact.Id);
            }
        }
        foreach (int id in forget)
        {
            list.Remove(contacts[id]);
            contacts.Remove(id);
        }
    }

    private void DiscoverForTurret(Character me, in WeaponState weapon, double now)
    {
        Submarine? own = weapon.Item.Submarine;
        Vector2 origin = weapon.PivotDisplay;
        float range = ContactRules.MaxRange * 100f;
        foreach (Submarine sub in frame.Submarines)
        {
            if (sub == own || own is not null && own.DockedTo.Contains(sub) || sub.PhysicsBody is null
                || Vector2.DistanceSquared(sub.WorldPosition, origin) > range * range || !ContactRules.Accepts(relations.Of(sub).Relation, Filter))
            {
                continue;
            }
            Touch(sub.ID, ContactKind.Submarine, sub, now);
        }
        foreach (Character character in frame.Characters)
        {
            // Only free-swimming characters: anyone inside a hull is behind that hull (its submarine is the target).
            if (!Candidate(me, character) || character.Submarine is not null
                || Vector2.DistanceSquared(character.WorldPosition, origin) > range * range)
            {
                continue;
            }
            Touch(character.ID, character.IsHuman ? ContactKind.Human : ContactKind.Creature, character, now);
        }
    }

    /// <summary>
    /// A held weapon shoots characters in its own physics space (the same submarine, or open water), and those in another
    /// while a round reaches them through a breach or an open hatch; in open water it is aimed at submarines too.
    /// </summary>
    private void DiscoverForHandheld(Character me, in WeaponState weapon, double now, Predicate<Character> reachable)
    {
        float range = ContactRules.HandheldRange * 100f;
        foreach (Character character in frame.Characters)
        {
            if (!Candidate(me, character) || Vector2.DistanceSquared(character.WorldPosition, weapon.PivotDisplay) > range * range
                || character.Submarine != weapon.Frame && !reachable(character))
            {
                continue;
            }
            Touch(character.ID, character.IsHuman ? ContactKind.Human : ContactKind.Creature, character, now);
        }
        if (weapon.Frame is not null)
        {
            return;
        }
        float subRange = ContactRules.MaxRange * 100f;
        foreach (Submarine sub in frame.Submarines)
        {
            if (sub.PhysicsBody is null || Vector2.DistanceSquared(sub.WorldPosition, weapon.PivotDisplay) > subRange * subRange
                || !ContactRules.Accepts(relations.Of(sub).Relation, Filter))
            {
                continue;
            }
            Touch(sub.ID, ContactKind.Submarine, sub, now);
        }
    }

    private bool Candidate(Character me, Character character) =>
        character != me && !character.IsDead && character.Enabled && !character.Removed
        && !ContactRules.Down(character.Vitality, character.ID, KeepWhileDown) && ContactRules.Accepts(relations.Of(character).Relation, Filter);

    /// <summary>
    /// Whether any of <paramref name="entity"/> is on screen: its bounds as last read when it is known, else a submarine's
    /// hull or a character's limbs.
    /// </summary>
    private static bool InSight(Entity entity, Contact? known)
    {
        Rectangle view = GameMain.GameScreen.Cam.WorldView; // world Y up: Y is the view's top
        var (viewMin, viewMax) = (new NumVector2(view.X, view.Y - view.Height), new NumVector2(view.Right, view.Y));
        Vector2 min, max;
        if (known is { } contact && contact.BoundsMax.X > contact.BoundsMin.X)
        {
            (min, max) = (contact.BoundsMin, contact.BoundsMax);
        }
        else if (entity is Submarine sub)
        {
            Rectangle borders = sub.Borders;
            min = sub.WorldPosition + new Vector2(borders.X, borders.Y - borders.Height);
            max = min + new Vector2(borders.Width, borders.Height);
        }
        else if (entity is Character character)
        {
            (min, max) = (character.WorldPosition, character.WorldPosition);
            foreach (Limb limb in character.AnimController.Limbs)
            {
                if (limb is { Removed: false, IsSevered: false })
                {
                    (min, max) = (Vector2.Min(min, limb.WorldPosition), Vector2.Max(max, limb.WorldPosition));
                }
            }
        }
        else
        {
            (min, max) = (entity.WorldPosition, entity.WorldPosition);
        }
        return ContactRules.InView(new NumVector2(min.X, min.Y), new NumVector2(max.X, max.Y), viewMin, viewMax);
    }

    private void Touch(int id, ContactKind kind, Entity entity, double now)
    {
        if (SightOnly && !InSight(entity, contacts.GetValueOrDefault(id)))
        {
            return;
        }
        if (!contacts.TryGetValue(id, out Contact? contact) || contact.Entity != entity)
        {
            if (contact is not null)
            {
                list.Remove(contact);
            }
            contact = new Contact(id, kind, entity);
            contacts[id] = contact;
            list.Add(contact);
        }
        contact.LastSeen = now;
        contact.Hostile = (entity is Submarine sub ? relations.Of(sub).Relation : relations.Of((Character)entity).Relation) == Relation.Hostile;
    }
}
