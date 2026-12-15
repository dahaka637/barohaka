using System.Globalization;
using System.Text;

namespace Barohaka.Core.Loadouts;

/// <summary>What the server did with a loadout.</summary>
public enum LoadoutOutcome : byte
{
    /// <summary>The inventory was emptied (the ID card stays) and the loadout's items made.</summary>
    Done,

    /// <summary>The requester has no living character in the round.</summary>
    NoCharacter,

    /// <summary>The request could not be read.</summary>
    Invalid,

    /// <summary>Too soon after the requester's last loadout (<see cref="LoadoutProtocol.CooldownSeconds"/>).</summary>
    Busy,
}

/// <summary>
/// The server's answer: how many items went where they belong, how many landed at the character's feet (their place was
/// taken or refused them), and how many the server does not have (a mod it lacks).
/// </summary>
public readonly record struct LoadoutReply(int Ticket, LoadoutOutcome Outcome, int Placed = 0, int Dropped = 0, int Unknown = 0);

/// <summary>
/// The F3 loadouts' multiplayer request, a console command of Barohaka's own like <c>f3spawn</c>:
/// <c>f3loadout ticket payload</c>. The payload is the whole item tree in one argument (the server takes at most 50
/// commands in 5 seconds from a client, so one loadout is one command): a line per item in depth-first order,
/// <c>depth,slot,container,count,quality,identifier</c>, after a version line, in Base64 so the console's splitting and
/// quoting never touch it. The server answers in the requester's console with <c>[F3L] ticket outcome …</c>.
/// </summary>
public static class LoadoutProtocol
{
    /// <summary>The console command.</summary>
    public const string Command = "f3loadout";

    /// <summary>Every answer starts with this.</summary>
    public const string ReplyPrefix = "[F3L] ";

    /// <summary>The least time between two loadouts of one player, seconds: each makes and removes many items at once.</summary>
    public const double CooldownSeconds = 3.0;

    /// <summary>Limits a request must keep: nesting, lines, items in all, a stack, a slot index, a quality.</summary>
    public const int MaxDepth = 6, MaxEntries = 400, MaxItems = 1000, MaxCount = 100, MaxSlot = 255, MaxQuality = 10;

    private const string FormatVersion = "1";

    /// <summary>The payload for <paramref name="items"/>; false when one of them cannot travel (see <see cref="ValidIdentifier"/>, the limits).</summary>
    public static bool TryEncode(IReadOnlyList<LoadoutItem> items, out string payload)
    {
        payload = "";
        if (items.Sum(i => (long)i.Total) > MaxItems)
        {
            return false;
        }
        var text = new StringBuilder(FormatVersion);
        int entries = 0;
        foreach (LoadoutItem item in items)
        {
            if (!Write(item, 0))
            {
                return false;
            }
        }
        payload = Convert.ToBase64String(Encoding.UTF8.GetBytes(text.ToString()));
        return true;

        bool Write(LoadoutItem item, int depth)
        {
            if (depth >= MaxDepth || !ValidIdentifier(item.Id) || item.Count is < 1 or > MaxCount || item.Slot is < 0 or > MaxSlot
                || item.Container is < 0 or > MaxSlot || item.Quality is < 0 or > MaxQuality || ++entries > MaxEntries)
            {
                return false;
            }
            text.Append('\n').Append(string.Create(CultureInfo.InvariantCulture,
                $"{depth},{item.Slot},{item.Container},{item.Count},{item.Quality},{item.Id}"));
            foreach (LoadoutItem child in item.Contents)
            {
                if (!Write(child, depth + 1))
                {
                    return false;
                }
            }
            return true;
        }
    }

    /// <summary>Reads a payload back into its item tree; false for anything malformed or past the limits.</summary>
    public static bool TryDecode(string? payload, out List<LoadoutItem> items)
    {
        items = [];
        if (string.IsNullOrEmpty(payload) || payload.Length > MaxEntries * 400)
        {
            return false;
        }
        string text;
        try
        {
            text = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
        }
        catch (FormatException)
        {
            return false;
        }
        string[] lines = text.Split('\n');
        if (lines[0] != FormatVersion || lines.Length - 1 > MaxEntries)
        {
            return false;
        }
        // The open parents, one per depth.
        var path = new List<LoadoutItem>();
        for (int i = 1; i < lines.Length; i++)
        {
            string[] fields = lines[i].Split(',', 6);
            if (fields.Length != 6 || !Number(fields[0], 0, MaxDepth - 1, out int depth) || depth > path.Count
                || !Number(fields[1], 0, MaxSlot, out int slot) || !Number(fields[2], 0, MaxSlot, out int container)
                || !Number(fields[3], 1, MaxCount, out int count) || !Number(fields[4], 0, MaxQuality, out int quality)
                || !ValidIdentifier(fields[5]))
            {
                items = [];
                return false;
            }
            var item = new LoadoutItem { Id = fields[5], Slot = slot, Container = container, Count = count, Quality = quality };
            (depth == 0 ? items : path[depth - 1].Contents).Add(item);
            path.RemoveRange(depth, path.Count - depth);
            path.Add(item);
        }
        if (items.Sum(i => (long)i.Total) > MaxItems)
        {
            items = [];
            return false;
        }
        return true;

        static bool Number(string text, int min, int max, out int value) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= min && value <= max;
    }

    /// <summary>The command for a request, or false when the items cannot travel.</summary>
    public static bool TryBuild(int ticket, IReadOnlyList<LoadoutItem> items, out string command)
    {
        command = "";
        if (ticket < 0 || !TryEncode(items, out string payload))
        {
            return false;
        }
        command = string.Create(CultureInfo.InvariantCulture, $"{Command} {ticket} {payload}");
        return true;
    }

    /// <summary>
    /// Reads a request's arguments (the command's own name removed): the ticket and the payload. The ticket is read even
    /// when the payload is refused, so the refusal reaches the right request.
    /// </summary>
    public static bool TryParse(IReadOnlyList<string>? args, out int ticket, out List<LoadoutItem> items)
    {
        items = [];
        ticket = 0;
        if (args is not { Count: > 0 } || !int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out ticket))
        {
            ticket = 0;
            return false;
        }
        return args.Count == 2 && TryDecode(args[1], out items);
    }

    /// <summary>The answer line for <paramref name="reply"/>.</summary>
    public static string Format(in LoadoutReply reply) => reply.Outcome switch
    {
        LoadoutOutcome.Done => string.Create(CultureInfo.InvariantCulture, $"{ReplyPrefix}{reply.Ticket} done {reply.Placed} {reply.Dropped} {reply.Unknown}"),
        LoadoutOutcome.NoCharacter => string.Create(CultureInfo.InvariantCulture, $"{ReplyPrefix}{reply.Ticket} nocharacter"),
        LoadoutOutcome.Busy => string.Create(CultureInfo.InvariantCulture, $"{ReplyPrefix}{reply.Ticket} busy"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{ReplyPrefix}{reply.Ticket} invalid"),
    };

    /// <summary>Reads an answer line; false for any other console line.</summary>
    public static bool TryParseReply(string? line, out LoadoutReply reply)
    {
        reply = default;
        if (line is null || !line.StartsWith(ReplyPrefix, StringComparison.Ordinal))
        {
            return false;
        }
        string[] parts = line[ReplyPrefix.Length..].Split(' ');
        if (parts.Length < 2 || !Count(parts[0], out int ticket))
        {
            return false;
        }
        switch (parts[1])
        {
            case "done" when parts.Length == 5 && Count(parts[2], out int placed) && Count(parts[3], out int dropped) && Count(parts[4], out int unknown):
                reply = new LoadoutReply(ticket, LoadoutOutcome.Done, placed, dropped, unknown);
                return true;
            case "nocharacter" when parts.Length == 2:
                reply = new LoadoutReply(ticket, LoadoutOutcome.NoCharacter);
                return true;
            case "busy" when parts.Length == 2:
                reply = new LoadoutReply(ticket, LoadoutOutcome.Busy);
                return true;
            case "invalid" when parts.Length == 2:
                reply = new LoadoutReply(ticket, LoadoutOutcome.Invalid);
                return true;
            default:
                return false;
        }

        static bool Count(string text, out int value) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>An identifier that can travel: not blank, at most 256 characters, no control character.</summary>
    public static bool ValidIdentifier(string? identifier) =>
        !string.IsNullOrWhiteSpace(identifier) && identifier.Length <= 256 && !identifier.Any(char.IsControl);
}
