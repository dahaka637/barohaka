using Barohaka.Core.Spawning;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class SpawnProtocolTests
{
    /// <summary>The console's own splitting for these commands: on spaces, keeping quoted text whole.</summary>
    private static string[] Split(string command)
    {
        var args = new List<string>();
        string current = "";
        bool quoted = false;
        foreach (char c in command.Trim())
        {
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (c == ' ' && !quoted)
            {
                args.Add(current);
                current = "";
            }
            else
            {
                current += c;
            }
        }
        args.Add(current);
        return args.ToArray();
    }

    [Test]
    public static void Request_RoundTripsThroughTheConsole()
    {
        Check.True(SpawnProtocol.TryBuild(new SpawnRequest("fraggrenade", SpawnDestination.Inventory, 3, 7), out string command));
        Check.Equal("f3spawn \"fraggrenade\" inventory 3 7", command);
        string[] parts = Split(command);
        Check.Equal(SpawnProtocol.Command, parts[0]);
        Check.True(SpawnProtocol.TryParse(parts[1..], out SpawnRequest request));
        Check.Equal(new SpawnRequest("fraggrenade", SpawnDestination.Inventory, 3, 7), request);

        // A modded identifier with spaces stays one argument; the amount is held to the limit.
        Check.True(SpawnProtocol.TryBuild(new SpawnRequest("my rifle", SpawnDestination.Cursor, 500, 1), out command));
        Check.True(SpawnProtocol.TryParse(Split(command)[1..], out request));
        Check.Equal(new SpawnRequest("my rifle", SpawnDestination.Cursor, SpawnProtocol.MaxAmount, 1), request);
    }

    [Test]
    public static void Request_RefusesWhatTheConsoleCannotCarryOrAnyoneShouldSend()
    {
        Check.False(SpawnProtocol.TryBuild(new SpawnRequest("", SpawnDestination.Inventory, 1, 1), out _));
        Check.False(SpawnProtocol.TryBuild(new SpawnRequest("bad\"id", SpawnDestination.Inventory, 1, 1), out _));
        Check.False(SpawnProtocol.TryBuild(new SpawnRequest("bad\\id", SpawnDestination.Inventory, 1, 1), out _));
        Check.False(SpawnProtocol.TryParse(["fraggrenade", "inventory"], out _), "too few");
        Check.False(SpawnProtocol.TryParse(["fraggrenade", "everywhere", "1"], out _), "unknown destination");
        Check.False(SpawnProtocol.TryParse(["fraggrenade", "inventory", "0"], out _), "nothing");
        Check.False(SpawnProtocol.TryParse(["fraggrenade", "inventory", "101"], out _), "too many");
        Check.False(SpawnProtocol.TryParse(["fraggrenade", "inventory", "-3"], out _), "negative");
        Check.True(SpawnProtocol.TryParse(["fraggrenade", "cursor", "2"], out SpawnRequest old), "the predecessor's three arguments");
        Check.Equal(0, old.Ticket);
    }

    [Test]
    public static void Reply_RoundTrips()
    {
        SpawnReply[] replies =
        [
            new(4, SpawnOutcome.Delivered, 3, 2, "fraggrenade"),
            new(5, SpawnOutcome.Placed, 2, 0, "my rifle"),
            new(6, SpawnOutcome.NoCharacter),
            new(7, SpawnOutcome.Unknown, Identifier: "nosuchthing"),
            new(8, SpawnOutcome.Invalid),
        ];
        foreach (SpawnReply reply in replies)
        {
            string line = SpawnProtocol.Format(reply);
            Check.True(line.StartsWith(SpawnProtocol.ReplyPrefix, StringComparison.Ordinal), line);
            Check.True(SpawnProtocol.TryParseReply(line, out SpawnReply read), line);
            Check.Equal(reply, read);
        }
        Check.False(SpawnProtocol.TryParseReply("Command \"f3spawn\" not found.", out _), "the game's own lines");
        Check.False(SpawnProtocol.TryParseReply("[F3] Gerados 3 × Granada: 3 no inventário.", out _), "the predecessor's wording");
        Check.False(SpawnProtocol.TryParseReply(null, out _));
    }
}
