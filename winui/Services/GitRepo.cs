using System.Diagnostics;
using System.IO;
using System.Text;

namespace NoFilterGPT.Code.Services;

// The project's git, through the git program: what changed, branches, commits, history, and GitHub (with the gh program).
// Nothing here runs by itself: every call comes from a button the user pressed in the Git window.
public sealed partial class GitRepo(string folder)
{
    public string Folder { get; } = folder;

    public sealed record Result(int Code, string Out, string Err)
    {
        public bool Ok => Code == 0;
        public string Said => (Err.Trim().Length > 0 ? Err : Out).Trim();
    }

    public sealed record Change(string Status, string Path)
    {
        public string Label => Status switch
        {
            "??" => "new", "A" => "added", "D" => "deleted", "R" => "renamed", "M" => "changed", _ => "changed",
        };
    }

    public sealed record Commit(string Hash, string Subject, string When, string Author);

    public static async Task<Result> Run(string folder, string exe, IEnumerable<string> args, int seconds = 30, CancellationToken cancel = default)
    {
        var psi = new ProcessStartInfo(exe)
        {
            WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        psi.Environment["GIT_TERMINAL_PROMPT"] = "0";        // never wait for typing in a window nobody sees
        psi.Environment["GH_PROMPT_DISABLED"] = "1";
        psi.Environment["NO_COLOR"] = "1";
        try
        {
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEndAsync(cancel);
            var error = p.StandardError.ReadToEndAsync(cancel);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(TimeSpan.FromSeconds(seconds));
            try { await p.WaitForExitAsync(limit.Token).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                try { p.Kill(true); } catch (Exception) { }
                return new Result(-1, "", "It took too long and was stopped.");
            }
            return new Result(p.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
        }
        catch (System.ComponentModel.Win32Exception) { return new Result(-2, "", exe + " is not installed."); }
    }

    Task<Result> Git(params string[] args) => Run(Folder, "git", args);
    // Push and pull. A repository on this PC or the user's own network would work offline too, but git decides where it goes.
    Task<Result> GitSlow(params string[] args) => Offline.On ? Task.FromResult(NoNet) : Run(Folder, "git", args, 120);
    static Result NoNet => new(-3, "", Offline.Sorry("GitHub"));

    public static async Task<bool> Installed() => (await Run(Path.GetTempPath(), "git", ["--version"], 10).ConfigureAwait(false)).Ok;

    public async Task<bool> IsRepo() => (await Git("rev-parse", "--is-inside-work-tree").ConfigureAwait(false)) is { Ok: true, Out: var o } && o.Trim() == "true";

    public async Task<Result> Start()
    {
        var r = await Git("init", "-b", "main").ConfigureAwait(false);
        if (!r.Ok)
            r = await Git("init").ConfigureAwait(false);
        if (!r.Ok)
            return r;
        if (!File.Exists(Path.Combine(Folder, ".gitignore")))
            await File.WriteAllTextAsync(Path.Combine(Folder, ".gitignore"), string.Join("\n", Protected.Always.Concat(["node_modules/", "dist/", "__pycache__/", ".venv/", "venv/", "*.log"])) + "\n").ConfigureAwait(false);
        return await CommitAll("First version").ConfigureAwait(false);
    }

    public async Task<string> Branch() => (await Git("branch", "--show-current").ConfigureAwait(false)).Out.Trim();

    public async Task<List<string>> Branches() =>
        (await Git("branch", "--format=%(refname:short)").ConfigureAwait(false)).Out.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    public Task<Result> Switch(string branch) => Git("switch", branch);

    public Task<Result> NewBranch(string name) => Git("switch", "-c", name);

    public async Task<List<Change>> Changes()
    {
        var r = await Git("status", "--porcelain=v1", "-uall", "-z").ConfigureAwait(false);
        var list = new List<Change>();
        var parts = r.Out.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length; i++)
        {
            var p = parts[i];
            if (p.Length < 4)
                continue;
            var code = p[..2];
            var status = code == "??" ? "??" : code.Trim().Length > 0 ? code.Trim()[..1] : "M";
            list.Add(new Change(status, p[3..]));
            if (code.Contains('R') || code.Contains('C'))
                i++;            // the old name follows
        }
        return list;
    }

    // What changed in one file: unified diff lines. A new file shows all its lines as added.
    public async Task<string> Diff(Change change)
    {
        if (Guarded(await Top().ConfigureAwait(false), change.Path))
            return "(This file is protected. It isn't shown here, and it is never committed.)";
        if (change.Status == "??")
        {
            var full = Path.Combine(Folder, change.Path);
            try
            {
                if (new FileInfo(full).Length > 400_000)
                    return "(a large new file)";
                var text = await File.ReadAllTextAsync(full).ConfigureAwait(false);
                if (text.Contains('\0'))
                    return "(a new file that is not text)";
                return string.Join("\n", text.Replace("\r\n", "\n").Split('\n').Select(l => "+" + l));
            }
            catch (Exception ex) { return "(" + ex.Message + ")"; }
        }
        var r = await Git("diff", "HEAD", "--no-color", "--", change.Path).ConfigureAwait(false);
        if (r.Out.Trim().Length == 0)
            r = await Git("diff", "--no-color", "--", change.Path).ConfigureAwait(false);
        return r.Out.Trim().Length > 0 ? r.Out : r.Said;
    }

    // The files the last commit left out because they are protected.
    public List<string> LeftOut { get; private set; } = [];

    // The names git gives are from the top of the repository, which can be above the project folder.
    async Task<string> Top() => (await Git("rev-parse", "--show-toplevel").ConfigureAwait(false)) is { Ok: true, Out: var o } && o.Trim().Length > 0
        ? o.Trim().Replace('/', Path.DirectorySeparatorChar) : Folder;

    bool Guarded(string top, string file)
    {
        var full = Path.GetFullPath(Path.Combine(top, file.Replace('/', Path.DirectorySeparatorChar)));
        return Protected.Rule(Folder, full) != null || Protected.Anywhere(full);
    }

    static List<string> Names(Result r) => r.Ok ? r.Out.Split('\0', StringSplitOptions.RemoveEmptyEntries).ToList() : [];

    /// Protected files that are in the history already, so a push takes them along.
    public async Task<List<string>> Known()
    {
        var top = await Top().ConfigureAwait(false);
        return Names(await Git("ls-files", "-z", "--full-name", ":(top)").ConfigureAwait(false)).Where(f => Guarded(top, f)).ToList();
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\bgit\b[^;&|\n]*?\s(add\s+(-A\b|--all\b|-u\b|\.(\s|$|[;&|])|\*|:/)|commit\s+(\S+\s+)*?(-a\w*|--all)\b|stash\s+(push\s+)?(-u|-a|--include-untracked|--all)\b)")]
    private static partial System.Text.RegularExpressions.Regex Everything();

    /// The protected files a command of the agent would put into git by adding everything at once.
    public async Task<List<string>> Exposes(string command)
    {
        if (!Everything().IsMatch(command) || !await IsRepo().ConfigureAwait(false) && !command.Contains("git init", StringComparison.Ordinal))
            return [];
        if (!await IsRepo().ConfigureAwait(false))
            return ProjectSecrets();
        var top = await Top().ConfigureAwait(false);
        return (await Changes().ConfigureAwait(false)).Where(c => c.Status != "D" && Guarded(top, c.Path)).Select(c => c.Path).ToList();
    }

    // Before there is a repository: what lies in the top folder and .gitignore does not name.
    List<string> ProjectSecrets()
    {
        try
        {
            var ignore = Path.Combine(Folder, ".gitignore");
            var named = File.Exists(ignore) ? File.ReadAllLines(ignore).Select(l => l.Trim().Trim('/')).ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
            return Directory.EnumerateFiles(Folder).Where(f => Protected.Rule(Folder, f) is { } rule && !named.Contains(Path.GetFileName(f)) && !named.Contains(rule)).Select(f => Path.GetFileName(f)!).ToList();
        }
        catch (Exception) { return []; }
    }

    // Everything that changed, except protected files: those stay on this PC, also when somebody added them by hand before.
    public async Task<Result> CommitAll(string message)
    {
        var top = await Top().ConfigureAwait(false);
        LeftOut = (await Changes().ConfigureAwait(false)).Where(c => c.Status != "D" && Guarded(top, c.Path)).Select(c => c.Path).Distinct().ToList();
        var add = await Git(["add", "-A", "--", ":(top)", .. LeftOut.Select(f => ":(top,exclude,literal)" + f)]).ConfigureAwait(false);
        if (!add.Ok)
            return add;
        var staged = Names(await Git("diff", "--cached", "--name-only", "--diff-filter=d", "-z").ConfigureAwait(false)).Where(f => Guarded(top, f)).Select(f => ":(top,literal)" + f).ToList();
        if (staged.Count > 0)
        {
            var hasCommit = (await Git("rev-parse", "--verify", "-q", "HEAD").ConfigureAwait(false)).Ok;
            var back = await Git(hasCommit ? ["reset", "-q", "HEAD", "--", .. staged] : ["rm", "-q", "--cached", "--", .. staged]).ConfigureAwait(false);
            if (!back.Ok)
                return back;
        }
        if (LeftOut.Count > 0 && (await Git("diff", "--cached", "--quiet").ConfigureAwait(false)).Ok)
            return new(-4, "", "Only protected files changed (" + string.Join(", ", LeftOut) + "), and those are never committed.");
        var r = await Git("commit", "-m", message).ConfigureAwait(false);
        if (!r.Ok && (r.Said.Contains("user.email", StringComparison.Ordinal) || r.Said.Contains("Please tell me who you are", StringComparison.Ordinal)))
        {
            // No name set on this PC: one for this project only, so it never changes anything else.
            var who = Environment.UserName.Length > 0 ? Environment.UserName : "me";
            await Git("config", "user.name", who).ConfigureAwait(false);
            await Git("config", "user.email", who + "@users.noreply.local").ConfigureAwait(false);
            r = await Git("commit", "-m", message).ConfigureAwait(false);
        }
        return r;
    }

    public async Task<List<Commit>> History(int n = 30)
    {
        var r = await Git("log", "-n", n.ToString(), "--pretty=format:%h%x1f%s%x1f%ar%x1f%an").ConfigureAwait(false);
        return r.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('\x1f')).Where(f => f.Length >= 4)
            .Select(f => new Commit(f[0], f[1], f[2], f[3])).ToList();
    }

    public async Task<string> Remote() => (await Git("remote", "get-url", "origin").ConfigureAwait(false)) is { Ok: true } r ? r.Out.Trim() : "";

    public async Task<Result> Push()
    {
        var branch = await Branch().ConfigureAwait(false);
        var r = await GitSlow("push").ConfigureAwait(false);
        if (!r.Ok && r.Said.Contains("no upstream", StringComparison.OrdinalIgnoreCase))
            r = await GitSlow("push", "-u", "origin", branch).ConfigureAwait(false);
        return r;
    }

    public Task<Result> Pull() => GitSlow("pull", "--ff-only");

    public static async Task<bool> GitHubReady(string folder) => !Offline.On && (await Run(folder, "gh", ["auth", "status"], 15).ConfigureAwait(false)).Ok;

    // A new private repository on the user's GitHub account, named after the folder, with this project in it.
    public async Task<Result> PublishToGitHub()
    {
        if (Offline.On)
            return NoNet;
        var name = new string(Path.GetFileName(Folder.TrimEnd(Path.DirectorySeparatorChar)).Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '-').ToArray()).Trim('-');
        return await Run(Folder, "gh", ["repo", "create", name.Length > 0 ? name : "my-project", "--private", "--source", ".", "--remote", "origin", "--push"], 180).ConfigureAwait(false);
    }
}
