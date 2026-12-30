using System.Diagnostics;
using System.Runtime.InteropServices;

namespace NoFilterGPT.Code.Services;

// What the shared engine needs to know about the Mac it runs on.
public static partial class Mac
{
    // Drawing is the app's part (App/Mac/Ui.cs, ForTool): picture, longest side, draw again, most bytes.
    public static Func<byte[], int, bool, int, (string Mime, byte[] Bytes)?>? ToolPicture;

    public static bool Is { get; } = OperatingSystem.IsMacOS();

    // Contents/Resources of the app. A build that is not packed yet has everything next to the program.
    public static string Resources { get; } =
        Directory.Exists(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "Resources"))
            ? System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "Resources"))
            : AppContext.BaseDirectory;

    // ".../NoFilterGPT Code.app", or empty when this copy is not packed.
    public static string Bundle { get; } = FindBundle();

    static string FindBundle()
    {
        var contents = System.IO.Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd('/', '\\')) ?? "";
        var app = System.IO.Path.GetDirectoryName(contents) ?? "";
        return app.EndsWith(".app", StringComparison.Ordinal) ? app : "";
    }

    // Uno's starter program does not hand the words behind the program's name on to .NET; macOS still knows them.
    public static string[] Args { get; } = FindArgs();

    [DllImport("libSystem.dylib")] static extern IntPtr _NSGetArgc();
    [DllImport("libSystem.dylib")] static extern IntPtr _NSGetArgv();

    static string[] FindArgs()
    {
        if (!Is)
            return Environment.GetCommandLineArgs();
        var count = Marshal.ReadInt32(_NSGetArgc());
        var list = Marshal.ReadIntPtr(_NSGetArgv());
        return Enumerable.Range(0, count).Select(i => Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(list, i * IntPtr.Size)) ?? "").ToArray();
    }

    static string? _path;

    // Where programs are found. An app started from the Dock only gets the system's folders, so node, python or git from
    // Homebrew, nvm and the like would be "not found". The user's own shell knows them.
    public static string Path => _path ??= FindPath();

    static string FindPath()
    {
        var mine = Environment.GetEnvironmentVariable("PATH") ?? "";
        if (!Is)
            return mine;
        var found = "";
        try
        {
            const string mark = "__NFG_PATH__";
            var psi = new ProcessStartInfo("/bin/zsh") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
            foreach (var a in new[] { "-l", "-i", "-c", "printf '" + mark + "%s" + mark + "' \"$PATH\"" })
                psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            p.StandardInput.Close();
            p.ErrorDataReceived += (_, _) => { };
            p.BeginErrorReadLine();
            var text = p.StandardOutput.ReadToEndAsync();
            if (text.Wait(6000) && text.Result.Split(mark) is { Length: >= 3 } parts)
                found = parts[1];
            else
                try { p.Kill(true); } catch (Exception) { }
        }
        catch (Exception) { }
        var all = found.Split(':').Concat(mine.Split(':')).Concat(["/opt/homebrew/bin", "/opt/homebrew/sbin", "/usr/local/bin", "/usr/bin", "/bin", "/usr/sbin", "/sbin"]);
        return string.Join(':', all.Where(f => f.Length > 0).Distinct());
    }

    // Looked up once in the background when the app starts: a heavy .zshrc can take a second.
    public static void Warm() => Task.Run(() => _ = Path);

    // ---------------------------------------------------------------- programs that end with their command, and with the app

    static string FencePath => Bundle.Length > 0 ? System.IO.Path.Combine(Bundle, "Contents", "MacOS", "fence") : System.IO.Path.Combine(AppContext.BaseDirectory, "fence");

    // Starts it through our small helper "fence": the program and everything it starts form one group, which is ended
    // together, also when this app crashes.
    internal static ProcessStartInfo Fence(ProcessStartInfo psi)
    {
        if (!Is || !File.Exists(FencePath))
            return psi;
        var args = psi.ArgumentList.ToList();
        psi.ArgumentList.Clear();
        psi.ArgumentList.Add(Environment.ProcessId.ToString());
        psi.ArgumentList.Add("first");
        psi.ArgumentList.Add(psi.FileName);
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        psi.FileName = FencePath;
        return psi;
    }

    internal static HashSet<int> Group(int group)
    {
        var ids = new HashSet<int>();
        if (!Is || group <= 0)
            return ids;
        var room = new int[2048];
        var got = proc_listpids(2, (uint)group, room, room.Length * sizeof(int));      // 2 = the processes of one group
        for (var i = 0; i < got / sizeof(int); i++)
            if (room[i] > 0)
                ids.Add(room[i]);
        return ids;
    }

    internal static void EndGroup(int group)
    {
        if (!Is || group <= 1 || group == Environment.ProcessId)
            return;
        // Only ever a group our helper made: its number is the number of the helper itself.
        kill(-group, 9);
        kill(group, 9);     // in case it had not made its group yet
    }

    // Keeps running as long as anything the program started is alive, instead of ending it all with the first one.
    internal static void FenceUntilAllEnd(ProcessStartInfo psi)
    {
        if (psi.FileName == FencePath && psi.ArgumentList.Count > 1)
            psi.ArgumentList[1] = "all";
    }

    [DllImport("libc")] static extern int kill(int pid, int signal);
    [DllImport("libproc")] static extern int proc_listpids(uint type, uint info, [Out] int[] pids, int size);

    // Opens a web address, a file or a folder with whatever the user has for it.
    public static void Open(string what)
    {
        if (!Is)
        {
            Process.Start(new ProcessStartInfo(what) { UseShellExecute = true });
            return;
        }
        Run("/usr/bin/open", what);
    }

    public static void ShowInFinder(string file)
    {
        if (Is)
            Run("/usr/bin/open", "-R", file);
        else
            Process.Start("explorer.exe", "/select,\"" + file + "\"");
    }

    static void Run(string exe, params string[] args)
    {
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        Process.Start(psi)?.Dispose();
    }
}

// One command and everything it started.
internal sealed class ProcessJob : IDisposable
{
    readonly int _group;
    bool _ended;

    ProcessJob(int group) => _group = group;

    // Only commands started through Mac.Fence are a group of their own.
    public static ProcessJob Around(Process process) =>
        new(process.StartInfo.FileName.EndsWith("/fence", StringComparison.Ordinal) ? process.Id : 0);

    public HashSet<int> Pids() => _ended ? [] : Mac.Group(_group);

    // Ends what is still alive and says how many that were.
    public int EndAll()
    {
        if (_ended || _group == 0)
            return 0;
        var left = Pids();
        left.Remove(_group);
        _ended = true;
        if (left.Count > 0)
            Mac.EndGroup(_group);
        return left.Count;
    }

    public void Dispose() => EndAllNow();

    void EndAllNow()
    {
        if (_ended || _group == 0)
            return;
        var alive = Pids().Count > 0;
        _ended = true;
        if (alive)
            Mac.EndGroup(_group);
    }
}
