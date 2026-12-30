using System.IO;
using System.Text;

namespace NoFilterGPT.Code.Services;

// One file a chat has changed, compared with how it was before the chat first touched it.
public sealed class FileChange
{
    public string Path { get; init; } = "";         // full path
    public string Rel { get; init; } = "";          // from the project folder, with forward slashes
    public string Kind { get; init; } = "edited";   // new, edited or deleted
    public string? Before { get; init; }            // the copy of the old file, null when there was none
    public int Added { get; init; }
    public int Removed { get; init; }
    public bool Counted { get; init; } = true;      // false for pictures and other files without lines
}

// Op is ' ' (the same), '-' (removed) or '+' (added). The line numbers start at 1; 0 = not in that version.
public readonly record struct DiffLine(char Op, int Old, int New, string Text);

public static class FileChanges
{
    const int Largest = 2_000_000;      // bytes; above this a file is listed without line counts
    const int MostSteps = 3000;         // changed lines up to which the shortest comparison is worked out

    sealed record Result(int Added, int Removed, bool Counted, bool Same);
    static readonly Dictionary<string, Result> Known = new();

    // Slow for big projects: call it away from the window's thread.
    public static List<FileChange> Since(string sessionId, string workspace)
    {
        var list = new List<FileChange>();
        foreach (var (path, before) in Checkpoint.FirstCopies(sessionId))
        {
            try
            {
                var now = new FileInfo(path);
                if (!now.Exists && before == null)
                    continue;       // made and removed again
                var key = path + "|" + before + "|" + (now.Exists ? now.Length + "|" + now.LastWriteTimeUtc.Ticks : "gone");
                Result? found;
                lock (Known)
                    Known.TryGetValue(key, out found);
                if (found == null)
                {
                    string[]? a = before == null ? [] : Lines(before), b = now.Exists ? Lines(path) : [];
                    if (a == null || b == null)
                        found = new(0, 0, false, before != null && now.Exists && SameBytes(before, path));
                    else
                    {
                        var diff = Compare(a, b);
                        int added = diff.Count(l => l.Op == '+'), removed = diff.Count(l => l.Op == '-');
                        found = new(added, removed, true, before != null && now.Exists && added + removed == 0);
                    }
                    lock (Known)
                    {
                        if (Known.Count > 4000)
                            Known.Clear();
                        Known[key] = found;
                    }
                }
                if (found.Same)
                    continue;
                list.Add(new FileChange
                {
                    Path = path, Rel = System.IO.Path.GetRelativePath(workspace, path).Replace('\\', '/'), Before = before,
                    Kind = before == null ? "new" : now.Exists ? "edited" : "deleted",
                    Added = found.Added, Removed = found.Removed, Counted = found.Counted,
                });
            }
            catch (Exception)
            {
                // Being written at this moment, or not readable. It is looked at again after the next step.
            }
        }
        return list;
    }

    // Null when the file has no lines to compare.
    public static List<DiffLine>? Read(FileChange change)
    {
        string[]? a = change.Before == null ? [] : Lines(change.Before), b = File.Exists(change.Path) ? Lines(change.Path) : [];
        return a == null || b == null ? null : Compare(a, b);
    }

    static string[]? Lines(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (file.Length > Largest)
            return null;
        using var reader = new StreamReader(file, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return Split(reader.ReadToEnd());
    }

    // Null for a file that is not text.
    public static string[]? Split(string text)
    {
        if (text.AsSpan(0, Math.Min(text.Length, 8000)).Contains('\0'))
            return null;
        text = text.Replace("\r\n", "\n");
        if (text.Length == 0)
            return [];
        return (text[^1] == '\n' ? text[..^1] : text).Split('\n');
    }

    static bool SameBytes(string a, string b)
    {
        using FileStream x = File.OpenRead(a), y = File.OpenRead(b);
        if (x.Length != y.Length)
            return false;
        byte[] p = new byte[81920], q = new byte[81920];
        int n;
        while ((n = x.ReadAtLeast(p, p.Length, false)) > 0)
            if (y.ReadAtLeast(q, q.Length, false) != n || !p.AsSpan(0, n).SequenceEqual(q.AsSpan(0, n)))
                return false;
        return true;
    }

    // The shortest way from a to b (Myers). Within one changed place the removed lines come first.
    public static List<DiffLine> Compare(string[] a, string[] b)
    {
        var done = new List<DiffLine>(Math.Max(a.Length, b.Length) + 16);
        int start = 0, endA = a.Length, endB = b.Length;
        while (start < endA && start < endB && a[start] == b[start])
            start++;
        while (endA > start && endB > start && a[endA - 1] == b[endB - 1])
        {
            endA--;
            endB--;
        }
        for (var i = 0; i < start; i++)
            done.Add(new(' ', i + 1, i + 1, a[i]));
        var plus = new List<DiffLine>();
        foreach (var (op, i, j) in Steps(a, start, endA, b, start, endB))
        {
            if (op == '+')
                plus.Add(new('+', 0, j + 1, b[j]));
            else if (op == '-')
                done.Add(new('-', i + 1, 0, a[i]));
            else
            {
                done.AddRange(plus);
                plus.Clear();
                done.Add(new(' ', i + 1, j + 1, a[i]));
            }
        }
        done.AddRange(plus);
        for (int i = endA, j = endB; i < a.Length; i++, j++)
            done.Add(new(' ', i + 1, j + 1, a[i]));
        return done;
    }

    static List<(char Op, int A, int B)> Steps(string[] textA, int fromA, int toA, string[] textB, int fromB, int toB)
    {
        int n = toA - fromA, m = toB - fromB;
        var steps = new List<(char, int, int)>(n + m);
        void Replaced()
        {
            for (var i = 0; i < n; i++)
                steps.Add(('-', fromA + i, 0));
            for (var j = 0; j < m; j++)
                steps.Add(('+', 0, fromB + j));
        }
        if (n == 0 || m == 0)
        {
            Replaced();
            return steps;
        }
        // Numbers compare faster than texts.
        var names = new Dictionary<string, int>();
        int Name(string s)
        {
            if (!names.TryGetValue(s, out var id))
                names[s] = id = names.Count;
            return id;
        }
        int[] a = new int[n], b = new int[m];
        for (var i = 0; i < n; i++)
            a[i] = Name(textA[fromA + i]);
        for (var j = 0; j < m; j++)
            b[j] = Name(textB[fromB + j]);

        var most = Math.Min(n + m, MostSteps);
        var mid = most + 1;
        var v = new int[2 * most + 3];
        var trail = new List<int[]>();
        var found = -1;
        for (var d = 0; d <= most && found < 0; d++)
        {
            trail.Add(v[(mid - d - 1)..(mid + d + 2)]);
            for (var k = -d; k <= d; k += 2)
            {
                var x = k == -d || k != d && v[mid + k - 1] < v[mid + k + 1] ? v[mid + k + 1] : v[mid + k - 1] + 1;
                var y = x - k;
                while (x < n && y < m && a[x] == b[y])
                {
                    x++;
                    y++;
                }
                v[mid + k] = x;
                if (x >= n && y >= m)
                {
                    found = d;
                    break;
                }
            }
        }
        if (found < 0)
        {
            Replaced();     // almost nothing is the same any more
            return steps;
        }
        int p = n, q = m;
        for (var d = found; d > 0; d--)
        {
            var old = trail[d];
            int c = d + 1, k = p - q;
            var from = k == -d || k != d && old[c + k - 1] < old[c + k + 1] ? k + 1 : k - 1;
            int x = old[c + from], y = x - from;
            while (p > x && q > y)
                steps.Add((' ', fromA + --p, fromB + --q));
            steps.Add(from == k + 1 ? ('+', 0, fromB + y) : ('-', fromA + x, 0));
            (p, q) = (x, y);
        }
        while (p > 0 && q > 0)
            steps.Add((' ', fromA + --p, fromB + --q));
        steps.Reverse();
        return steps;
    }
}
