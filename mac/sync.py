"""Takes the engine of the Windows app (winui/Services and winui/Models) and writes the Mac version to Core/Generated.

The Windows files are never changed. Every edit below must find its text exactly as often as expected; when the Windows
app changes one of those places, this stops with the name of the place, so nothing is lost without anyone noticing.
Run it before every Mac build:  python sync.py
"""
import os
import re, shutil, sys
from pathlib import Path

import sync_screens

here = Path(__file__).resolve().parent
# WINUI = another copy of the Windows sources, for when the real ones are being worked on.
win = Path(os.environ.get("WINUI") or here.parent / "winui")
out = here / "Core" / "Generated"

# These have a version of their own in Core/Mac.
OWN = {"Notify.cs", "MicRecorder.cs", "AppWindow.cs", "ClipText.cs", "OneCopy.cs", "PageCalls.cs", "CommandFix.cs"}

# Words the user reads, in every file.
WORDS = [("this PC", "this Mac"), ("This PC", "This Mac"), ("your PC", "your Mac"), ("own PC", "own Mac"),
         ("Recycle Bin", "Trash"), ("'Segoe UI',sans-serif", "-apple-system,sans-serif"),
         ("(Windows NT 10.0; Win64; x64)", "(Macintosh; Intel Mac OS X 10_15_7)")]


def cut(text, start, end, new, name):
    """Replaces everything from start up to (not including) end."""
    if text.count(start) != 1:
        sys.exit(f"sync: {name}: expected one {start!r}, found {text.count(start)}")
    i = text.index(start)
    j = len(text) if end is None else text.find(end, i + len(start))
    if j < 0:
        sys.exit(f"sync: {name}: no {end!r} after {start!r}")
    return text[:i] + new + text[j:]


def swap(text, old, new, name, times=1):
    if text.count(old) != times:
        sys.exit(f"sync: {name}: expected {times} x {old!r}, found {text.count(old)}")
    return text.replace(old, new)


def agent(t, n):
    t = swap(t, "in the user's project folder on Windows.", "in the user's project folder on a Mac.", n)
    t = cut(t, "- run_command runs in Windows PowerShell", "\n",
            "- run_command runs in zsh inside the project folder. This is a Mac: use the macOS (BSD) versions of sed, grep and date, and python3 instead of python. "
            "Scripts longer than a line go into a file with write_file; then run that file.", n)
    t = swap(t, "(tkinter, PyQt, pygame, WinForms, WPF, Electron)", "(tkinter, PyQt, pygame, SwiftUI, AppKit, Electron)", n, 2)
    t = swap(t, '{"command": "PowerShell command"}', '{"command": "zsh command"}', n)
    t = swap(t, "Run a command in Windows PowerShell inside", "Run a command in zsh on a Mac inside", n)
    t = swap(t, "The PowerShell command that starts the program, e.g. python app.py or dotnet run", "The zsh command that starts the program, e.g. python3 app.py or swift run", n)
    t = swap(t, 'screenshot_app {"command": "python app.py"}', 'screenshot_app {"command": "python3 app.py"}', n)
    t = swap(t, r"|^\s*(start|explorer)\s+\S+\.html", r"|^\s*open\s+(-\w+\s+\S+\s+)*\S+\.html", n)
    t = cut(t, "    internal static ProcessStartInfo Shell(string workspace, string command)", "    static ProcessStartInfo Hidden(",
            "    internal static ProcessStartInfo Shell(string workspace, string command) => Hidden(\"/bin/zsh\", workspace, [\"-c\", command]);\n\n", n)
    t = swap(t, "        var psi = new ProcessStartInfo(exe)\n        {\n            WorkingDirectory = folder,", "        var psi = new ProcessStartInfo(exe)\n        {\n            WorkingDirectory = folder,", n)
    t = swap(t, "            psi.Environment[\"NOFILTERGPT_PROXY\"] = scriptProxy;\n        return psi;",
             "            psi.Environment[\"NOFILTERGPT_PROXY\"] = scriptProxy;\n        psi.Environment[\"PATH\"] = Mac.Path;\n        return Mac.Fence(psi);", n)
    t = cut(t, "    // A Windows job object wrapped around", "    // Errors are at the end of long output, so keep the tail.", "", n)
    # The helper already ended and reported what the command left running.
    return swap(t, "ProcessJob.Around(proc)", "Services.ProcessJob.Around(proc)", n)


def account(t, n):
    return cut(t, "    // Windows encrypts the file for this Windows user on this PC.", None,
               "    static byte[] Protect(byte[] data, bool lockIt) => Keychain.Protect(data, lockIt);\n}\n", n)


def settings(t, n):
    # Documents is guarded: macOS would ask for permission before the user has seen anything of the app.
    t = swap(t, "Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)", "Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)", n)
    return t


def engine(t, n):
    t = swap(t, 'Path.Combine(AppContext.BaseDirectory, "engine", "llama-server.exe")', 'Path.Combine(Mac.Resources, "engine", "llama-server")', n)
    t = swap(t, '"llama.dll"', '"libllama.dylib"', n)
    t = swap(t, "            var p = new Process { StartInfo = psi };", "            var p = new Process { StartInfo = Mac.Fence(psi) };", n)
    t = swap(t, "            EndWithApp(p);\n", "", n)
    t = swap(t, "                p.Kill(entireProcessTree: true);\n                p.WaitForExit(3000);", "                Mac.EndGroup(p.Id);\n                p.WaitForExit(3000);", n)
    t = swap(t, "    static IntPtr _job;\n", "", n)
    t = swap(t, "(ex.HResult & 0xFFFF) is 112 or 39", "(ex.HResult & 0xFFFF) is 28 or 69", n)      # ENOSPC, EDQUOT
    t = swap(t, "on the graphics card and only", "of memory and only", n)
    return cut(t, "    // ---------------------------------------------------------------- the engine never outlives the app", None, "}\n", n)


def face(t, n):
    # Vram becomes the part of the Mac's shared memory that its graphics may use; see Core/Mac/Hardware.cs.
    return cut(t, "// What this PC can run.", "public sealed class HfFile", "", n)


def updater(t, n):
    t = swap(t, 'File.Exists(Path.Combine(AppContext.BaseDirectory, "installed.json"))', "MacUpdate.CanUpdate", n)
    t = swap(t, "AppContext.BaseDirectory", "Mac.Resources", n, 3)
    t = swap(t, '"NoFilterGPT-Code-Setup-" + latest.ToString(3) + ".exe"', '"NoFilterGPT-Code-" + latest.ToString(3) + "-mac.zip"', n)
    return cut(t, "            var psi = new ProcessStartInfo(_readySetup)", "            _readySetup = null;", "            MacUpdate.Install(_readySetup, relaunch);\n", n)


def trash(t, n):
    t = swap(t, "using Microsoft.Win32;\n", "", n)
    t = swap(t, "there.Count == 0 || bytes <= BinRoom(there[0])", "true", n)
    return cut(t, "    // How many bytes the Trash of that drive takes." if "the Trash of that drive" in t else "    // How many bytes the Recycle Bin of that drive takes.", None,
               "    // The window is not needed on a Mac. Throws with a readable reason.\n"
               "    public static void Recycle(IEnumerable<string> files, IntPtr window)\n    {\n"
               "        foreach (var file in files.Where(File.Exists))\n"
               "            if (!Native.Trash(file))\n"
               "                throw new IOException(\"This Mac could not move it to the Trash. A program may still be using it. Close Ollama or other AI programs and try again.\");\n"
               "    }\n}\n", n)


def tools(t, n):
    for line in ("using System.Runtime.InteropServices.WindowsRuntime;", "using Windows.Graphics.Imaging;", "using Windows.Storage.Streams;"):
        t = swap(t, line + "\n", "", n)
    # The Downloads folder: on a Mac it is always in the home folder, no Windows call needed.
    t = cut(t, '    [System.Runtime.InteropServices.DllImport("shell32.dll"', "    // A free name in that folder:",
            '    static string Downloads() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");\n\n', n)
    end = "    // Copies a finished video to a file." if "    // Copies a finished video to a file." in t else "    // Where results are kept without asking"
    return cut(t, "        using var input = new InMemoryRandomAccessStream();", end, """        var made = await Task.Run(() => Mac.ToolPicture?.Invoke(bytes, maxSide, redraw, MaxBytes)).ConfigureAwait(false) ?? throw new Refused("This file is not a picture that can be used.");
        return made.Bytes.Length <= MaxBytes ? new Picture(made.Mime, made.Bytes) : throw new Refused("That picture is too large. Please use a smaller one.");
    }

""", n)


def runner(t, n):
    # Tools with a page of their own need a locked-in browser (WebView2's own files, no internet, a message bridge) that
    # the Mac does not have yet. Programs and web services work.
    t = swap(t, "using Microsoft.UI.Dispatching;\nusing Microsoft.Web.WebView2.Core;\n", "", n)
    t = cut(t, "    public static DispatcherQueue? Ui { get; set; }", "\n", "    // Set by the window: puts work on the screen's thread, and says whether this is that thread.\n"
            "    public static Func<Action, bool>? Post { get; set; }\n    public static Func<bool>? OnUiThread { get; set; }", n)
    t = swap(t, "        if (Ui == null || Ui.HasThreadAccess)\n", "        if (Post == null || OnUiThread?.Invoke() != false)\n", n)
    t = swap(t, "        if (!Ui.TryEnqueue(async () =>\n", "        if (!Post(async () =>\n", n)
    t = cut(t, "    // ------------------------------------------------------------------ a page", "    // ------------------------------------------------------------------ a program",
            "    // ------------------------------------------------------------------ a page\n\n"
            "    public const string NotYet = \"Tools that run inside the app are coming to the Mac soon.\";\n\n"
            "    static Task<MiniTools.Result> Page(MyTools.Tool tool, string text, MiniTools.Picture? picture, CancellationToken cancel) =>\n"
            "        Task.FromException<MiniTools.Result>(new MiniTools.Refused(NotYet));\n\n", n)
    t = swap(t, '        var psi = new ProcessStartInfo("cmd.exe")\n        {\n            Arguments = "/d /s /c \\"" + tool.Start + "\\"", ',
             '        var psi = new ProcessStartInfo("/bin/zsh")\n        {\n            ArgumentList = { "-c", tool.Start }, ', n)
    return swap(t, "LocalAgent.ProcessJob", "ProcessJob", n, 3)


def start_over(t, n):
    # The crash log lives in the app, not in Core.
    t = swap(t, 'App.LogCrash("StartOver", ex)', 'ProblemLog.Write("start-over", "", "", ex.ToString())', n, 2)
    # macOS brings an open app forward instead of starting it again: a small script waits until this copy is gone, then opens it.
    return cut(t, "        var next = new ProcessStartInfo(Environment.ProcessPath!)", "    }\n\n    // The copy that asked",
               "        if (Mac.Bundle.Length == 0)\n            return;\n"
               "        var next = new ProcessStartInfo(\"/bin/zsh\") { UseShellExecute = false, WorkingDirectory = \"/\" };\n"
               "        foreach (var a in new[] { \"-f\", \"-c\", \"for i in {1..150}; do kill -0 $2 2>/dev/null || break; sleep 0.1; done; open \\\"$1\\\"\", \"start-over\", Mac.Bundle, Environment.ProcessId.ToString() })\n"
               "            next.ArgumentList.Add(a);\n"
               "        Process.Start(next)?.Dispose();\n", n)


EDITS = {"StartOver.cs": start_over, "ToolRunner.cs": runner,"MiniTools.cs": tools,"ModelTrash.cs": trash, "LocalAgent.cs": agent, "Account.cs": account, "UiSettings.cs": settings, "LocalEngine.cs": engine, "HuggingFace.cs": face, "Updater.cs": updater,
         "AppConfig.cs": lambda t, n: swap(t, "AppContext.BaseDirectory", "Mac.Resources", n, 2)}

if out.exists():
    shutil.rmtree(out)
done = set()
for folder in ("Models", "Services"):
    (out / folder).mkdir(parents=True)
    for file in sorted((win / folder).glob("*.cs")):
        if file.name in OWN:
            continue
        text = file.read_text(encoding="utf-8-sig").replace("\r\n", "\n")
        if file.name in EDITS:
            text = EDITS[file.name](text, file.name)
            done.add(file.name)
        for old, new in WORDS:
            text = text.replace(old, new)
        for left in re.findall(r"DllImport\(\"[^\"]+\.dll\"|Microsoft\.Win32|Windows PowerShell inside", text):
            sys.exit(f"sync: {file.name}: still has {left!r}; it needs a Mac version")
        (out / folder / file.name).write_text("// Made by sync.py from winui/" + folder + "/" + file.name + ". Change that file, not this one.\n" + text, encoding="utf-8", newline="\n")
if set(EDITS) - done:
    sys.exit("sync: missing in winui: " + ", ".join(sorted(set(EDITS) - done)))
version = re.search(r"<Version>([\d.]+)</Version>", (win / "NoFilterGPT.Code.csproj").read_text(encoding="utf-8")).group(1)
(out / "version.props").write_text(f"<Project><PropertyGroup><Version>{version}</Version></PropertyGroup></Project>\n", encoding="utf-8")
print(sync_screens.build(here, win, cut, swap, WORDS), "screen files;", end=" ")
print("synced from the Windows app, version", version)
