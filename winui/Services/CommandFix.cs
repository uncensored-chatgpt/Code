using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace NoFilterGPT.Code.Services;

// Windows PowerShell 5.1 trips over things models write all the time: it does not know && and ||, it takes the quotes out of
// node -e "...", and it calls a command failed that worked but printed a note, or that only found nothing.
static class CommandFix
{
    // The exit code for "PowerShell says no, but no program failed". Whether something really went wrong shows in what it printed.
    public const int Unsure = 19790;

    // The end of every command: the program's own exit code instead of PowerShell's plain 1.
    // Set, not "exit": that would throw away tables PowerShell has not printed yet.
    public static string WithExit(string command)
    {
        var (text, chained) = Chain(command);
        return text + "\n" + (chained ? "" : "$nfgOk=$?; ") + "if(-not $nfgOk){if($LASTEXITCODE){$host.SetShouldExit($LASTEXITCODE)}else{$host.SetShouldExit(" + Unsure + ")}}";
    }

    public static bool ReallyFailed(int code, string output) =>
        code != 0 && (code != Unsure || Regex.IsMatch(output, @"FullyQualifiedErrorId : (?!NativeCommandError)"));

    // findstr and its like end with 1 when there is no match. That is an answer, not a failure.
    public static bool FoundNothing(string command, int code, string output) =>
        code == 1 && output.Trim().Length == 0 && Regex.IsMatch(command, @"(^|[|;]\s*)(findstr|grep|rg)(\.exe)?\s[^|;]*$", RegexOptions.IgnoreCase);

    // Both outputs are caught anyway. Merged by PowerShell, every note a program prints turns into an error.
    // Not when the output goes to a file: there it belongs.
    static readonly Regex Merged = new(@"(?<![^=]>[^;|&\n]*)\s+2>&1\s*$", RegexOptions.Compiled);

    // a && b || c, for a PowerShell that does not know it. Chained: the last statement left its result in $nfgOk.
    public static (string Text, bool Chained) Chain(string command)
    {
        command = Merged.Replace(command, "");
        if (!command.Contains("&&", StringComparison.Ordinal) && !command.Contains("||", StringComparison.Ordinal))
            return (command, false);
        var statements = new List<List<(string Op, string Text)>>();
        var now = new List<(string Op, string Text)>();
        var part = new StringBuilder();
        var op = "";
        var depth = 0;
        void EndPart()
        {
            now.Add((op, part.ToString().Trim()));
            part.Clear();
            op = "";
        }
        for (var i = 0; i < command.Length; i++)
        {
            var c = command[i];
            var next = i + 1 < command.Length ? command[i + 1] : '\0';
            // Text blocks, comments and raw arguments are left to PowerShell.
            if (c == '@' && (next is '"' or '\'') || c == '#' && (i == 0 || char.IsWhiteSpace(command[i - 1])) || command.AsSpan(i).StartsWith("--%"))
                return (command, false);
            if (c == '`' && next != '\0')
            {
                part.Append(c).Append(next);
                i++;
            }
            else if (c is '"' or '\'')
            {
                var end = EndOfString(command, i);
                if (end < 0)
                    return (command, false);
                part.Append(command, i, end - i + 1);
                i = end;
            }
            else if (c == next && (c is '&' or '|'))
            {
                if (depth != 0)
                    return (command, false);
                EndPart();
                op = c == '&' ? "&&" : "||";
                i++;
            }
            else if (depth == 0 && (c == ';' || c == '\n' && !(op.Length > 0 && part.ToString().Trim().Length == 0)))
            {
                EndPart();
                statements.Add(now);
                now = [];
            }
            else
            {
                depth += c is '(' or '{' or '[' ? 1 : c is ')' or '}' or ']' ? -1 : 0;
                part.Append(c);
            }
        }
        EndPart();
        statements.Add(now);
        statements.RemoveAll(s => s.Count == 1 && s[0].Text.Length == 0);
        if (depth != 0 || statements.Count == 0 || statements.Any(s => s.Any(p => p.Text.Length == 0)))
            return (command, false);
        var sb = new StringBuilder();
        foreach (var s in statements)
        {
            sb.Append(s.Count > 1 ? Merged.Replace(s[0].Text, "") : s[0].Text).Append('\n');
            if (s.Count == 1)
                continue;
            sb.Append("$nfgOk=$?\n");
            foreach (var (o, t) in s.Skip(1))
                sb.Append(o == "&&" ? "if($nfgOk){\n" : "if(-not $nfgOk){\n").Append(Merged.Replace(t, "")).Append("\n$nfgOk=$?\n}\n");
        }
        return (sb.ToString().TrimEnd(), statements[^1].Count > 1);
    }

    // Models sleep for minutes because they can only guess when something is ready. A command is over when it returns and leaves
    // nothing running, so there is never something to sleep for between two commands, except a page, and that has page_action wait.
    public const int OnlySleep = 5, LongestSleep = 10;
    static readonly Regex Sleep = new(@"(?<![\w\-./\\$])(?:Start-Sleep|sleep)\s+(?:-(?<unit>s|sec\w*|m|ms|mil\w*)[\s:]+)?(?<n>\d+(?:\.\d+)?)(?![\w.])",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Shortens long sleeps. Asked is how many seconds the longest one wanted, 0 when nothing was changed. Text in quotes is left alone.
    public static (string Text, double Asked, bool Only) Wake(string command)
    {
        if (!Sleep.IsMatch(command) || command.Contains("@'", StringComparison.Ordinal) || command.Contains("@\"", StringComparison.Ordinal))
            return (command, 0, false);
        var quoted = new List<(int From, int To)>();
        for (var i = 0; i < command.Length; i++)
        {
            if (command[i] == '`')
                i++;
            else if (command[i] is '"' or '\'')
            {
                var end = EndOfString(command, i);
                if (end < 0)
                    return (command, 0, false);
                quoted.Add((i, end));
                i = end;
            }
        }
        bool Bare(Match m) => !quoted.Any(q => m.Index > q.From && m.Index < q.To);
        var rest = Sleep.Replace(command, m => Bare(m) ? "" : m.Value);
        // Nothing but sleeping, and saying so.
        var only = Regex.IsMatch(rest, @"^\s*(?:(?:(?:echo|Write-Output|Write-Host)\s+(?:""[^""$]*""|'[^']*'|[\w .!-]+))?\s*(?:;|&&|\n|$)\s*)*$", RegexOptions.IgnoreCase);
        double most = only ? OnlySleep : LongestSleep, asked = 0;
        var text = Sleep.Replace(command, m =>
        {
            var seconds = double.Parse(m.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture);
            if (m.Groups["unit"].Value.StartsWith('m') || m.Groups["unit"].Value.StartsWith('M'))
                seconds /= 1000;
            if (!Bare(m) || seconds <= most)
                return m.Value;
            asked = Math.Max(asked, seconds);
            return "Start-Sleep -Seconds " + most;
        });
        return (text, asked, only);
    }

    public static string AboutSleep(double asked, bool only) =>
        "\n[Slept " + (only ? OnlySleep : LongestSleep) + " s instead of " + asked.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s. "
        + (only ? "Sleeping between commands does not help: a command has finished when it returns, and nothing keeps running after it. " : "")
        + "To wait for the page, use page_action with action wait and a script that becomes true when it is ready; it goes on at that moment.]";

    // Where the string that starts at i ends for PowerShell, or -1.
    static int EndOfString(string s, int i)
    {
        var q = s[i];
        for (var k = i + 1; k < s.Length; k++)
        {
            if (q == '"' && s[k] == '`')
                k++;
            else if (s[k] == q)
            {
                if (k + 1 >= s.Length || s[k + 1] != q)
                    return k;
                k++;
            }
        }
        return -1;
    }

    // The same, the way bash reads it: \" does not end it.
    static int EndOfBashString(string s, int i)
    {
        for (var k = i + 1; k < s.Length; k++)
        {
            if (s[k] == '\\' && s[i] == '"')
                k++;
            else if (s[k] == s[i])
                return k;
        }
        return -1;
    }

    static readonly Regex Inline = new(@"^\s*(?:cd\s+(?<dir>""[^""]+""|'[^']+'|[^\s;&|""']+)\s*(?:;|&&)\s*)?(?<exe>node|python3?|py)(?:\.exe)?\s+(?<flags>(?:-{1,2}[\w-]+(?:=[\w-]+)?\s+)*?)(?<e>-e|-p|-pe|--eval|--print|-c)\s+(?=[""'])",
        RegexOptions.Compiled | RegexOptions.Singleline);

    // node -e "..." and python -c "..." as the whole command: the program is started without PowerShell, so the script arrives
    // as it was written. Null: something else, or not clear where the script ends. Then PowerShell gets it as before.
    public static (string Exe, List<string> Args, string Dir)? Script(string command, string workspace)
    {
        command = Regex.Replace(command, @"\s+2>&1\s*$", "").TrimEnd().TrimEnd(';').TrimEnd();
        var m = Inline.Match(command);
        if (!m.Success)
            return null;
        int open = m.Length, last = command.Length - 1;
        if (last <= open)
            return null;
        var body = command[(open + 1)..last];
        if (EndOfString(command, open) == last && !body.Contains("\"\"", StringComparison.Ordinal))
        {
            if (command[open] == '\'')
                body = body.Replace("''", "'");
            else if (body.Contains("`\"", StringComparison.Ordinal))
                body = Regex.Replace(body, "`([\"`]|\\$(?!\\{))", "$1");
        }
        else if (EndOfBashString(command, open) != last)
            return null;
        // PowerShell would have put a value of its own in here.
        if (command[open] == '"' && Regex.IsMatch(body, @"\$(env:|pwd\b|home\b|PSScriptRoot\b|\((Get-|pwd\b|\$))", RegexOptions.IgnoreCase))
            return null;
        // Every quote escaped: that was for the shell. Only some: that belongs to the script.
        if (body.Contains("\\\"", StringComparison.Ordinal) && !Regex.IsMatch(body, "(?<!\\\\)\""))
            body = body.Replace("\\\"", "\"");
        var dir = workspace;
        if (m.Groups["dir"].Success)
        {
            try { dir = Path.GetFullPath(Path.Combine(workspace, m.Groups["dir"].Value.Trim('"', '\''))); }
            catch (Exception) { return null; }
            if (!Directory.Exists(dir))
                return null;
        }
        if (OnPath(m.Groups["exe"].Value + ".exe") is not { } exe)
            return null;
        var args = m.Groups["flags"].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
        args.Add(m.Groups["e"].Value);
        args.Add(body);
        return (exe, args, dir);
    }

    static string? OnPath(string file)
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var full = Path.Combine(Environment.ExpandEnvironmentVariables(dir.Trim().Trim('"')), file);
                if (Path.IsPathRooted(full) && File.Exists(full))
                    return full;
            }
            catch (Exception) { }
        }
        return null;
    }

    // What helps the model after a mistake PowerShell explains badly.
    public static string Hint(string command, string output)
    {
        if (Regex.IsMatch(command, @"\b(node|python3?|py)(\.exe)?\s.*?(-e|-c|--eval)\s", RegexOptions.IgnoreCase | RegexOptions.Singleline)
            && Regex.IsMatch(output, @"SyntaxError|ReferenceError|NameError|ParserError|\[eval\]"))
            return "\nNote: quotes inside a script on the command line easily get lost in Windows PowerShell. Write the script to a file with write_file and run that file.";
        if (output.Contains("ParserError", StringComparison.Ordinal))
            return "\nNote: this is Windows PowerShell 5.1. It has no ?:, no ?? and no bash syntax. Put anything longer into a .js, .py or .ps1 file with write_file and run that file.";
        return "";
    }
}
