using Barohaka.Core.Relations;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class RelationTableTests
{
    private static RelationEntry Entry(ushort id, Relation relation, byte target = 0) => new(id, relation, RelationReason.Team, 0, target, false);

    [Test]
    public static void AContactThatLeavesTheSnapshot_FallsBackToTheTeams()
    {
        var table = new RelationTable();
        var changes = new List<RelationChange>();
        table.Replace([Entry(5, Relation.Hostile)], changes);
        Check.Equal(Relation.Hostile, table.Of(5, provisional: Relation.Neutral).Relation);
        table.Replace([], changes);
        var (relation, reasons) = table.Of(5, provisional: Relation.Neutral);
        Check.Equal(Relation.Neutral, relation, "never the last verdict");
        Check.True(reasons.HasFlag(RelationReason.Provisional));
    }

    [Test]
    public static void Snapshots_AreSwappedWhole_AndTheirChangesTold()
    {
        var table = new RelationTable();
        var changes = new List<RelationChange>();
        table.Replace([Entry(1, Relation.Neutral), Entry(2, Relation.Friendly)], changes);
        Check.Equal(2, changes.Count, "both new");
        table.Replace([Entry(1, Relation.Hostile), Entry(3, Relation.Neutral, target: 1)], changes);
        Check.Equal("1:Neutral>Hostile|2:Friendly>-|3:->Neutral",
            string.Join("|", changes.Select(c => $"{c.Id}:{c.Before?.ToString() ?? "-"}>{c.After?.ToString() ?? "-"}")));
        Check.False(table.TryGet(2, out _), "2 is gone");
        Check.True(table.TryGet(3, out RelationEntry three) && three.Target == 1);
        table.Replace([Entry(1, Relation.Hostile), Entry(3, Relation.Neutral, target: 1)], changes);
        Check.Equal(0, changes.Count, "nothing changed");
    }

    [Test]
    public static void Grudges_AreCounted_FromTheCurrentSnapshot()
    {
        var table = new RelationTable();
        var changes = new List<RelationChange>();
        table.Replace([new(1, Relation.Hostile, RelationReason.Grudge | RelationReason.Team, 0, 0, false), new(2, Relation.Friendly, RelationReason.Team, 0, 0, false),
            new(3, Relation.Hostile, RelationReason.Grudge, 0, 0, false)], changes);
        Check.Equal(2, table.CountWith(RelationReason.Grudge), "the Forgive button's number");
        table.Replace([], changes);
        Check.Equal(0, table.CountWith(RelationReason.Grudge));
    }
}
