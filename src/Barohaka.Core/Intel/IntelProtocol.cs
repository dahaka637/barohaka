using System.Globalization;

namespace Barohaka.Core.Intel;

/// <summary>
/// What the server tells the visor and only it knows: the round's traitors. The server sends <c>[F3I] round ids</c> to the
/// owner (and to clients granted <see cref="Command"/>) when it picks them, and again when such a client asks with
/// <c>f3intel</c> (once a round, as the visor first switches on, for one who joined late). <c>round</c> ties the line to
/// the level it was sent in (the console keeps older ones), <c>ids</c> are the traitors' character ids, "-" for none.
/// </summary>
public static class IntelProtocol
{
    /// <summary>The console command a client asks with.</summary>
    public const string Command = "f3intel";

    /// <summary>Every answer starts with this.</summary>
    public const string ReplyPrefix = "[F3I] ";

    /// <summary>Most ids one line carries (more traitors than that is no game).</summary>
    public const int MaxIds = 64;

    /// <summary>A short key for a level's seed, the same on the server and every client (FNV-1a, hexadecimal).</summary>
    public static string RoundKey(string? seed)
    {
        uint hash = 2166136261;
        foreach (char c in seed ?? "")
        {
            hash = (hash ^ c) * 16777619;
        }
        return hash.ToString("x8", CultureInfo.InvariantCulture);
    }

    /// <summary>The line for the traitors <paramref name="ids"/> in the round <paramref name="round"/>.</summary>
    public static string Format(string round, IEnumerable<ushort> ids)
    {
        string list = string.Join(",", ids.Distinct().Order().Take(MaxIds).Select(i => i.ToString(CultureInfo.InvariantCulture)));
        return $"{ReplyPrefix}{round} {(list.Length > 0 ? list : "-")}";
    }

    /// <summary>Reads a line; false for any other console line.</summary>
    public static bool TryParse(string? line, out string round, out List<ushort> ids)
    {
        round = "";
        ids = [];
        if (line is null || !line.StartsWith(ReplyPrefix, StringComparison.Ordinal))
        {
            return false;
        }
        string[] parts = line[ReplyPrefix.Length..].Split(' ');
        if (parts.Length != 2 || parts[0].Length != 8 || !uint.TryParse(parts[0], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _))
        {
            return false;
        }
        if (parts[1] != "-")
        {
            string[] values = parts[1].Split(',');
            if (values.Length > MaxIds)
            {
                return false;
            }
            foreach (string value in values)
            {
                if (!ushort.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ushort id))
                {
                    ids = [];
                    return false;
                }
                ids.Add(id);
            }
        }
        round = parts[0];
        return true;
    }
}
