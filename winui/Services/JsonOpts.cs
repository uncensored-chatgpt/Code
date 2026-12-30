using System.Text.Json;

namespace NoFilterGPT.Code.Services;

public static class JsonOpts
{
    public static readonly JsonSerializerOptions Read = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    // Relaxed escaping so tool arguments show < > " + as typed, not as \u003C.
    static readonly JsonSerializerOptions PrettyOpts = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // How a text looks inside Pretty: quotes and line ends get a backslash there.
    public static string Inside(string text) => JsonSerializer.Serialize(text, PrettyOpts)[1..^1];

    public static string Pretty(JsonElement element)
    {
        if (element.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            return "";
        return JsonSerializer.Serialize(element, PrettyOpts);
    }
}
