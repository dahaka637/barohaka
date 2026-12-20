using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Barohaka.Core.Settings;

/// <summary>Reads and writes <see cref="ModSettings"/> as JSON, never throwing on bad input.</summary>
public static class SettingsCodec
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        // An enum name this version does not know (one taken out, a newer one) is not the whole file's fault.
        Converters = { new TolerantEnum<TargetFilter>(), new TolerantEnum<ScreenCorner>(), new TolerantEnum<PredictionReach>(), new TolerantEnum<LaserMode>() },
    };

    /// <summary>Outcome of <see cref="Read"/>.</summary>
    public enum ReadResult
    {
        /// <summary>Parsed; any invalid values were normalized.</summary>
        Ok,

        /// <summary>Not JSON or the wrong shape; defaults returned, the file should be kept aside.</summary>
        Unreadable,
    }

    /// <summary>Most values one file may lose to a wrong type before it counts as unreadable.</summary>
    private const int MostDropped = 64;

    /// <summary>
    /// Parses <paramref name="json"/>. A value of the wrong type (text for a number, null for a choice, a number for a
    /// section) is dropped alone and reads as its default, listed in <paramref name="normalized"/>; only what is not a
    /// JSON object at all is <see cref="ReadResult.Unreadable"/>, with the defaults.
    /// </summary>
    public static ReadResult Read(string json, out ModSettings settings, out IReadOnlyList<string> normalized, out string? error)
    {
        settings = new ModSettings();
        normalized = [];
        error = null;
        JsonObject? root;
        try
        {
            root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject;
        }
        catch (JsonException e)
        {
            error = e.Message;
            return ReadResult.Unreadable;
        }
        if (root is null)
        {
            error = "not a settings object";
            return ReadResult.Unreadable;
        }
        var dropped = new List<string>();
        while (true)
        {
            try
            {
                settings = root.Deserialize<ModSettings>(Options) ?? new ModSettings();
                break;
            }
            catch (JsonException e) when (dropped.Count < MostDropped && Drop(root, e.Path) is { } field)
            {
                dropped.Add(field);
            }
            catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
            {
                settings = new ModSettings();
                error = e.Message;
                return ReadResult.Unreadable;
            }
        }
        var changed = new List<string>(dropped);
        foreach (string field in settings.Normalize())
        {
            if (!changed.Contains(field))
            {
                changed.Add(field);
            }
        }
        normalized = changed;
        return ReadResult.Ok;
    }

    /// <summary>Removes the value at a serializer error's path ("$.Hud.Scale"); its field ("Hud.Scale"), or null when there is none.</summary>
    private static string? Drop(JsonObject root, string? path)
    {
        if (path is null || !path.StartsWith("$.", StringComparison.Ordinal))
        {
            return null;
        }
        string[] names = path[2..].Split('.');
        JsonObject parent = root;
        for (int i = 0; i < names.Length - 1; i++)
        {
            if (Find(parent, names[i]) is not { } key || parent[key] is not JsonObject child)
            {
                return null;
            }
            parent = child;
        }
        if (Find(parent, names[^1]) is not { } last)
        {
            return null;
        }
        parent.Remove(last);
        return string.Join(".", names);
    }

    /// <summary>The object's own spelling of <paramref name="name"/> (the file may differ in case, as the reader allows).</summary>
    private static string? Find(JsonObject node, string name) =>
        node.Select(p => p.Key).FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Serializes <paramref name="settings"/>.</summary>
    public static string Write(ModSettings settings) => JsonSerializer.Serialize(settings, Options);

    /// <summary>Reads an enum by name; an unknown name reads as a value outside the enum, which <see cref="ModSettings.Normalize"/> resets.</summary>
    private sealed class TolerantEnum<T> : JsonConverter<T> where T : struct, Enum
    {
        private static readonly T Unknown = (T)Enum.ToObject(typeof(T), Enum.GetValues<T>().Max(v => Convert.ToInt64(v)) + 1);

        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
        {
            JsonTokenType.String => Enum.TryParse(reader.GetString(), ignoreCase: true, out T value) && Enum.IsDefined(value) ? value : Unknown,
            JsonTokenType.Number when reader.TryGetInt32(out int number) => (T)Enum.ToObject(typeof(T), number),
            _ => throw new JsonException($"{typeof(T).Name} is neither a name nor a number"),
        };

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
    }
}
