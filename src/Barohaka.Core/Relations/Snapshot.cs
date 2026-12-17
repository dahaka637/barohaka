namespace Barohaka.Core.Relations;

/// <summary>One character or submarine in a player's snapshot: its id, relation and why, and for a creature its state and target.</summary>
/// <param name="Id">The game's entity id.</param>
/// <param name="Relation">Its relation to the player.</param>
/// <param name="Reasons">Why.</param>
/// <param name="State">A creature's AI state (the game's AIState), 0 for others.</param>
/// <param name="Target">What a creature is after (the mod's IntentTarget), 0 for others.</param>
/// <param name="IsSubmarine">A submarine, not a character.</param>
public readonly record struct RelationEntry(ushort Id, Relation Relation, RelationReason Reasons, byte State, byte Target, bool IsSubmarine);

/// <summary>
/// The last snapshot sent to each viewer, so a snapshot goes out only when it changed (and whole: never a difference to
/// patch). Entries are compared by id, whatever their order; a viewer seen for the first time, or forgotten, gets the whole.
/// </summary>
public sealed class SnapshotBook<TViewer> where TViewer : notnull
{
    private static readonly Comparison<RelationEntry> ById = static (a, b) => a.Id.CompareTo(b.Id);

    private readonly Dictionary<TViewer, List<RelationEntry>> sent = [];

    /// <summary>
    /// True when <paramref name="current"/> differs from what <paramref name="viewer"/> was last sent; then it is kept as
    /// sent. <paramref name="current"/> is sorted by id in place.
    /// </summary>
    public bool Changed(TViewer viewer, List<RelationEntry> current)
    {
        current.Sort(ById);
        if (sent.TryGetValue(viewer, out List<RelationEntry>? last) && Same(last, current))
        {
            return false;
        }
        if (last is null)
        {
            sent[viewer] = last = new List<RelationEntry>(current.Count);
        }
        last.Clear();
        last.AddRange(current);
        return true;
    }

    /// <summary>Forgets a viewer (gone, or a new round): it gets the whole snapshot next.</summary>
    public void Forget(TViewer viewer) => sent.Remove(viewer);

    /// <summary>Forgets every viewer.</summary>
    public void Clear() => sent.Clear();

    /// <summary>The viewers that have a snapshot kept (to forget those gone).</summary>
    public IEnumerable<TViewer> Viewers => sent.Keys;

    private static bool Same(List<RelationEntry> a, List<RelationEntry> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }
        return true;
    }
}
