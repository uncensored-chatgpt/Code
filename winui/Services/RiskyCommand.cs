using System.Text.RegularExpressions;

namespace NoFilterGPT.Code.Services;

// Commands of the agent that the user is asked about first (unless they chose "run without asking"): what can't be undone.
// Undo only covers the agent's own file changes, not what a command does. This is a safety net for mistakes, not a lock:
// a program the agent wrote itself can do the same things.
public static class RiskyCommand
{
    const string Remove = @"(?<![\w.-])(?:rm|ri|rd|del|erase|rmdir|Remove-Item)(?![\w-])";
    const string Fetch = @"\b(?:curl|wget|iwr|irm|Invoke-WebRequest|Invoke-RestMethod|DownloadString|DownloadFile|DownloadData|Start-BitsTransfer|certutil|bitsadmin)\b";
    const string Program = @"\.(?:exe|msi|msix|bat|cmd|com|scr|ps1|vbs|jar|sh|command|pkg|dmg|py|js|mjs)";

    static (Regex, string) Rule(string pattern, string why) => (new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250)), why);

    static readonly (Regex Rx, string Why)[] Rules =
    [
        // rm -rf, Remove-Item x -r, rd /q /s ... whatever order the switches are in
        Rule(@"\brm\s+(?:-\w*[rf]\w*\s+)+", "deletes files or folders for good"),
        Rule(Remove + @"[^|;&\r\n]*?(?:\s-r(?:e(?:c(?:u(?:r(?:s(?:e)?)?)?)?)?)?(?![\w-])|\s-[fvid]*r[fvidr]*(?![\w-])|\s--recursive\b|/s\b)", "deletes files or folders recursively"),
        Rule(Remove + @"[^|;&\r\n]*?(?:[\s""'\\/])\*(?:\.\*)?(?=[""'\s;|&)}]|$)", "deletes everything in a folder"),
        Rule(@"\|\s*(?:xargs\b[^|;]*?\s)?(?:Remove-Item|ri|rm|del|erase)(?![\w.-])|\|\s*(?:%|ForEach(?:-Object)?)\s*\{[^}]*(?<![\w.-])(?:Remove-Item|ri|rm|del|erase)(?![\w-])", "deletes every file a list finds"),
        Rule(@"\bfind\b[^|;]*\s-(?:delete\b|exec(?:dir)?\s+rm\b)|\bshutil\.rmtree\b|\bDirectory\]::Delete\b|\brimraf\b|\bfs\.(?:rm|rmdir)(?:Sync)?\b.*recursive|\brobocopy\b.*\s/(?:mir|purge)\b", "deletes files or folders recursively"),
        Rule(@"\bformat\b\s+\w:|\bFormat-Volume\b|\bdiskpart\b|\b(?:Clear|Initialize)-Disk\b|\bRemove-Partition\b|\bdiskutil\s+(?:erase|partition|zero|secureErase|apfs\s+delete)|\bnewfs_|\bmkfs\b|\bdd\b.*\bof=/dev/", "erases or repartitions a disk"),
        Rule(@"\bgit\b[^|;&\r\n]*?\s(?:push\b[^|;&\r\n]*?\s(?:--force|--mirror|--delete|-\w*f|\+\S)|reset\b[^|;&\r\n]*?\s--hard|clean\b[^|;&\r\n]*?\s(?:-\w*f|--force)|checkout\s+(?:-f\b|--force\b|(?:\S+\s+)?--\s+[.*:]|\.(?=\s|$))|restore\s+(?:--worktree\s+|-W\s+)?[.*:](?=[\s/*]|$)|stash\s+(?:drop|clear)\b|branch\b[^|;&\r\n]*?\s(?-i:-D)\b)", "discards or overwrites git history or work"),
        Rule(@"\|\s*(?:sudo\s+)?(?:iex|Invoke-Expression|sh|bash|zsh|dash|ksh|fish|pwsh|powershell|cmd)(?:\.exe)?(?![\w.-])|(?<![\w-])(?:iex|Invoke-Expression)(?![\w-]).*" + Fetch + @"|\b(?:ba|z|da)?sh\b\s+(?:-\w+\s+)?[""']?(?:<\(|\$\()\s*(?:curl|wget)\b|\beval\b[^|;]*(?:curl|wget)\b", "downloads and runs a script"),
        Rule(Fetch + @"[^;&\r\n]*\|\s*(?:python3?|node|perl|ruby|php)\b(?!\s+-(?:m|c|e|p|r|n)\b)", "downloads and runs a script"),
        // the same file is fetched and then used: curl -o setup.exe ...; ./setup.exe
        Rule(Fetch + @"[^;|&\r\n]*?(?<![\w.-])([\w.-]+" + Program + @")\b[\s\S]*?[;&|\r\n][\s\S]*?(?<![\w-])\1", "downloads a program and runs it"),
        Rule(@"\b(?:powershell|pwsh)(?:\.exe)?\b[^|;]*?\s-e(?:c|nc|nco\w*)?\s+[A-Za-z0-9+/=]{20,}|\bmshta\b|\bregsvr32\b.*https?:|\brundll32\b.*javascript:", "runs a hidden command"),
        Rule(@"\b(?:shutdown|Restart-Computer|Stop-Computer)\b|\breg(?:\.exe)?\s+(?:delete|add|import)\b|\b(?:Remove|Set|New)-ItemProperty\b.*\b(?:HKLM|HKCU)|\bbcdedit\b|\bvssadmin\b|\bwevtutil\s+cl\b|\bnetsh\s+advfirewall\b|\b(?:Set|Add)-MpPreference\b|\bschtasks\b.*\s/(?:create|delete|change)\b|\bRegister-ScheduledTask\b|\bNew-Service\b|\bsc(?:\.exe)?\s+(?:create|config|delete)\b|\bcrontab\s+-r\b|\blaunchctl\s+(?:load|bootstrap|remove)\b|\bSet-ExecutionPolicy\b(?!.*\bProcess\b)", "changes system state"),
        Rule(@"(?:^|[;&|\s])sudo\s|\bosascript\b|\s-Verb\s+RunAs\b", "runs with administrator rights or controls other programs"),
    ];

    /// What makes this command worth asking about, or null.
    public static string? Why(string command)
    {
        foreach (var (rx, why) in Rules)
            try { if (rx.IsMatch(command)) return why; }
            catch (RegexMatchTimeoutException) { return "is too long to check"; }
        return null;
    }
}
