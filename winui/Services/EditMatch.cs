using System.Text;
using System.Text.RegularExpressions;

namespace NoFilterGPT.Code.Services;

// Finds the text a model wants to replace. Models retype from memory: line numbers pasted in, indentation off, curly quotes.
// Such small differences are accepted, but only when exactly one place in the file fits. Anything else is refused, with the
// real text and the first difference, so the next attempt can copy it.
static class EditMatch
{
    public sealed record Outcome(string? Text, string Note, string Error, int Count);

    static readonly Regex Numbered = new(@"^\s*\d+\t", RegexOptions.Compiled);

    // All three with \n as the line end.
    public static Outcome Apply(string text, string old, string fresh, bool all, string file)
    {
        static Outcome No(string why) => new(null, "", "error: " + why, 0);
        if (old.Length == 0)
            return No("old_string is empty. To create or replace a whole file use write_file.");
        if (old == fresh)
            return No("old_string and new_string are identical, so nothing would change");

        var places = Places(text, old);
        if (places.Count == 1 || places.Count > 1 && all)
            return new(text.Replace(old, fresh), "", "", places.Count);
        if (places.Count > 1)
            return No("old_string appears " + places.Count + " times in " + file + " (lines " + Lines(text, places) + "). Add a line or two of surrounding text so it is unique, or set replace_all.");

        (old, fresh) = WithoutNumbers(old, fresh);
        if (old.Trim().Length == 0)
            return No("old_string has no text in it. Copy the lines you want to change from the file.");
        var tries = new List<(string Old, string New)> { (old, fresh) };
        // The whole text escaped once too often: the two characters \ and n where a new line should be.
        if (!old.Contains('\n') && old.Contains("\\n", StringComparison.Ordinal))
            tries.Add((Unescape(old), Unescape(fresh)));
        foreach (var (o, n) in tries)
        {
            var hits = Loose(text, o);
            if (hits.Count == 1 || hits.Count > 1 && all)
            {
                var changed = text;
                foreach (var (from, to) in Enumerable.Reverse(hits))       // from the end, so the places before stay where they are
                    changed = changed[..from] + Fit(changed, from, to, o, n) + changed[to..];
                if (changed == text)
                    return No("nothing would change: the file already has this text");
                return new(changed, " (matched ignoring small differences in spaces or quotes, at line " + Lines(text, hits.Select(h => h.From)) + ")", "", hits.Count);
            }
            if (hits.Count > 1)
                return No("old_string matches " + hits.Count + " places in " + file + " (lines " + Lines(text, hits.Select(h => h.From)) + "). Add surrounding lines so it is unique.");
        }
        return No(WhereItDiffers(text, old, file));
    }

    static List<int> Places(string text, string part)
    {
        var at = new List<int>();
        for (var i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal))
            at.Add(i);
        return at;
    }

    static string Lines(string text, IEnumerable<int> places) => string.Join(", ", places.Take(8).Select(p => LineOf(text, p)));

    static int LineOf(string text, int at) => text.AsSpan(0, at).Count('\n') + 1;

    // Numbers are only taken off when every line carries one; a table of numbers in the file stays what it is.
    static (string, string) WithoutNumbers(string old, string fresh)
    {
        var lines = old.Split('\n').Where(l => l.Trim().Length > 0).ToList();
        if (lines.Count == 0 || !lines.All(l => Numbered.IsMatch(l)))
            return (old, fresh);
        string Off(string s) => string.Join('\n', s.Split('\n').Select(l => Numbered.Replace(l, "")));
        return (Off(old), Off(fresh));
    }

    static string Unescape(string s)
    {
        var sb = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\' || i + 1 == s.Length)
            {
                sb.Append(s[i]);
                continue;
            }
            switch (s[++i])
            {
                case 'n': sb.Append('\n'); break;
                case 't': sb.Append('\t'); break;
                case 'r': break;
                case '"': sb.Append('"'); break;
                case '\\': sb.Append('\\'); break;
                default: sb.Append('\\').Append(s[i]); break;
            }
        }
        return sb.ToString();
    }

    static char Plain(char c) => c switch
    {
        '\u2018' or '\u2019' or '\u201A' or '\u2032' => '\'',
        '\u201C' or '\u201D' or '\u201E' or '\u2033' => '"',
        '\u2010' or '\u2011' or '\u2012' or '\u2013' or '\u2014' or '\u2212' => '-',
        _ => c,
    };

    static bool Blank(char c) => char.IsWhiteSpace(c) || c is '\u200B' or '\uFEFF';
    static bool InWord(char c) => char.IsLetterOrDigit(c) || c == '_';

    // The characters without the spaces between them, and where each one stands. A space between two words does count:
    // "let a" is not "leta".
    static (string Chars, List<int> At) Squeeze(string s)
    {
        var sb = new StringBuilder(s.Length);
        var at = new List<int>(s.Length);
        var last = -1;
        for (var i = 0; i < s.Length; i++)
        {
            if (Blank(s[i]))
                continue;
            if (last >= 0 && last < i - 1 && InWord(s[i]) && InWord(s[last]))
            {
                sb.Append(' ');
                at.Add(i - 1);
            }
            sb.Append(Plain(s[i]));
            at.Add(i);
            last = i;
        }
        return (sb.ToString(), at);
    }

    static List<(int From, int To)> Loose(string text, string wanted)
    {
        var hits = new List<(int, int)>();
        var want = Squeeze(wanted).Chars;
        if (want.Length < 6)
            return hits;        // too little to be sure of
        var (have, at) = Squeeze(text);
        for (var i = have.IndexOf(want, StringComparison.Ordinal); i >= 0; i = have.IndexOf(want, i + 1, StringComparison.Ordinal))
        {
            int from = at[i], to = at[i + want.Length - 1] + 1;
            // Not a piece out of the middle of a longer word.
            if (from > 0 && InWord(text[from]) && InWord(text[from - 1]) || to < text.Length && InWord(text[to - 1]) && InWord(text[to]))
                continue;
            if (hits.Count > 0 && from < hits[^1].Item2)
                continue;       // overlaps the one before
            hits.Add((from, to));
        }
        return hits;
    }

    static string Indent(string line) => line[..(line.Length - line.TrimStart(' ', '\t').Length)];

    // Puts the new text in with the file's own indentation. from..to has no spaces at its ends; what stands around it stays.
    static string Fit(string text, int from, int to, string old, string fresh)
    {
        var typedLead = old[..(old.Length - old.TrimStart().Length)];
        var typedTrail = old[old.TrimEnd().Length..];
        var body = fresh.StartsWith(typedLead, StringComparison.Ordinal) ? fresh[typedLead.Length..] : fresh.TrimStart();
        body = body.EndsWith(typedTrail, StringComparison.Ordinal) ? body[..^typedTrail.Length] : body.TrimEnd();

        var start = from == 0 ? 0 : text.LastIndexOf('\n', from - 1) + 1;
        var before = text[start..from];
        if (before.Trim().Length > 0)
            return body;        // starts in the middle of a line
        var typed = (typedLead[(typedLead.LastIndexOf('\n') + 1)..] + old.Trim()).Split('\n');
        var real = (before + text[from..to]).Split('\n');
        // What the typed indentations are in the file, learned from the lines that stand for each other.
        var indents = new Dictionary<string, string>();
        if (typed.Length == real.Length)
            for (var i = 0; i < typed.Length; i++)
                if (typed[i].Trim().Length > 0)
                    indents.TryAdd(Indent(typed[i]), Indent(real[i]));
        var first = Indent(real[0]);
        indents.TryAdd(Indent(typed[0]), first);
        if (indents.All(p => p.Key == p.Value))
            return body;
        var lines = body.Split('\n');
        for (var i = 1; i < lines.Length; i++)
        {
            if (lines[i].Trim().Length == 0)
                continue;
            var own = Indent(lines[i]);
            // A new depth: the deepest known one it starts with, plus the rest.
            var known = indents.Keys.Where(k => own.StartsWith(k, StringComparison.Ordinal)).MaxBy(k => k.Length);
            lines[i] = (known == null ? first : indents[known] + own[known.Length..]) + lines[i][own.Length..];
        }
        return string.Join('\n', lines);
    }

    // Nothing fits: shows the place that comes closest, as it really is, and the first line that differs.
    static string WhereItDiffers(string text, string old, string file)
    {
        var lines = text.Split('\n');
        var wanted = old.Trim('\n').Split('\n');
        var keys = wanted.Select(w => Squeeze(w).Chars).ToArray();
        var have = lines.Select(l => Squeeze(l).Chars).ToArray();

        // Every line that is right votes for where the text would start.
        var votes = new Dictionary<int, int>();
        var where = keys.Select((key, k) => (key, k)).Where(x => x.key.Length > 3).ToLookup(x => x.key, x => x.k);
        for (var i = 0; i < have.Length; i++)
            foreach (var k in where[have[i]])
                votes[i - k] = votes.GetValueOrDefault(i - k) + Math.Min(have[i].Length, 80);
        int start;
        if (votes.Count > 0)
            start = votes.OrderByDescending(v => v.Value).ThenBy(v => v.Key).First().Key;
        else
        {
            // No line is right. The longest one, compared with every line of the file.
            var k = Enumerable.Range(0, keys.Length).MaxBy(i => keys[i].Length);
            var pairs = Pairs(keys[k]);
            var (line, best) = (-1, 0.0);
            for (var i = 0; i < have.Length && pairs.Count > 0; i++)
            {
                if (have[i].Length < 4)
                    continue;
                var other = Pairs(have[i]);
                var score = 2.0 * other.Count(pairs.Contains) / (pairs.Count + other.Count);
                if (score > best)
                    (line, best) = (i, score);
            }
            if (best < 0.45)
                return "old_string was not found in " + file + ", and nothing like it is in there (" + lines.Length + " lines). Use search_files to find the place, then read_file with offset to see it as it is now.";
            start = line - k;
        }

        var sb = new StringBuilder("old_string was not found in " + file + ". ");
        for (var k = 0; k < keys.Length; k++)
        {
            var i = start + k;
            if (i < 0 || i >= lines.Length || have[i] == keys[k])
                continue;
            if (keys[k].EndsWith('…') && have[i].StartsWith(keys[k].TrimEnd('…'), StringComparison.Ordinal))
                sb.Append("Line ").Append(i + 1).Append(" was shown to you shortened (the … is not in the file). Use a short piece of that line as old_string.\n");
            else
                sb.Append("First difference, at line ").Append(i + 1).Append(":\n  you typed:    ").Append(Around(wanted[k], lines[i])).Append("\n  the file has: ").Append(Around(lines[i], wanted[k])).Append('\n');
            break;
        }
        sb.Append("The closest place, as it is in the file now (the numbers are not part of it):\n");
        var from = Math.Max(0, start - 1);
        for (var i = from; i < Math.Min(lines.Length, Math.Max(from + 6, start + wanted.Length + 1)); i++)
        {
            if (sb.Length > 6000)
            {
                sb.Append("… (the rest is not shown)\n");
                break;
            }
            sb.Append(i + 1).Append('\t').Append(lines[i].Length > 1500 ? lines[i][..1500] + "… (cut here)" : lines[i]).Append('\n');
        }
        return sb.Append("Copy old_string from these lines, and take only the few lines you want to change.").ToString();
    }

    static HashSet<int> Pairs(string s)
    {
        var set = new HashSet<int>();
        for (var i = 0; i + 1 < s.Length && i < 400; i++)
            set.Add(s[i] << 16 | s[i + 1]);
        return set;
    }

    // The part of a line where it stops being like the other one.
    static string Around(string line, string other)
    {
        line = line.Trim();
        other = other.Trim();
        var same = 0;
        while (same < line.Length && same < other.Length && line[same] == other[same])
            same++;
        var from = line.Length <= 160 ? 0 : Math.Max(0, same - 50);
        var to = Math.Min(line.Length, from + 160);
        return (from > 0 ? "…" : "") + line[from..to] + (to < line.Length ? "…" : "");
    }
}
