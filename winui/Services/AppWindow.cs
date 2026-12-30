using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace NoFilterGPT.Code.Services;

// Starts a desktop program the agent built, takes a picture of its window, and closes it again.
// Only windows of processes this command started are ever looked at: never the user's screen or another program.
public static class AppWindow
{
    public sealed record Picture(string Title, byte[] Png, int Width, int Height, bool OneColour);
    public sealed record Result(List<Picture> Pictures, string Output, string Problem, bool Hung);

    const int MostWindows = 3;

    public static async Task<Result> Look(ProcessStartInfo start, double settleSeconds, int timeoutSeconds, Action<string> onLine, CancellationToken cancel)
    {
        start.Environment["PYTHONUNBUFFERED"] = "1";      // what it prints counts, also when it is stopped in the middle
        start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        using var proc = new Process { StartInfo = start };
        var output = new StringBuilder();
        void OnLine(string? line)
        {
            if (line == null)
                return;
            lock (output)
            {
                if (output.Length > 60000)
                    return;
                output.Append(line).Append('\n');
            }
            onLine(line);
        }
        string Printed() { lock (output) return output.ToString(); }
        proc.OutputDataReceived += (_, e) => OnLine(e.Data);
        proc.ErrorDataReceived += (_, e) => OnLine(e.Data);

        // The new window must not take the keyboard from whatever the user is typing in. Windows does not always honour
        // the lock, so whoever had the keyboard also gets it back at once (GiveBack).
        var typing = GetForegroundWindow();
        LockSetForegroundWindow(1);
        try
        {
            proc.Start();
            using var job = LocalAgent.ProcessJob.Around(proc);     // ends everything it started, whatever happens here
            proc.StandardInput.Close();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            var clock = Stopwatch.StartNew();
            TimeSpan? ended = null;
            List<IntPtr> windows;
            while ((windows = Windows(job.Pids())).Count == 0)
            {
                cancel.ThrowIfCancellationRequested();
                // The shell can end while the program it started lives on. Build helpers can outlive both, so that wait has an end too.
                if (proc.HasExited)
                {
                    ended ??= clock.Elapsed;
                    if (job.Pids().Count == 0 || clock.Elapsed - ended > TimeSpan.FromSeconds(15))
                    {
                        try { await proc.WaitForExitAsync(cancel).WaitAsync(TimeSpan.FromSeconds(1), cancel).ConfigureAwait(false); }     // its last lines
                        catch (TimeoutException) { }
                        return new Result([], Printed(), "the program ended without showing a window" + (proc.ExitCode != 0 ? " (exit code " + proc.ExitCode + ")" : "") + ".", false);
                    }
                }
                if (clock.Elapsed.TotalSeconds > timeoutSeconds)
                    return new Result([], Printed(), "no window appeared within " + timeoutSeconds + " seconds, so it was stopped.", false);
                await Task.Delay(40, cancel).ConfigureAwait(false);
            }
            foreach (var w in windows)
                SetWindowPos(w, 1, 0, 0, 0, 0, 0x4013);     // behind the others; not moved, sized or activated, and without waiting for it
            var folded = new HashSet<IntPtr>();
            for (var shown = Stopwatch.StartNew(); shown.Elapsed.TotalSeconds < settleSeconds;)
            {
                await GiveBack(typing, job.Pids(), folded, cancel).ConfigureAwait(false);
                await Task.Delay(30, cancel).ConfigureAwait(false);
            }

            windows = Windows(job.Pids());      // a start-up screen may have made way for the real window
            if (windows.Count == 0)
                return new Result([], Printed(), "the window closed again by itself within " + settleSeconds.ToString("0.#") + " seconds.", false);
            var pictures = new List<Picture>();
            var hung = false;
            foreach (var w in windows.Take(MostWindows))
            {
                // A program that is stuck can hold this up for ever. It ends with the job, and the thread with it.
                var shot = Task.Run(() => Capture(w), cancel);
                if (await Task.WhenAny(shot, Task.Delay(5000, cancel)).ConfigureAwait(false) != shot)
                {
                    cancel.ThrowIfCancellationRequested();
                    hung = true;
                    continue;
                }
                if (await shot.ConfigureAwait(false) is { } picture)
                    pictures.Add(picture);
                hung |= IsHungAppWindow(w);
            }
            return new Result(pictures, Printed(), pictures.Count == 0 && !hung ? "its window could not be photographed." : "", hung);
        }
        finally { LockSetForegroundWindow(2); }
    }

    static async Task GiveBack(IntPtr typing, HashSet<int> pids, HashSet<IntPtr> folded, CancellationToken cancel)
    {
        bool Ours(IntPtr w)
        {
            GetWindowThreadProcessId(w, out var pid);
            return pids.Contains((int)pid);
        }
        var front = GetForegroundWindow();
        if (typing == IntPtr.Zero || front == typing || front == IntPtr.Zero || !Ours(front))       // never when the user went to some other window
            return;
        SetForegroundWindow(typing);
        if (GetForegroundWindow() != front || !folded.Add(front))
            return;
        // Windows refused. Folding the window away makes it go back to the one before; then it is shown again without the keyboard.
        ShowWindowAsync(front, 6);
        for (var n = 0; n < 25 && !IsIconic(front); n++)
            await Task.Delay(20, cancel).ConfigureAwait(false);
        ShowWindowAsync(front, 4);
        for (var n = 0; n < 25 && IsIconic(front); n++)
            await Task.Delay(20, cancel).ConfigureAwait(false);
        SetWindowPos(front, 1, 0, 0, 0, 0, 0x4013);
    }

    // Visible windows of these processes, the biggest first. Consoles are text, and that is returned as text.
    static List<IntPtr> Windows(HashSet<int> pids)
    {
        var found = new List<(IntPtr Window, long Area)>();
        if (pids.Count == 0)
            return [];
        EnumWindows((w, _) =>
        {
            GetWindowThreadProcessId(w, out var pid);
            if (!pids.Contains((int)pid) || !IsWindowVisible(w))
                return true;
            var name = new StringBuilder(80);
            GetClassName(w, name, name.Capacity);
            if (name.ToString() is "ConsoleWindowClass" or "PseudoConsoleWindow" or "IME" or "MSCTFIME UI")
                return true;
            if (DwmGetWindowAttribute(w, 14, out int cloaked, 4) == 0 && cloaked != 0)
                return true;
            if (IsIconic(w))
                ShowWindowAsync(w, 4);      // opened minimised: show it without activating it
            GetWindowRect(w, out var r);
            if (r.R - r.L >= 40 && r.B - r.T >= 30)
                found.Add((w, (long)(r.R - r.L) * (r.B - r.T)));
            return true;
        }, IntPtr.Zero);
        return found.OrderByDescending(f => f.Area).Select(f => f.Window).ToList();
    }

    static Picture? Capture(IntPtr window)
    {
        // Programs that know nothing of screen scaling draw small and Windows enlarges them. They are pictured at the size
        // they draw; at the size on the screen, the rest of the picture would be black.
        var mine = SetThreadDpiAwarenessContext(-4);
        try
        {
            GetWindowRect(window, out var screen);
            SetThreadDpiAwarenessContext(GetWindowDpiAwarenessContext(window));
            GetWindowRect(window, out var own);
            return Capture(window, screen, own);
        }
        finally { SetThreadDpiAwarenessContext(mine); }
    }

    static Picture? Capture(IntPtr window, Rect screen, Rect all)
    {
        int w = all.R - all.L, h = all.B - all.T;
        if (w <= 0 || h <= 0 || (long)w * h > 60_000_000)
            return null;
        var info = new BitmapInfo { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
        var dc = CreateCompatibleDC(IntPtr.Zero);
        var bitmap = CreateDIBSection(dc, ref info, 0, out var bits, IntPtr.Zero, 0);
        if (bitmap == IntPtr.Zero)
        {
            DeleteDC(dc);
            return null;
        }
        var before = SelectObject(dc, bitmap);
        try
        {
            if (!PrintWindow(window, dc, 2))        // 2: also what the graphics card draws
                return null;
            GdiFlush();
            var pixels = new byte[w * h * 4];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            // Windows 10 and 11 count an invisible resize border as part of the window.
            int left = 0, top = 0, cw = w, ch = h;
            if (DwmGetWindowAttribute(window, 9, out Rect seen, 16) == 0 && seen.L >= screen.L && seen.T >= screen.T && seen.R <= screen.R && seen.B <= screen.B && seen.R > seen.L && seen.B > seen.T)
            {
                var scale = (double)w / (screen.R - screen.L);      // the visible part comes in screen pixels
                left = (int)Math.Ceiling((seen.L - screen.L) * scale);
                top = (int)Math.Ceiling((seen.T - screen.T) * scale);
                cw = Math.Clamp((int)((seen.R - screen.L) * scale) - left, 1, w - left);
                ch = Math.Clamp((int)((seen.B - screen.T) * scale) - top, 1, h - top);
            }
            var title = new StringBuilder(200);
            InternalGetWindowText(window, title, title.Capacity);       // never waits for the program
            var png = Png(pixels, w, left, top, cw, ch, out var oneColour);
            return new Picture(title.ToString(), png, cw, ch, oneColour);
        }
        finally
        {
            SelectObject(dc, before);
            DeleteObject(bitmap);
            DeleteDC(dc);
        }
    }

    static byte[] Png(byte[] bgra, int stride, int left, int top, int w, int h, out bool oneColour)
    {
        var rows = new byte[h * (w * 3 + 1)];
        var at = 0;
        oneColour = true;
        for (var y = 0; y < h; y++)
        {
            at++;       // filter: none
            var from = ((top + y) * stride + left) * 4;
            for (var x = 0; x < w; x++, from += 4)
            {
                rows[at++] = bgra[from + 2];
                rows[at++] = bgra[from + 1];
                rows[at++] = bgra[from];
                oneColour &= rows[at - 3] == rows[1] && rows[at - 2] == rows[2] && rows[at - 1] == rows[3];
            }
        }
        using var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.Fastest, leaveOpen: true))
            z.Write(rows);
        using var file = new MemoryStream();
        file.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        Chunk(file, "IHDR", [.. Big(w), .. Big(h), 8, 2, 0, 0, 0]);
        Chunk(file, "IDAT", packed.ToArray());
        Chunk(file, "IEND", []);
        return file.ToArray();
    }

    static byte[] Big(int n) => [(byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n];

    static void Chunk(Stream to, string kind, byte[] data)
    {
        byte[] body = [.. Encoding.ASCII.GetBytes(kind), .. data];
        var crc = 0xFFFFFFFFu;
        foreach (var b in body)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }
        to.Write(Big(data.Length));
        to.Write(body);
        to.Write(Big((int)~crc));
    }

    [StructLayout(LayoutKind.Sequential)] struct Rect { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfo { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, XPels, YPels, Used, Important, Colours; }
    delegate bool EnumProc(IntPtr window, IntPtr data);

    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc each, IntPtr data);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window, int how);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern IntPtr GetWindowDpiAwarenessContext(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool LockSetForegroundWindow(uint how);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int InternalGetWindowText(IntPtr window, StringBuilder text, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, int what, out Rect value, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, int what, out int value, int size);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr thing);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr thing);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
}
