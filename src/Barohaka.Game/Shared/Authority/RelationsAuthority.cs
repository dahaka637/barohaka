using Barohaka.Core.Relations;
using Barohaka.World;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace Barohaka.Authority;

/// <summary>Someone the authority decides for: a key that names them (a client on the server, the player alone), their character and, spectating, where they look.</summary>
internal readonly record struct Viewer(object Key, Character? Character, Vector2? Spectating);

/// <summary>
/// Relations and creatures' intent, decided where the game decides (design §6.6): on the server for each client, alone in
/// the player's own game. It reads the frame the runtime refreshed this tick. Every <see cref="Interval"/> it builds each viewer's snapshot (every character the game sends
/// them, every submarine) and hands it over only when it changed. It never tells anyone of a character the game would not
/// send them, and a creature's target only as a category.
/// </summary>
internal sealed class RelationsAuthority(WorldFrame frame, Blows blows, Action<Viewer, List<RelationEntry>> deliver)
{
    /// <summary>Seconds between snapshots (at most 4 a second).</summary>
    public const double Interval = 0.25;

    private readonly SnapshotBook<object> sent = new();
    private readonly List<RelationEntry> entries = [];
    private readonly HashSet<object> present = [];
    private readonly List<object> gone = [];
    private double last = double.NegativeInfinity;

    /// <summary>Decides for <paramref name="viewers"/> when <see cref="Interval"/> has passed; forgets viewers no longer there.</summary>
    public void Update(double now, IReadOnlyList<Viewer> viewers)
    {
        if (now - last < Interval)
        {
            return;
        }
        last = now;
        blows.Prune();
        present.Clear();
        foreach (Viewer viewer in viewers)
        {
            present.Add(viewer.Key);
            Build(viewer);
            if (sent.Changed(viewer.Key, entries))
            {
                deliver(viewer, entries);
            }
        }
        gone.Clear();
        foreach (object key in sent.Viewers)
        {
            if (!present.Contains(key))
            {
                gone.Add(key);
            }
        }
        foreach (object key in gone)
        {
            sent.Forget(key);
        }
    }

    /// <summary>The viewer gets the whole snapshot next (their round started after it was sent).</summary>
    public void Forget(object key) => sent.Forget(key);

    /// <summary>Every viewer gets the whole snapshot next (a new round).</summary>
    public void Reset() => sent.Clear();

    private void Build(Viewer viewer)
    {
        entries.Clear();
        Character? me = viewer.Character;
        foreach (Character other in frame.Characters)
        {
            if (other == me || !Relevance.Sees(me, viewer.Spectating, other))
            {
                continue;
            }
            Relation relation = Relation.Neutral;
            RelationReason reasons = RelationReason.Provisional;
            byte state = 0;
            byte target = 0;
            if (me is not null)
            {
                (relation, reasons) = RelationRules.Decide(FactReader.Of(me, other, blows.Of(me, other)));
                (state, IntentTarget intent) = CreatureIntent.Of(other, me);
                target = (byte)intent;
            }
            entries.Add(new RelationEntry(other.ID, relation, reasons, state, target, IsSubmarine: false));
        }
        if (me is null)
        {
            return;
        }
        foreach (Submarine sub in frame.Submarines)
        {
            var (relation, reasons) = SubmarineRules.Decide(FactReader.Of(me, sub, frame));
            entries.Add(new RelationEntry(sub.ID, relation, reasons, 0, 0, IsSubmarine: true));
        }
    }
}
