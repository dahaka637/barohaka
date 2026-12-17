using Barohaka.Core.Relations;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class SnapshotTests
{
    private static RelationEntry Entry(ushort id, Relation relation = Relation.Neutral, byte state = 0) =>
        new(id, relation, RelationReason.Team, state, 0, IsSubmarine: false);

    [Test]
    public static void ANewViewer_GetsTheWholeSnapshot_ThenOnlyChanges()
    {
        var book = new SnapshotBook<string>();
        var now = new List<RelationEntry> { Entry(3), Entry(1) };
        Check.True(book.Changed("ana", now), "first time: send");
        Check.True(book.Changed("bia", now), "another viewer has her own");
        Check.False(book.Changed("ana", [Entry(1), Entry(3)]), "the same, in another order: nothing to send");
        Check.True(book.Changed("ana", [Entry(1), Entry(3, Relation.Hostile)]), "a relation changed");
        Check.True(book.Changed("ana", [Entry(1), Entry(3, Relation.Hostile, state: 2)]), "a state changed");
        Check.True(book.Changed("ana", [Entry(1)]), "someone left the snapshot");
        Check.True(book.Changed("ana", [Entry(1), Entry(7)]), "someone came in");
        book.Forget("ana");
        Check.True(book.Changed("ana", [Entry(1), Entry(7)]), "forgotten: the whole snapshot again");
    }

    [Test]
    public static void Comparing_DoesNotAllocateOnceWarm()
    {
        var book = new SnapshotBook<string>();
        var now = new List<RelationEntry> { Entry(3), Entry(1), Entry(2) };
        book.Changed("ana", now);
        book.Changed("ana", now);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            book.Changed("ana", now);
        }
        Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
