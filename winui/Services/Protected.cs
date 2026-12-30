using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace NoFilterGPT.Code.Services;

// Files the agent never opens, changes or deletes with its own tools: keys, passwords and private settings.
// The usual ones always are (Always); a project can add its own in .nofiltergpt-protected, one name or pattern a line.
// Programs the agent runs can still use them (an app reads its own .env): a command that names one needs the user's yes.
public static class Protected
{
    public const string ListFile = ".nofiltergpt-protected";

    public static readonly string[] Always =
    [
        ".env", ".env.*", ".dev.vars", ".dev.vars.*", "*.pem", "*.key", "*.pfx", "*.p12", "*.keystore", "*.jks",
        "id_rsa*", "id_ed25519*", "id_ecdsa*", ".npmrc", ".pypirc", ".netrc", ".git-credentials",
        "secrets.json", "secrets.*.json", "credentials.json", "*credentials*.json", "service-account*.json", "*-firebase-adminsdk-*.json",
        ".ssh/", ".aws/", ".gnupg/", ListFile,
    ];

    // Examples that hold no real values: the agent may read and write these.
    static readonly string[] Examples = [".env.example", ".env.sample", ".env.template", ".env.dist", ".env.defaults"];

    public static List<string> Own(string workspace)
    {
        try
        {
            var path = Path.Combine(workspace, ListFile);
            return File.Exists(path)
                ? File.ReadAllLines(path).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).Distinct().ToList()
                : [];
        }
        catch (Exception) { return []; }
    }

    public static void SaveOwn(string workspace, IEnumerable<string> rules)
    {
        var path = Path.Combine(workspace, ListFile);
        var list = rules.Select(r => r.Trim().Replace('\\', '/')).Where(r => r.Length > 0).Distinct().ToList();
        if (list.Count == 0)
        {
            if (File.Exists(path))
                File.Delete(path);
            return;
        }
        File.WriteAllText(path, "# Files the NoFilterGPT Code agent must not open or change. One name or pattern a line (* = anything).\n"
            + string.Join("\n", list) + "\n", new UTF8Encoding(false));
    }

    static readonly Dictionary<string, Regex> Made = new();

    static Regex Glob(string pattern)
    {
        lock (Made)
        {
            if (!Made.TryGetValue(pattern, out var rx))
                Made[pattern] = rx = new Regex("^" + Regex.Escape(pattern).Replace(@"\*", "[^/]*").Replace(@"\?", "[^/]") + "$", RegexOptions.IgnoreCase);
            return rx;
        }
    }

    // The name of the file itself: Windows opens ".env" for ".env::$DATA", ".env." and ".env " as well.
    static string Plain(string rel) => string.Join('/', rel.Split('/').Select(p => (p.IndexOf(':') is var at and >= 0 ? p[..at] : p).TrimEnd('.', ' ')));

    static bool Example(string rel) => Examples.Contains(Plain(rel).Split('/')[^1], StringComparer.OrdinalIgnoreCase);

    // "name" and "*.ext" match a file name anywhere; "folder/" a folder anywhere; "a/b.txt" that path from the project root.
    static bool Matches(string rel, string rule)
    {
        rule = rule.Trim().Replace('\\', '/').TrimStart('/');
        if (rule.Length == 0)
            return false;
        rel = Plain(rel);
        var parts = rel.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return false;
        if (rule.EndsWith('/'))
        {
            var dir = rule.TrimEnd('/');
            if (dir.Contains('/'))
                return rel.StartsWith(dir + "/", StringComparison.OrdinalIgnoreCase) || rel.Equals(dir, StringComparison.OrdinalIgnoreCase);
            return parts.Any(p => Glob(dir).IsMatch(p));
        }
        if (rule.Contains('/'))
            return Glob(rule).IsMatch(rel);
        return Glob(rule).IsMatch(parts[^1]);
    }

    /// The rule that protects this file or folder of the project, or null.
    public static string? Rule(string workspace, string full)
    {
        string rel;
        try { rel = Path.GetRelativePath(workspace, full).Replace('\\', '/'); }
        catch (Exception) { return null; }
        if (rel.StartsWith("..", StringComparison.Ordinal) || rel == ".")
            return null;
        if (Example(rel))
            return null;
        return Always.Concat(Own(workspace)).FirstOrDefault(r => Matches(rel, r));
    }

    public static bool Is(string workspace, string full) => Rule(workspace, full) != null;

    /// The same question for many files of one project: the rules are read once.
    public static Func<string, bool> Of(string workspace)
    {
        var rules = Always.Concat(Own(workspace)).ToList();
        return rel => !Example(rel) && rules.Any(r => Matches(rel, r));
    }

    /// For a file that may be anywhere: one dropped on the window, picked for a mini-tool, or asked for by the preview.
    /// The usual names are protected everywhere; the own rules are those of the project the file is in.
    public static bool Anywhere(string full)
    {
        try
        {
            full = Path.GetFullPath(full);
            for (var at = Path.GetDirectoryName(full); at != null; at = Path.GetDirectoryName(at))
                if (File.Exists(Path.Combine(at, ListFile)))
                    return Is(at, full);
            var top = Path.GetPathRoot(full) ?? "";
            var rel = full[top.Length..].Replace('\\', '/');
            return rel.Length > 0 && !Example(rel) && Always.Any(r => Matches(rel, r));
        }
        catch (Exception) { return false; }
    }

    /// Why a file was left out, for the person who picked it.
    public static string Sorry(string full) => Path.GetFileName(full) + " is protected (keys or private settings), so it isn't shared with the AI.";

    // The protected file a command names ("cat .env", "type config\secrets.json", "gc .en*"), or null. Read as it is written and
    // once more the way the shell puts it together: .e"n"v, .e`nv and ".e" + "nv" are all .env.
    public static string? InCommand(string workspace, string command) =>
        Named(workspace, command) ?? Named(workspace, Regex.Replace(Regex.Replace(command, @"[""']\s*\+\s*[""']", ""), @"[""'`^]", ""));

    static string? Named(string workspace, string command)
    {
        // A list of names shows nothing that is in the files.
        var onlyLists = Regex.IsMatch(command, @"^\s*(ls|dir|gci|Get-ChildItem)\b[^|;&\r\n]*$", RegexOptions.IgnoreCase);
        foreach (Match m in Regex.Matches(command, @"[^\s""'`;|&<>(){}=,]+"))
        {
            var word = m.Value.Trim().TrimEnd('.', ':');
            if (word.Length == 0 || word.StartsWith('-') || word.Contains("://"))
                continue;
            if (word.AsSpan().IndexOfAny("*?[") >= 0)
            {
                if (!onlyLists && Caught(workspace, word) is { } caught)
                    return caught;
                continue;
            }
            string full;
            try { full = Path.GetFullPath(Path.Combine(workspace, word.Replace('/', Path.DirectorySeparatorChar))); }
            catch (Exception) { continue; }
            if (Is(workspace, full))
                return Plain(Path.GetRelativePath(workspace, full).Replace('\\', '/'));
        }
        return null;
    }

    // The first protected file of the project that a pattern such as ".en*", "*" or "config/[s]ecrets.json" stands for.
    static string? Caught(string workspace, string pattern)
    {
        try
        {
            var parts = pattern.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || Path.IsPathRooted(pattern) && !Path.GetFullPath(pattern[..pattern.AsSpan().IndexOfAny("*?[")]).StartsWith(Path.GetFullPath(workspace), StringComparison.OrdinalIgnoreCase))
                return null;
            if (Path.IsPathRooted(pattern))
                parts = Path.GetRelativePath(workspace, pattern).Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            var at = new List<string> { Path.GetFullPath(workspace) };
            for (var i = 0; i < parts.Length; i++)
            {
                var last = i == parts.Length - 1;
                var next = new List<string>();
                if (parts[i].AsSpan().IndexOfAny("*?[") < 0)
                    next.AddRange(at.Select(d => Path.GetFullPath(Path.Combine(d, parts[i]))).Where(p => last ? File.Exists(p) || Directory.Exists(p) : Directory.Exists(p)));
                else
                {
                    var rx = new Regex("^" + Regex.Escape(parts[i]).Replace(@"\*", ".*").Replace(@"\?", ".").Replace(@"\[", "[") + "$", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100));
                    foreach (var d in at)
                        next.AddRange((last ? Directory.EnumerateFileSystemEntries(d) : Directory.EnumerateDirectories(d)).Take(5000).Where(p => rx.IsMatch(Path.GetFileName(p))));
                }
                at = next;
                if (at.Count == 0 || at.Count > 5000)
                    return null;
            }
            return at.FirstOrDefault(p => Is(workspace, p)) is { } hit ? Path.GetRelativePath(workspace, hit).Replace('\\', '/') : null;
        }
        catch (Exception) { return null; }
    }
}
