using System.Globalization;

namespace Barohaka.Core.Spawning;

/// <summary>Where a requested item goes: the requester's inventory (the floor when full), or the cursor they sent.</summary>
public enum SpawnDestination : byte
{
    /// <summary>The requester's character's inventory; what does not fit lands at its feet.</summary>
    Inventory,

    /// <summary>The world position of the requester's cursor.</summary>
    Cursor,
}

/// <summary>What the server did with a request.</summary>
public enum SpawnOutcome : byte
{
    /// <summary>Spawned for the inventory: <see cref="SpawnReply.InInventory"/> of them made it in, the rest lie at the character's feet.</summary>
    Delivered,

    /// <summary>Spawned at the cursor.</summary>
    Placed,

    /// <summary>The requester has no living character in the round.</summary>
    NoCharacter,

    /// <summary>The server has no item with that identifier.</summary>
    Unknown,

    /// <summary>The request could not be read.</summary>
    Invalid,
}

/// <summary>A request: the item's identifier, where it goes, how many, and the requester's number for the answer.</summary>
public readonly record struct SpawnRequest(string Identifier, SpawnDestination Destination, int Amount, int Ticket);

/// <summary>The server's answer to the request numbered <see cref="Ticket"/>.</summary>
public readonly record struct SpawnReply(int Ticket, SpawnOutcome Outcome, int Amount = 0, int InInventory = 0, string Identifier = "");

/// <summary>
/// The F3 catalogue's multiplayer request, a console command of Barohaka's own: <c>f3spawn "identifier"
/// inventory|cursor amount ticket</c>. Not a cheat, unlike the game's <c>spawnitem</c> (which a server refuses until
/// "enablecheats", and which ends Steam achievements): the game's dispatch still lets only the owner, or a client granted
/// the command (<c>givecommandperm</c>), use it. The server answers in the requester's console with
/// <c>[F3] ticket outcome …</c>; the ticket tells the answer apart from older ones. The name and the first three
/// arguments are the predecessor's, so a permission granted for it still applies.
/// </summary>
public static class SpawnProtocol
{
    /// <summary>The console command.</summary>
    public const string Command = "f3spawn";

    /// <summary>Every answer starts with this.</summary>
    public const string ReplyPrefix = "[F3] ";

    /// <summary>Most items in one request.</summary>
    public const int MaxAmount = 100;

    /// <summary>
    /// The command for a request, or false for an identifier the console cannot carry (empty, over 256 characters, or with
    /// a quote, a backslash or a control character; spaces are fine, it is quoted).
    /// </summary>
    public static bool TryBuild(in SpawnRequest request, out string command)
    {
        command = "";
        if (!ValidIdentifier(request.Identifier))
        {
            return false;
        }
        string destination = request.Destination == SpawnDestination.Cursor ? "cursor" : "inventory";
        command = string.Create(CultureInfo.InvariantCulture,
            $"{Command} \"{request.Identifier}\" {destination} {Math.Clamp(request.Amount, 1, MaxAmount)} {request.Ticket}");
        return true;
    }

    /// <summary>
    /// Reads a request's arguments (the command's own name removed, quotes already taken off by the console): the
    /// identifier, the destination, an amount from 1 to <see cref="MaxAmount"/> and, optionally, the ticket (0 without).
    /// </summary>
    public static bool TryParse(IReadOnlyList<string> args, out SpawnRequest request)
    {
        request = default;
        if (args is null || args.Count is < 3 or > 4 || !ValidIdentifier(args[0])
            || !int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out int amount) || amount is < 1 or > MaxAmount)
        {
            return false;
        }
        SpawnDestination destination;
        if (args[1].Equals("inventory", StringComparison.OrdinalIgnoreCase))
        {
            destination = SpawnDestination.Inventory;
        }
        else if (args[1].Equals("cursor", StringComparison.OrdinalIgnoreCase))
        {
            destination = SpawnDestination.Cursor;
        }
        else
        {
            return false;
        }
        int ticket = 0;
        if (args.Count == 4 && !int.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out ticket))
        {
            return false;
        }
        request = new SpawnRequest(args[0], destination, amount, ticket);
        return true;
    }

    /// <summary>The answer line for <paramref name="reply"/>.</summary>
    public static string Format(in SpawnReply reply) => reply.Outcome switch
    {
        SpawnOutcome.Delivered => string.Create(CultureInfo.InvariantCulture, $"{ReplyPrefix}{reply.Ticket} delivered {reply.Amount} {reply.InInventory} {reply.Identifier}"),
        SpawnOutcome.Placed => string.Create(CultureInfo.InvariantCulture, $"{ReplyPrefix}{reply.Ticket} placed {reply.Amount} {reply.Identifier}"),
        SpawnOutcome.NoCharacter => string.Create(CultureInfo.InvariantCulture, $"{ReplyPrefix}{reply.Ticket} nocharacter"),
        SpawnOutcome.Unknown => string.Create(CultureInfo.InvariantCulture, $"{ReplyPrefix}{reply.Ticket} unknown {reply.Identifier}"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{ReplyPrefix}{reply.Ticket} invalid"),
    };

    /// <summary>Reads an answer line; false for any other console line.</summary>
    public static bool TryParseReply(string? line, out SpawnReply reply)
    {
        reply = default;
        if (line is null || !line.StartsWith(ReplyPrefix, StringComparison.Ordinal))
        {
            return false;
        }
        string[] parts = line[ReplyPrefix.Length..].Split(' ', 5);
        if (parts.Length < 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int ticket))
        {
            return false;
        }
        switch (parts[1])
        {
            case "delivered" when parts.Length >= 5 && Count(parts[2], out int amount) && Count(parts[3], out int inside):
                reply = new SpawnReply(ticket, SpawnOutcome.Delivered, amount, Math.Min(inside, amount), parts[4]);
                return true;
            case "placed" when parts.Length >= 4 && Count(parts[2], out int placed):
                reply = new SpawnReply(ticket, SpawnOutcome.Placed, placed, 0, string.Join(' ', parts[3..]));
                return true;
            case "nocharacter":
                reply = new SpawnReply(ticket, SpawnOutcome.NoCharacter);
                return true;
            case "unknown" when parts.Length >= 3:
                reply = new SpawnReply(ticket, SpawnOutcome.Unknown, Identifier: string.Join(' ', parts[2..]));
                return true;
            case "invalid":
                reply = new SpawnReply(ticket, SpawnOutcome.Invalid);
                return true;
            default:
                return false;
        }

        static bool Count(string text, out int value) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private static bool ValidIdentifier(string? identifier) =>
        !string.IsNullOrWhiteSpace(identifier) && identifier.Length <= 256
        && !identifier.Any(c => char.IsControl(c) || c is '"' or '\\');
}
