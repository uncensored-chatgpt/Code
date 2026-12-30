using System.Globalization;
using System.Text.RegularExpressions;

namespace NoFilterGPT.Code.Services;

// The Windows version repairs commands for PowerShell. zsh understands what models write, so only the sleeping is left.
static class CommandFix
{
    public const int Unsure = -1;

    public static string WithExit(string command) => command;
    public static (string Text, bool Chained) Chain(string command) => (command, false);
    public static (string Exe, List<string> Args, string Dir)? Script(string command, string workspace) => null;
    public static bool ReallyFailed(int code, string output) => code != 0;

    // grep and its like end with 1 when there is no match. That is an answer, not a failure.
    public static bool FoundNothing(string command, int code, string output) =>
        code == 1 && output.Trim().Length == 0 && Regex.IsMatch(command, @"(^|[|;&]\s*)(e?grep|rg|ag|pgrep)\s[^|;&]*$", RegexOptions.IgnoreCase);

    public const int OnlySleep = 5, LongestSleep = 10;
    static readonly Regex Sleep = new(@"(?<![\w\-./\\$])sleep\s+(?<n>\d+(?:\.\d+)?)(?<unit>[smh]?)(?![\w.])", RegexOptions.Compiled);

    // Shortens long sleeps. Asked is how many seconds the longest one wanted, 0 when nothing was changed. Text in quotes is left alone.
    public static (string Text, double Asked, bool Only) Wake(string command)
    {
        if (!Sleep.IsMatch(command) || command.Contains("<<", StringComparison.Ordinal))
            return (command, 0, false);
        var quoted = new List<(int From, int To)>();
        for (var i = 0; i < command.Length; i++)
        {
            if (command[i] == '\\')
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
        var only = Regex.IsMatch(rest, @"^\s*(?:(?:(?:echo|printf)\s+(?:""[^""$]*""|'[^']*'|[\w .!-]+))?\s*(?:;|&&|\n|$)\s*)*$");
        double most = only ? OnlySleep : LongestSleep, asked = 0;
        var text = Sleep.Replace(command, m =>
        {
            var seconds = double.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) * (m.Groups["unit"].Value switch { "m" => 60, "h" => 3600, _ => 1 });
            if (!Bare(m) || seconds <= most)
                return m.Value;
            asked = Math.Max(asked, seconds);
            return "sleep " + most;
        });
        return (text, asked, only);
    }

    public static string AboutSleep(double asked, bool only) =>
        "\n[Slept " + (only ? OnlySleep : LongestSleep) + " s instead of " + asked.ToString("0.#", CultureInfo.InvariantCulture) + " s. "
        + (only ? "Sleeping between commands does not help: a command has finished when it returns, and nothing keeps running after it. " : "")
        + "To wait for the page, use page_action with action wait and a script that becomes true when it is ready; it goes on at that moment.]";

    static int EndOfString(string s, int i)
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

    // What helps the model after a mistake that is easy to misread on a Mac.
    public static string Hint(string command, string output)
    {
        if (output.Contains("command not found: python\n", StringComparison.Ordinal) || output.TrimEnd().EndsWith("command not found: python", StringComparison.Ordinal))
            return "\nNote: on a Mac it is called python3.";
        if (output.Contains("xcode-select", StringComparison.Ordinal) && output.Contains("install", StringComparison.OrdinalIgnoreCase))
            return "\nNote: this Mac does not have Apple's command line tools yet. Tell the user to run: xcode-select --install";
        if (output.Contains("no matches found:", StringComparison.Ordinal))
            return "\nNote: zsh stops when a pattern such as *.txt matches no file. Put it in quotes if the program should get it as it is.";
        if (output.Contains("externally-managed-environment", StringComparison.Ordinal))
            return "\nNote: make a virtual environment in the project first: python3 -m venv .venv && .venv/bin/pip install ...";
        if (Regex.IsMatch(command, @"\bsed\s+(-\w+\s+)*-i\s+['""]?s") && output.Contains("sed:", StringComparison.Ordinal))
            return "\nNote: on a Mac, sed needs an empty text after -i: sed -i '' 's/a/b/' file";
        return "";
    }
}
