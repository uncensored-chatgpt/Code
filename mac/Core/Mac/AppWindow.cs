using System.Diagnostics;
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
        if (!Mac.Is)
            return new Result([], "", "pictures of program windows only work on a Mac.", false);
        if (!Native.MayLook(ask: false) && !Native.MayLook(ask: true))
            return new Result([], "", "this Mac does not let NoFilterGPT Code take pictures of windows yet, so the program was not started. Tell the user: "
                + "System Settings > Privacy & Security > Screen & System Audio Recording, switch on NoFilterGPT Code, then open the app again. Until then, check the program another way.", false);

        start.Environment["PYTHONUNBUFFERED"] = "1";      // what it prints counts, also when it is stopped in the middle
        Mac.FenceUntilAllEnd(start);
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

        var typing = Native.Front();
        proc.Start();
        using var job = ProcessJob.Around(proc);     // ends everything it started, whatever happens here
        proc.StandardInput.Close();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();

        var clock = Stopwatch.StartNew();
        List<Native.Window> windows;
        while ((windows = Native.Windows(job.Pids())).Count == 0)
        {
            cancel.ThrowIfCancellationRequested();
            if (proc.HasExited)
            {
                try { await proc.WaitForExitAsync(cancel).WaitAsync(TimeSpan.FromSeconds(1), cancel).ConfigureAwait(false); }     // its last lines
                catch (TimeoutException) { }
                return new Result([], Printed(), "the program ended without showing a window" + (proc.ExitCode != 0 ? " (exit code " + proc.ExitCode + ")" : "") + ".", false);
            }
            if (clock.Elapsed.TotalSeconds > timeoutSeconds)
                return new Result([], Printed(), "no window appeared within " + timeoutSeconds + " seconds, so it was stopped.", false);
            await Task.Delay(60, cancel).ConfigureAwait(false);
        }
        // Whoever had the keyboard gets it back: the new window must not take it from what the user is typing in.
        for (var shown = Stopwatch.StartNew(); shown.Elapsed.TotalSeconds < settleSeconds;)
        {
            if (typing > 0 && job.Pids().Contains(Native.Front()))
                Native.GiveFront(typing);
            await Task.Delay(50, cancel).ConfigureAwait(false);
        }

        windows = Native.Windows(job.Pids());      // a start-up screen may have made way for the real window
        if (windows.Count == 0)
            return new Result([], Printed(), "the window closed again by itself within " + settleSeconds.ToString("0.#") + " seconds.", false);
        var pictures = new List<Picture>();
        foreach (var w in windows.Take(MostWindows))
            if (await Capture(w, cancel).ConfigureAwait(false) is { } picture)
                pictures.Add(picture);
        return new Result(pictures, Printed(), pictures.Count == 0 ? "its window could not be photographed." : "", false);
    }

    static async Task<Picture?> Capture(Native.Window window, CancellationToken cancel)
    {
        var file = Path.Combine(Path.GetTempPath(), "nfg-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            var psi = new ProcessStartInfo("/usr/sbin/screencapture") { UseShellExecute = false };
            foreach (var a in new[] { "-x", "-o", "-l" + window.Id, file })     // no sound, no shadow, this window only
                psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            try { await p.WaitForExitAsync(cancel).WaitAsync(TimeSpan.FromSeconds(8), cancel).ConfigureAwait(false); }
            catch (TimeoutException) { p.Kill(); return null; }
            if (!File.Exists(file) || Native.OneColour(file, window.Width, out var width, out var height) is not { } plain)
                return null;
            return new Picture(window.Name, await File.ReadAllBytesAsync(file, cancel).ConfigureAwait(false), width, height, plain);
        }
        finally { try { File.Delete(file); } catch (Exception) { } }
    }
}
