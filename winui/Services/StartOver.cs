using System.Diagnostics;
using System.IO;

namespace NoFilterGPT.Code.Services;

// "Reset" in Settings: puts the app back to how it was on the first day.
// The files are taken away at the start of the next copy, before anything reads them, because an open app has them in use.
// Only what is named here goes. Projects, results, downloaded models, the logs and what updates need always stay.
public static class StartOver
{
    static string Asked => At("start-over");
    static string At(string name) => Path.Combine(UiSettings.DirectoryPath, name);

    static readonly string[] Files = ["account.dat", "credit.json", "config.json", "config.json.bak", ".env", "proxies.json", "draft.json", "best-models.json"];
    static readonly string[] Folders = ["browser", "tools-web", "shared-web", "shared-tools"];
    static readonly string[] ChatFiles = ["chat-titles.json", "hidden-chats.json"];
    static readonly string[] ChatFolders = ["sessions", "checkpoints"];

    // Leaves the note and starts the next copy, which waits until this one is closed.
    public static async Task Begin(bool chats)
    {
        Directory.CreateDirectory(UiSettings.DirectoryPath);
        File.WriteAllText(Asked, chats ? "chats" : "");
        // Also at the server, so the key of this PC stops working. Without a connection the reset goes on.
        try { await Task.WhenAny(Account.SignOut(), Task.Delay(4000)); }
        catch (Exception) { }
        var next = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        next.ArgumentList.Add("--after");
        next.ArgumentList.Add(Environment.ProcessId.ToString());
        Process.Start(next)?.Dispose();
    }

    // The copy that asked for this one has to be gone first.
    public static void WaitForOld()
    {
        var args = Environment.GetCommandLineArgs();
        var at = Array.IndexOf(args, "--after");
        if (at < 0 || at + 1 >= args.Length || !int.TryParse(args[at + 1], out var id))
            return;
        try
        {
            using var old = Process.GetProcessById(id);
            if (!old.ProcessName.Equals(Process.GetCurrentProcess().ProcessName, StringComparison.OrdinalIgnoreCase) || old.WaitForExit(12000))
                return;
            old.Kill(entireProcessTree: true);
            old.WaitForExit(4000);
        }
        catch (Exception) { }       // already gone
    }

    public static void Finish()
    {
        if (!File.Exists(Asked))
            return;
        try
        {
            var chats = File.ReadAllText(Asked).Trim() == "chats";
            // The mini-tools they made are their work, like a project: the list of them stays.
            var tools = UiSettings.Load().MyTools;
            new UiSettings { MyTools = tools }.Save();
            foreach (var name in chats ? Files.Concat(ChatFiles) : Files)
                Drop(() => File.Delete(At(name)));
            foreach (var file in Directory.EnumerateFiles(UiSettings.DirectoryPath, "run-state*.json").ToList())
                Drop(() => File.Delete(file));
            foreach (var name in chats ? Folders.Concat(ChatFolders) : Folders)
                Drop(() =>
                {
                    if (Directory.Exists(At(name)))
                        Directory.Delete(At(name), recursive: true);
                });
        }
        catch (Exception ex) { App.LogCrash("StartOver", ex); }
        // Whatever happened, it is tried once. Otherwise the next start would take away what is new by then.
        Drop(() => File.Delete(Asked));
    }

    // The browser's own processes can hold a file for a moment after the app is gone.
    static void Drop(Action delete)
    {
        for (var i = 0; ; i++)
        {
            try
            {
                delete();
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (i == 15)
                {
                    App.LogCrash("StartOver", ex);
                    return;
                }
                Thread.Sleep(300);
            }
        }
    }
}
