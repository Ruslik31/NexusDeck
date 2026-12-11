using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>Lenient readers for Nexus API and UI JSON: a missing or mistyped field reads as empty, never throws.</summary>
static partial class NexusJson
{
    /// <summary>A string or number field as text; "" when missing or of another kind.</summary>
    public static string S(JsonElement e, string k) =>
        e.ValueKind == JsonValueKind.Object
        && e.TryGetProperty(k, out var v)
        && v.ValueKind is JsonValueKind.String or JsonValueKind.Number
            ? v.ToString()
            : "";

    public static JsonElement Child(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var found) ? found : default;

    public static IEnumerable<JsonElement> ArrayOf(JsonElement node) =>
        node.ValueKind == JsonValueKind.Array ? node.EnumerateArray().ToArray() : [];

    /// <summary>A whole non-negative number; 0 when missing, negative or not a number.</summary>
    public static long Number(JsonElement item, string name) =>
        long.TryParse(S(item, name), out var n) ? Math.Max(0, n) : 0;

    /// <summary>Trimmed text cut to <paramref name="max"/> characters.</summary>
    public static string Input(JsonElement item, string name, int max)
    {
        var s = S(item, name).Trim();
        return s.Length > max ? s[..max] : s;
    }

    /// <summary>A Nexus game domain such as "skyrimspecialedition".</summary>
    public static bool ValidGame(string v) => GameDomain().IsMatch(v);

    [GeneratedRegex(@"^[a-z0-9][a-z0-9_-]{0,80}$")]
    private static partial Regex GameDomain();
}
