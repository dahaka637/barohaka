namespace Barohaka.Core.Relations;

/// <summary>One change between two snapshots: a contact's relation before (null: it was not there) and after (null: it left).</summary>
public readonly record struct RelationChange(ushort Id, Relation? Before, Relation? After);

/// <summary>
/// The player's side of the authority's snapshots: each one replaces the last whole. A contact not in the current snapshot
/// (out of the game's range for this player, or before the first snapshot) reads as its provisional relation, never as
/// a verdict it had before.
/// </summary>
public sealed class RelationTable
{
    private static readonly Comparison<RelationChange> ById = static (a, b) => a.Id.CompareTo(b.Id);

    private Dictionary<ushort, RelationEntry> current = [];
    private Dictionary<ushort, RelationEntry> previous = [];

    /// <summary>The contact's entry, when the current snapshot has it.</summary>
    public bool TryGet(ushort id, out RelationEntry entry) => current.TryGetValue(id, out entry);

    /// <summary>The contact's relation and why: the snapshot's, or <paramref name="provisional"/>, marked so.</summary>
    public (Relation Relation, RelationReason Reasons) Of(ushort id, Relation provisional) =>
        current.TryGetValue(id, out RelationEntry entry) ? (entry.Relation, entry.Reasons) : (provisional, RelationReason.Provisional);

    /// <summary>How many contacts of the current snapshot carry <paramref name="reason"/> (the player's grudges, say).</summary>
    public int CountWith(RelationReason reason)
    {
        int count = 0;
        foreach (RelationEntry entry in current.Values)
        {
            count += (entry.Reasons & reason) != 0 ? 1 : 0;
        }
        return count;
    }

    /// <summary>Replaces the snapshot with <paramref name="snapshot"/>; <paramref name="changes"/> receives what changed, by id (cleared first).</summary>
    public void Replace(IReadOnlyList<RelationEntry> snapshot, List<RelationChange> changes)
    {
        changes.Clear();
        (previous, current) = (current, previous);
        current.Clear();
        foreach (RelationEntry entry in snapshot)
        {
            current[entry.Id] = entry;
            if (!previous.TryGetValue(entry.Id, out RelationEntry before))
            {
                changes.Add(new RelationChange(entry.Id, null, entry.Relation));
            }
            else if (before.Relation != entry.Relation)
            {
                changes.Add(new RelationChange(entry.Id, before.Relation, entry.Relation));
            }
        }
        foreach (var (id, before) in previous)
        {
            if (!current.ContainsKey(id))
            {
                changes.Add(new RelationChange(id, before.Relation, null));
            }
        }
        changes.Sort(ById);
    }

    /// <summary>Forgets every snapshot (a new round, the mod stopping).</summary>
    public void Clear()
    {
        current.Clear();
        previous.Clear();
    }
}
