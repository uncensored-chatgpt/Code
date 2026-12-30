using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace NoFilterGPT.Code.Services;

// Makes sure that starting the app always ends with its window in front of you:
//   already open      -> the open window comes to the front, no second copy starts
//   being updated     -> the setup opens the app as soon as it is done
//   otherwise         -> a normal start
public static class OneCopy
{
    // Held by the setup while it replaces the app.
    const string SetupMutex = @"Local\NoFilterGPT-Code-Setup";
    public static string OpenAfterUpdateFile => Path.Combine(UiSettings.DirectoryPath, "open-after-update");

    static Mutex? _mine;
    static EventWaitHandle? _show, _shown;

    // False = this start is done, the caller should exit.
    public static bool Begin()
    {
        try
        {
            if (BeingUpdated())
                return false;
            // Copies with another data folder (tests) are separate.
            var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(UiSettings.DirectoryPath.ToLowerInvariant())))[..16];
            _show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\NoFilterGPT-Code-Show-" + id);
            _shown = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\NoFilterGPT-Code-Shown-" + id);
            _mine = new Mutex(true, @"Local\NoFilterGPT-Code-" + id, out var first);
            if (first)
                return true;
            _shown.Reset();
            AllowSetForegroundWindow(-1);       // this copy was just clicked, so it may hand the front to the other one
            _show.Set();
            // The open copy answers when its window is up. No answer means it hangs or is just closing: start normally then.
            // It may have been closing to install an update, so look again.
            return !_shown.WaitOne(TimeSpan.FromSeconds(4)) && !BeingUpdated();
        }
        catch (Exception)
        {
            return true;
        }
    }

    static bool BeingUpdated()
    {
        if (!Updater.Installed || !Mutex.TryOpenExisting(SetupMutex, out var setup))
            return false;
        setup.Dispose();
        Directory.CreateDirectory(UiSettings.DirectoryPath);
        File.WriteAllText(OpenAfterUpdateFile, "");
        return true;
    }

    // Copies started by automatic tests stay out of the way: not in front and not in the taskbar.
    public static bool TestCopy { get; } = Environment.GetEnvironmentVariable("NOFILTERGPT_DATA") is { Length: > 0 }
        && Environment.GetEnvironmentVariable("NOFILTERGPT_FRONT") != "1";

    // Brings the window forward whenever somebody starts the app again.
    public static void Listen(Func<Task<bool>> bringForward)
    {
        if (_show == null)
            return;
        new Thread(() =>
        {
            while (true)
            {
                _show.WaitOne();
                try
                {
                    if (bringForward().GetAwaiter().GetResult())
                        _shown?.Set();
                }
                catch (Exception) { }
            }
        }) { IsBackground = true, Name = "show window" }.Start();
    }

    // Puts the window on screen above the others. Windows may ignore one request (it guards which program may come to the
    // front), so this checks what is really visible and tries again, for two seconds at most.
    public static async Task Raise(IntPtr window)
    {
        for (var attempt = 0; attempt < 12; attempt++)
        {
            if (IsIconic(window))
                ShowWindow(window, 9);      // restore
            else if (!IsWindowVisible(window))
                ShowWindow(window, 5);      // show
            // Sharing the input state with the program in front is what allows taking over from it.
            var front = GetWindowThreadProcessId(GetForegroundWindow(), out _);
            var own = GetCurrentThreadId();
            var joined = front != 0 && front != own && AttachThreadInput(own, front, true);
            // "Always on top" and back puts it above the others even when it may not take the keyboard.
            SetWindowPos(window, -1, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0040);
            SetWindowPos(window, -2, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0040);
            BringWindowToTop(window);
            SetForegroundWindow(window);
            if (joined)
                AttachThreadInput(own, front, false);
            await Task.Delay(160);
            // Twice in a row, because a window that is just going away can still push itself in between.
            if (OnTop(window))
            {
                await Task.Delay(160);
                if (OnTop(window))
                    return;
            }
        }
    }

    // Really to be seen: not minimized, and the middle of its area belongs to it.
    static bool OnTop(IntPtr window)
    {
        if (IsIconic(window) || !IsWindowVisible(window) || !GetWindowRect(window, out var r))
            return false;
        var at = new Point { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 };
        return GetForegroundWindow() == window || GetAncestor(WindowFromPoint(at), 2) == window;
    }

    struct Rect { public int Left, Top, Right, Bottom; }
    struct Point { public int X, Y; }
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point at);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, uint which);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from, uint to, bool join);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int how);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, nint after, int x, int y, int w, int h, uint flags);
}
