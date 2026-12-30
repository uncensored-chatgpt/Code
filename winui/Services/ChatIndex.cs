using System.Text.Json;

namespace NoFilterGPT.Code.Services;

// Finds words in every saved chat: what people wrote, what the model answered, and the steps in between. Reads what the
// transcript shows and nothing else, so whatever is found here can be shown in the chat. Read texts are kept until a chat changes.
public static class ChatIndex
{
    // The transcript cuts long steps off here (see ToolCard).
    public const int MaxArgsShown = 2500, MaxShown = 6000;
    public const int Shortest = 2;

    public sealed record Hit(int Count, string Before, string Match, string After);

    sealed record Entry(DateTime Written, long Size, List<(bool Step, string Text)> Texts);
    static readonly Dictionary<string, Entry> Cache = [];
    static readonly object Gate = new();

    static string Dir => Path.Combine(UiSettings.DirectoryPath, "sessions");

    // Chat id -> how often the words are in it, and the first place. `shown` drops what the app adds to a message by itself.
    public static Dictionary<string, Hit> Search(string words, IEnumerable<string> ids, Func<string, string?> shown, CancellationToken cancel)
    {
        var found = new Dictionary<string, Hit>();
        words = words.Trim();
        if (words.Length < Shortest)
            return found;
        // Reading and unpacking the files is the slow part, and only needed once per chat.
        var all = ids.ToList();
        Parallel.ForEach(all, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 6), CancellationToken = cancel }, id => Read(id, shown));
        foreach (var id in all)
        {
            cancel.ThrowIfCancellationRequested();
            var count = 0;
            (bool Step, string Text, int At)? first = null;
            foreach (var (step, text) in Read(id, shown))
                for (var at = text.IndexOf(words, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(words, at + words.Length, StringComparison.OrdinalIgnoreCase))
                {
                    count++;
                    // Something said is a better example than something in the middle of a file.
                    if (first == null || (first.Value.Step && !step))
                        first = (step, text, at);
                }
            if (first is { } f)
                found[id] = new Hit(count, Around(f.Text, Math.Max(0, f.At - 30), f.At, cutLeft: f.At > 30), f.Text.Substring(f.At, words.Length),
                    Around(f.Text, f.At + words.Length, Math.Min(f.Text.Length, f.At + words.Length + 70), cutLeft: false));
        }
        return found;
    }

    static string Around(string text, int from, int to, bool cutLeft)
    {
        var part = text[from..to].Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        while (part.Contains("  ", StringComparison.Ordinal))
            part = part.Replace("  ", " ");
        return cutLeft ? "\u2026" + part.TrimStart() : part;
    }

    static List<(bool Step, string Text)> Read(string id, Func<string, string?> shown)
    {
        var file = new FileInfo(Path.Combine(Dir, id + ".json"));
        if (!file.Exists)
            return [];
        lock (Gate)
            if (Cache.TryGetValue(id, out var known) && known.Written == file.LastWriteTimeUtc && known.Size == file.Length)
                return known.Texts;
        var texts = new List<(bool, string)>();
        try
        {
            byte[] bytes;
            lock (LocalSession.Files)
                bytes = File.ReadAllBytes(file.FullName);
            using var doc = JsonDocument.Parse(bytes);
            foreach (var part in new[] { "archived", "messages" })
                if (doc.RootElement.TryGetProperty(part, out var list) && list.ValueKind == JsonValueKind.Array)
                    foreach (var m in list.EnumerateArray())
                        Add(m, texts, shown);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return [];      // being written this moment, or damaged: found again with the next search
        }
        lock (Gate)
            Cache[id] = new Entry(file.LastWriteTimeUtc, file.Length, texts);
        return texts;
    }

    static void Add(JsonElement m, List<(bool, string)> texts, Func<string, string?> shown)
    {
        if (m.ValueKind != JsonValueKind.Object)
            return;
        var role = Str(m, "role");
        if (role == "system")
            return;
        var said = "";
        if (m.TryGetProperty("content", out var c))
            said = c.ValueKind == JsonValueKind.String ? c.GetString() ?? ""
                : c.ValueKind == JsonValueKind.Array ? string.Concat(c.EnumerateArray().Where(p => Str(p, "type") == "text").Select(p => Str(p, "text"))) : "";
        if (role == "user")
            said = shown(said) ?? "";
        if (said.Length > 0)
            texts.Add((role == "tool", role == "tool" && said.Length > MaxShown ? said[..MaxShown] : said));
        if (Str(m, "x_diff") is { Length: > 0 } diff)
            texts.Add((true, diff));
        if (m.TryGetProperty("tool_calls", out var calls) && calls.ValueKind == JsonValueKind.Array)
            foreach (var call in calls.EnumerateArray())
                if (call.TryGetProperty("function", out var fn) && Str(fn, "name") is not ("update_tasks" or "done"))
                    Values(Str(fn, "arguments"), texts);
    }

    // The words in a step's arguments, without the JSON around them.
    static void Values(string arguments, List<(bool, string)> texts)
    {
        try
        {
            using var doc = JsonDocument.Parse(arguments.Length == 0 ? "{}" : arguments);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
                foreach (var p in doc.RootElement.EnumerateObject())
                    if (p.Value.ValueKind == JsonValueKind.String && p.Value.GetString() is { Length: > 0 } v)
                        texts.Add((true, v.Length > MaxArgsShown ? v[..MaxArgsShown] : v));
        }
        catch (JsonException) { }
    }

    static string Str(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
}
