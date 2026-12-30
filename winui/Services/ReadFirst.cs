using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace NoFilterGPT.Code.Services;

// A file that already exists may only be replaced as a whole when the model has its present text in front of it. Otherwise it
// writes a new version of what it imagines is in there, and what really was in there is gone.
//
// What the model was shown is noted on the tool messages of the chat ("x_seen", never sent), right next to the text itself.
// So a note goes when its text goes: when the chat is summarised, trimmed, or cut back by "edit and resend".
public sealed class ReadFirst
{
    public const string Mark = "x_seen";

    JsonArray _messages = new();
    int _sent;                      // messages from here on came after the request the model is answering
    HashSet<int> _hidden = [];      // messages whose tool output that request left out
    int _turn;
    // Once refused, everything read of that file during the run counts, even when the chat is summarised in between.
    // Without this a file that is large for a small model could never be replaced.
    readonly Dictionary<string, List<(int Turn, JsonObject Note)>> _since = new(StringComparer.OrdinalIgnoreCase);
    // Files a write was refused for. What was written without knowing the file often comes again, hardly changed, after reading it.
    readonly HashSet<string> _blind = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> _open = new(StringComparer.OrdinalIgnoreCase);      // of those, the ones not changed since

    public void Begin()
    {
        _since.Clear();
        _blind.Clear();
        _open.Clear();
    }

    // Files the model wanted to replace, was stopped, and then left as they were. Models like to say they changed them.
    public string LeftAlone => string.Join(", ", _open.Values);

    // Called with every request: what the model can see while it decides on its next step.
    public void Sent(JsonArray messages, int count, HashSet<int> hidden)
    {
        _messages = messages;
        _sent = count;
        _hidden = hidden;
        _turn++;
    }

    public void Keep(JsonObject note)
    {
        if (_since.TryGetValue(Str(note, "p"), out var list))
            list.Add((_turn, note));
        if (Str(note, "k") != "read")
            _open.Remove(Str(note, "p"));
    }

    // ---------- notes ----------

    // Lines from up to (not including) to were shown; those in cut only in part.
    public static JsonObject Read(string full, string[] lines, int from, int to, List<int> cut) => new()
    {
        ["p"] = full, ["k"] = "read", ["h"] = Hash(lines), ["n"] = lines.Length, ["a"] = from, ["b"] = to,
        ["x"] = new JsonArray(cut.Select(i => (JsonNode)i).ToArray()),
    };

    public static JsonObject Wrote(string full, string text)
    {
        var lines = Lines(text);
        return new JsonObject { ["p"] = full, ["k"] = "write", ["h"] = Hash(lines), ["n"] = lines.Length };
    }

    public static JsonObject Edited(string full, string before, string after)
    {
        string[] a = Lines(before), b = Lines(after);
        var start = 0;
        while (start < a.Length && start < b.Length && a[start] == b[start])
            start++;
        var end = 0;
        while (end < a.Length - start && end < b.Length - start && a[a.Length - 1 - end] == b[b.Length - 1 - end])
            end++;
        return new JsonObject { ["p"] = full, ["k"] = "edit", ["was"] = Hash(a), ["h"] = Hash(b), ["n"] = b.Length, ["a"] = start, ["end"] = end };
    }

    // The model put this file there itself, but never saw what is in it.
    public static JsonObject Downloaded(string full)
    {
        var (hash, lines, _) = Look(full);
        return new JsonObject { ["p"] = full, ["k"] = "own", ["h"] = hash, ["n"] = lines?.Length ?? 0 };
    }

    // ---------- the rule ----------

    // Null when the file may be replaced by content (null = a download, not known yet). Otherwise the answer for the model,
    // with the text it has not seen, and the note for it.
    public (string Answer, JsonObject? Note)? Stop(string full, string rel, int room, string? content)
    {
        var download = content == null;
        if (!File.Exists(full))
            return null;
        var (hash, lines, size) = Look(full);
        if (lines != null && lines.All(string.IsNullOrWhiteSpace))
            return null;
        var visible = Visible(full).ToList();
        var since = _since.TryGetValue(full, out var kept) ? kept.Where(k => k.Turn < _turn).Select(k => k.Note).ToList() : [];
        // A download replaces a file without looking at it, so one look is enough, or having downloaded it before.
        if (download && visible.Concat(since).Any(n => Str(n, "h") == hash))
            return null;
        var shown = Shown(visible, hash);
        if (Shown(since, hash) is { } later)
            shown = shown == null ? later : shown.Zip(later, (one, other) => one || other).ToArray();
        if (shown != null && shown.All(l => l))
            return _blind.Remove(full) && lines != null && !download && Lost(lines, content!) is { Count: > 0 } lost
                ? ("error: nothing was written. Much of what is in " + rel + " is missing from your new version, for example:\n"
                    + string.Join('\n', lost.Take(12).Select(l => l.Length > 200 ? l[..200] + "…" : l))
                    + "\nWrite it again with everything in it that the user did not ask to change, or use edit_file. Only if the user wants all of this gone, make the same call again.", null)
                : null;
        if (!download)
        {
            _blind.Add(full);
            _open[full] = rel;
        }
        if (!_since.ContainsKey(full))
            _since[full] = [];

        if (lines == null)
            return ("error: nothing was written. " + rel + " already exists (" + size + " bytes) and cannot be shown as text. Use another name. Only if the user wants exactly this file replaced, make the same call again.",
                new JsonObject { ["p"] = full, ["k"] = "read", ["h"] = hash, ["n"] = 0, ["a"] = 0, ["b"] = 0 });

        var from = shown == null ? 0 : Array.IndexOf(shown, false);
        var why = shown != null && shown.Any(l => l) ? "you have seen only a part of it"
            : shown == null && visible.Count > 0 ? "it has changed since you last read it"
            : "you have not read it as it is now";
        var text = Numbered(lines, from + 1, int.MaxValue, room - 700, out var to, []);
        var next = download ? "Use another name, or make the same call again if the user wants this file replaced."
            : to < lines.Length ? "To change a part of the file use edit_file; that is the better way for a long file. write_file replaces it only after you have read all of it."
            : "To change a part of the file use edit_file. To replace all of it call write_file again, and keep everything in it that the user did not ask to change.";
        return ("error: nothing was written. " + rel + " already exists (" + lines.Length + " lines) and " + why + ".\n" + (from == 0 && to == lines.Length ? "This is all of it, so there is no need to read it again:\n" : "This is in it now:\n") + text + next,
            Read(full, lines, from, to, []));
    }

    // The lines of the file whose words are mostly gone from the new content. Empty when that is only a small part of it.
    static List<string> Lost(string[] lines, string content)
    {
        static HashSet<string> Words(string text) => Regex.Matches(text, @"\d+(?:[.:-]\d+)+|\w{3,}").Select(m => m.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var there = Words(content);
        var saying = lines.Select(l => (Line: l.Trim(), Words: Words(l))).Where(l => l.Words.Count > 0).ToList();
        var lost = saying.Where(l => l.Words.Count(there.Contains) < l.Words.Count * 0.75).Select(l => l.Line).ToList();
        return lost.Count > 4 && lost.Count * 3 > saying.Count ? lost : [];
    }

    IEnumerable<JsonObject> Visible(string full)
    {
        for (var i = 0; i < _messages.Count; i++)
        {
            if (_messages[i]?[Mark] is not JsonObject note || !Str(note, "p").Equals(full, StringComparison.OrdinalIgnoreCase))
                continue;
            // What the model wrote it knows. What a tool answered it knows only once that was sent, and not trimmed away.
            if (Str(note, "k") is "read" or "own" && (i >= _sent || _hidden.Contains(i)))
                continue;
            yield return note;
        }
    }

    // Which lines of the version with this hash the notes cover. Null = that version was never shown.
    static bool[]? Shown(IEnumerable<JsonObject> notes, string hash)
    {
        string? at = null;
        bool[] lines = [];
        foreach (var note in notes)
        {
            string kind = Str(note, "k"), now = Str(note, "h");
            var count = Num(note, "n");
            if (kind == "edit")
            {
                if (at != Str(note, "was"))
                {
                    at = null;
                    continue;
                }
                // Around the change the lines are the same ones, moved. The change itself is known if all it replaced was.
                int start = Num(note, "a"), end = Num(note, "end");
                var old = lines;
                var middle = old[start..(old.Length - end)].All(l => l);
                lines = Enumerable.Range(0, count).Select(i => i < start ? old[i] : i >= count - end ? old[old.Length - (count - i)] : middle).ToArray();
                at = now;
                continue;
            }
            if (kind == "write" || at != now)
                lines = new bool[count];
            at = now;
            if (kind == "write")
                Array.Fill(lines, true);
            else if (kind == "read")
            {
                var cut = note["x"] is JsonArray x ? x.Select(v => v!.GetValue<int>()).ToHashSet() : [];
                for (var i = Num(note, "a"); i < Math.Min(Num(note, "b"), count); i++)
                    lines[i] |= !cut.Contains(i);
            }
        }
        return at == hash ? lines : null;
    }

    // ---------- text ----------

    public static string[] Lines(string text) => text.TrimStart('\uFEFF').Replace("\r\n", "\n").Split('\n');

    // Lines as the model gets them, "N<tab>text". Stops at a whole line, with the place to go on, before room runs out.
    public static string Numbered(string[] lines, int offset, int limit, int room, out int end, List<int> cut)
    {
        var sb = new StringBuilder();
        end = (int)Math.Min(lines.Length, offset - 1L + limit);
        for (var i = offset - 1; i < end; i++)
        {
            // A shortened line must say so: copied into edit_file it would never be found.
            var line = lines[i].Length > 2000 ? lines[i][..2000] + "… (line cut here, " + (lines[i].Length - 2000) + " more characters)" : lines[i];
            if (sb.Length > 0 && sb.Length + line.Length > room)
            {
                end = i;
                break;
            }
            if (lines[i].Length > 2000)
                cut.Add(i);
            sb.Append(i + 1).Append('\t').Append(line).Append('\n');
        }
        if (end < lines.Length)
            sb.Append("… ").Append(lines.Length - end).Append(" more lines. Read on with offset=").Append(end + 1).Append('\n');
        return sb.ToString();
    }

    // Lines is null for what read_file cannot show: pictures, programs, very large files.
    static (string Hash, string[]? Lines, long Size) Look(string full)
    {
        var size = new FileInfo(full).Length;
        if (size <= 2_000_000)
        {
            var bytes = File.ReadAllBytes(full);
            if (Array.IndexOf(bytes, (byte)0, 0, Math.Min(bytes.Length, 4000)) < 0)
            {
                var lines = Lines(new UTF8Encoding(false).GetString(bytes));
                return (Hash(lines), lines, size);
            }
        }
        using var file = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return (Convert.ToHexString(SHA256.HashData(file)), null, size);
    }

    static string Hash(string[] lines) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))));

    static string Str(JsonObject o, string name) => o[name]?.GetValue<string>() ?? "";
    static int Num(JsonObject o, string name) => o[name]?.GetValue<int>() ?? 0;
}
