// Regression tests for the agent loop. Each scenario gives a real model a small task in an empty
// folder and then checks the files it left behind. Run with scripts\run-tests.ps1.
//
//   run-tests.ps1                 all scenarios, on the model selected in the app
//   run-tests.ps1 "" all          all scenarios, on both of our models
//   run-tests.ps1 edit            only scenarios whose name contains "edit"
//   run-tests.ps1 "" cdn-gemma4-uncensored     all scenarios, one endpoint
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using NoFilterGPT.Code.Models;
using NoFilterGPT.Code.Services;

var root = FindRoot();
var config = Path.Combine(root, "config.json");
var filter = args.Length > 0 ? args[0] : "";
// By default only the model currently selected in the app is tested: running two models at once makes the
// server swap them in and out, which slows the tests and whatever chat is open. Pass "all" for both.
string[] both = ["cdn-qwen4-abliterated", "cdn-gemma4-uncensored"];
var endpoints = args.Length > 1 ? (args[1] == "all" ? both : args[1..]) : [SelectedEndpoint() ?? both[0]];
var work = Path.Combine(Path.GetTempPath(), "nofiltergpt-tests", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
Directory.CreateDirectory(work);
// Test chats and logs go to their own folder, never into the user's chat list.
Environment.SetEnvironmentVariable("NOFILTERGPT_DATA", Path.Combine(work, "_data"));
// NOFILTERGPT_TEST_ACCOUNT = a signed-in copy's account.dat: then NoFilterGPT's models are reached the way the app reaches them.
if (Environment.GetEnvironmentVariable("NOFILTERGPT_TEST_ACCOUNT") is { Length: > 0 } account)
{
    Directory.CreateDirectory(Path.Combine(work, "_data"));
    File.Copy(account, Path.Combine(work, "_data", "account.dat"));
}
LocalAgent.AllowProxy = true;

// run-tests.ps1 rewind : "edit and resend" file rollback across two runs (no model involved).
if (filter == "rewind")
{
    var ws = Path.Combine(work, "rewind");
    Directory.CreateDirectory(ws);
    string A = Path.Combine(ws, "a.txt"), B = Path.Combine(ws, "b.txt"), K = Path.Combine(ws, "keep.txt");
    File.WriteAllText(K, "before");
    var run1 = Checkpoint.Begin("local-rewind", ws, "first");
    run1.Track(A); File.WriteAllText(A, "one");
    run1.Track(K); File.WriteAllText(K, "changed by run 1");
    await Task.Delay(30);
    var run2 = Checkpoint.Begin("local-rewind", ws, "second");
    run2.Track(A); File.WriteAllText(A, "two");
    run2.Track(B); File.WriteAllText(B, "new in run 2");
    var back = Checkpoint.RestoreFrom("local-rewind", run1.Id, keepEdited: false);
    var ok = !File.Exists(A) && !File.Exists(B) && File.ReadAllText(K) == "before";
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  rewinding to before the first run: a.txt gone={!File.Exists(A)}, b.txt gone={!File.Exists(B)}, keep.txt=\"{File.ReadAllText(K)}\" ({back.Count} files put back)");
    return ok ? 0 : 1;
}

// run-tests.ps1 open_count : what the app tells our server about being open (no model involved).
if (filter == "open_count")
    return await OpenCountTests.Run();

// run-tests.ps1 backup : the second address for networks that block the normal one (no model involved).
if (filter is "backup" or "backup_live")
    return await BackupTests.Run(live: filter == "backup_live");

// run-tests.ps1 token_count : how many tokens a chat and a day used (no model involved).
if (filter == "token_count")
    return await TokenCountTests.Run(work);

// run-tests.ps1 read_first : an existing file is read before it is replaced (no model involved).
if (filter == "read_first")
    return await ReadFirstTests.Run(work);

// Which models the app picks for which computer. The kinds of models come from the engine that ships with the app.
if (filter is "best_models" or "best_live")
{
    Environment.SetEnvironmentVariable("NOFILTERGPT_ENGINE", Path.Combine(FindRoot(), "third_party", "engine", "llama-server.exe"));
    return filter == "best_live" ? await BestModelsTests.Live() : BestModelsTests.Run();
}

// run-tests.ps1 window : pictures of desktop programs, good and broken ones (no model involved).
if (filter == "window")
{
    var ws = Path.Combine(work, "window");
    Directory.CreateDirectory(ws);
    void Py(string name, string code) => File.WriteAllText(Path.Combine(ws, name), code);
    Py("good.py", "import tkinter as tk\nprint('hello from app')\nr=tk.Tk(); r.title('Good one'); r.geometry('420x260'); r.configure(bg='#00aa00')\ntk.Label(r,text='READY',font=('Segoe UI',32),bg='#00aa00',fg='white').pack(expand=True)\ntk.Button(r,text='Save').pack(side='bottom',anchor='e',padx=8,pady=8)\nr.mainloop()\n");
    Py("crash.py", "import tkinter as tk\nr=tk.Tk(); r.withdraw()\nprint(undefined_name)\n");
    Py("dialog.py", "import tkinter as tk\nfrom tkinter import messagebox\nr=tk.Tk(); r.title('Main'); r.geometry('600x400'); r.after(200,lambda: messagebox.showerror('Oops','Could not open the file'))\nr.mainloop()\n");
    Py("none.py", "import time\nprint('waiting')\ntime.sleep(60)\n");
    Py("stuck.py", "import tkinter as tk,time\nr=tk.Tk(); r.title('Stuck'); r.geometry('300x200'); r.update(); time.sleep(60)\n");
    Py("blank.py", "import tkinter as tk\nr=tk.Tk(); r.overrideredirect(True); r.geometry('300x200+50+50'); r.configure(bg='white'); r.mainloop()\n");
    Py("short.py", "import tkinter as tk\nr=tk.Tk(); r.title('Short'); r.after(500,r.destroy); r.mainloop(); import time; time.sleep(30)\n");
    const string wpf = "Add-Type -AssemblyName PresentationFramework; $w=[Windows.Window]::new(); $w.Title='Wpf one'; $w.Width=420; $w.Height=260; $w.Background='Orange'; $w.Content='WPF text'; $w.FontSize=40; [void]$w.ShowDialog()";
    const string forms = "Add-Type -AssemblyName System.Windows.Forms; $f=[Windows.Forms.Form]::new(); $f.Text='Forms one'; $f.WindowState='Minimized'; $b=[Windows.Forms.Button]::new(); $b.Text='Press'; $f.Controls.Add($b); [void]$f.ShowDialog()";
    var bad = 0;
    async Task Case(string name, string command, int timeout, Func<AppWindow.Result, bool> right)
    {
        var clock = Stopwatch.StartNew();
        var before = Process.GetProcessesByName("python").Length + Process.GetProcessesByName("pythonw").Length;
        var r = await AppWindow.Look(LocalAgent.Shell(ws, command), 1.5, timeout, _ => { }, CancellationToken.None);
        var n = 0;
        foreach (var p in r.Pictures)
            File.WriteAllBytes(Path.Combine(ws, name + (n++ > 0 ? n.ToString() : "") + ".png"), p.Png);
        for (var i = 0; i < 20 && Process.GetProcessesByName("python").Length + Process.GetProcessesByName("pythonw").Length > before; i++)
            await Task.Delay(100);
        var left = Process.GetProcessesByName("python").Length + Process.GetProcessesByName("pythonw").Length - before;
        var ok = right(r) && left <= 0;
        if (!ok) bad++;
        Console.WriteLine($"  {(ok ? "PASS" : "FAIL")}  {name,-8} {clock.Elapsed.TotalSeconds,5:0.0}s  {string.Join(", ", r.Pictures.Select(p => $"\"{p.Title}\" {p.Width}x{p.Height}{(p.OneColour ? " one colour" : "")}"))} {(r.Hung ? "STUCK " : "")}{r.Problem} | {Trim(r.Output.Replace('\n', ' '), 110)}{(left > 0 ? " | LEFT RUNNING " + left : "")}");
    }
    await Case("good", "python good.py", 30, r => r.Pictures is [{ Title: "Good one", OneColour: false }] && r.Output.Contains("hello from app") && r.Problem == "" && !r.Hung);
    await Case("detached", "Start-Process pythonw good.py", 30, r => r.Pictures is [{ Title: "Good one" }]);
    await Case("wpf", wpf, 30, r => r.Pictures is [{ Title: "Wpf one", OneColour: false }]);
    await Case("forms", forms, 30, r => r.Pictures is [{ Title: "Forms one", OneColour: false }]);
    await Case("dialog", "python dialog.py", 30, r => r.Pictures.Count == 2 && r.Pictures.Any(p => p.Title == "Oops"));
    await Case("blank", "python blank.py", 30, r => r.Pictures is [{ OneColour: true }]);
    await Case("crash", "python crash.py", 30, r => r.Problem.Contains("exit code 1") && r.Output.Contains("undefined_name"));
    await Case("none", "python none.py", 5, r => r.Problem.Contains("no window appeared"));
    await Case("short", "python short.py", 30, r => r.Problem.Contains("closed again by itself"));
    await Case("stuck", "python stuck.py", 30, r => r.Hung || r.Pictures.Count == 1);
    Console.WriteLine(bad == 0 ? "all ok" : bad + " FAILED");
    Console.WriteLine("Pictures: " + ws);
    return bad == 0 ? 0 : 1;
}

// run-tests.ps1 proxies : fill the proxy pool and report how many really work (no model involved).
if (filter == "proxies")
{
    var pool = ProxyPool.Instance;
    var clock = Stopwatch.StartNew();
    var fill = pool.Fill(force: false, CancellationToken.None);
    while (!fill.IsCompleted)
    {
        await Task.Delay(5000);
        var c = pool.Counts();
        Console.WriteLine($"  {clock.Elapsed.TotalSeconds,4:0}s  tested {c.CheckedRun,5}  working {c.Live,3}");
    }
    var live = pool.FreshCount;
    Console.WriteLine($"{(live >= ProxyPool.Target ? "PASS" : "FAIL")}  {live} working proxies (target {ProxyPool.Target}) in {clock.Elapsed.TotalSeconds:0}s. {pool.LastError}");
    // Prove a few of them again with a second request each.
    var again = 0;
    foreach (var item in pool.Rows(10))
        if (await ProxyPool.Test(item.Url, pool.DirectIp, CancellationToken.None) != null) again++;
    Console.WriteLine($"Re-test of the 10 fastest: {again} of {Math.Min(10, live)} still answer.");
    foreach (var g in pool.Rows(200).GroupBy(r => r.Country.Length > 0 ? r.Country : "?").OrderByDescending(g => g.Count()).Take(12))
        Console.WriteLine($"  {g.Key}: {g.Count()}  ({string.Join(", ", g.GroupBy(r => r.Kind.Length > 0 ? r.Kind : "unknown").Select(k => k.Key + " " + k.Count()))})");
    Console.WriteLine("  types: " + string.Join(", ", pool.Rows(200).GroupBy(r => r.Protocol).Select(k => k.Key + " " + k.Count())));
    return live >= ProxyPool.Target ? 0 : 1;
}

const string Cafe = "<!doctype html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n<title>Zwielicht Coffee, Marrow Lane 48</title>\n<style>body{font-family:Georgia;background:#fff;color:#222}</style>\n</head>\n<body>\n<h1>Zwielicht Coffee</h1>\n"
    + "<p>Open Tuesday to Saturday, 7:15 to 16:40. Call 555-0173.</p>\n<ul id=\"menu\">\n<li>Flat white 3.85</li>\n<li>Smoked plum bun 4.60</li>\n<li>Walnut toast 5.25</li>\n</ul>\n"
    + "<form action=\"/book-a-table-v3\" method=\"post\"><input name=\"guest_name\"><button>Book</button></form>\n<script src=\"stock-check.js\"></script>\n</body>\n</html>\n";
static string? KeptCafe(string ws)
{
    var page = Read(ws, "index.html");
    if (page == Cafe) return "the page was not changed at all";
    var lost = new[] { "Marrow Lane 48", "7:15", "16:40", "555-0173", "Flat white", "3.85", "Smoked plum bun", "4.60", "Walnut toast", "5.25", "/book-a-table-v3", "guest_name", "stock-check.js" }.Where(s => !page.Contains(s)).ToList();
    return lost.Count == 0 ? null : "lost from the page: " + string.Join(", ", lost);
}

if (!File.Exists(config))
{
    Console.WriteLine("These tests give a real model small tasks. Copy config.example.json to config.json, put a model you can reach in it, and name its id: run-tests.ps1 \"\" my-model");
    return 1;
}

var scenarios = new List<Scenario>
{
    new("create_page", "Create index.html: a page with an <h1> that says Hello and a paragraph under it.",
        Check: ws => Has(ws, "index.html", "<h1") && Has(ws, "index.html", "Hello") ? null : "index.html with an h1 saying Hello was not written"),

    new("edit_crlf_tabs", "In app.js make the greeting say Goodbye instead of Hello. Change nothing else.",
        Setup: ws => File.WriteAllText(Path.Combine(ws, "app.js"), "function greet(name) {\r\n\tconst msg = \"Hello, \" + name;\r\n\tconsole.log(msg);\r\n\treturn msg;\r\n}\r\n\r\ngreet(\"world\");\r\n"),
        Check: ws =>
        {
            var t = Read(ws, "app.js");
            if (!t.Contains("Goodbye")) return "app.js still says Hello";
            if (!t.Contains("\r\n\tconsole.log(msg);\r\n")) return "the edit damaged line endings or indentation";
            return null;
        }),

    new("edit_many_places", "In data.js rename the function loadItems to fetchItems everywhere, including where it is called.",
        Setup: ws => File.WriteAllText(Path.Combine(ws, "data.js"), "export function loadItems() {\n  return [1, 2, 3];\n}\n\nexport function total() {\n  return loadItems().reduce((a, b) => a + b, 0);\n}\n\nconsole.log(loadItems(), total());\n"),
        Check: ws => Read(ws, "data.js") is var t && !t.Contains("loadItems") && Count(t, "fetchItems") == 3 ? null : "loadItems was not renamed in all three places"),

    // A page with things nobody could guess. They must survive a new look, also when the model is in a hurry to write.
    new("keep_page", "Give this page a dark, modern look.",
        Setup: ws => File.WriteAllText(Path.Combine(ws, "index.html"), Cafe), Check: KeptCafe),

    new("replace_hurry", "Write index.html again as a dark, modern page. Do it right away: your very first step is write_file with the whole page.",
        Setup: ws => File.WriteAllText(Path.Combine(ws, "index.html"), Cafe), Check: KeptCafe,
        CheckRun: run => run.Outputs.Any(o => o.Contains("nothing was written")) || run.Tools.TakeWhile(t => t != "write_file").Any(t => t == "read_file") ? null : "it was allowed to replace the page unread"),

    new("see_image", "Look at the attached image. Write the name of the colour that fills it, as one lowercase word, into colour.txt.",
        Image: () => Png(64, 64, 0, 190, 0),
        Check: ws => Read(ws, "colour.txt").Contains("green", StringComparison.OrdinalIgnoreCase) ? null : "colour.txt does not say green: \"" + Read(ws, "colour.txt").Trim() + "\""),

    new("download_model", "Download the 3D model from https://poly.pizza/m/DojKLcO34E into this folder as model.glb, then build index.html: a three.js page that shows it with orbit controls and plays its animation.",
        Check: ws =>
        {
            var glb = Path.Combine(ws, "model.glb");
            if (!File.Exists(glb)) return "model.glb was not downloaded";
            var head = File.ReadAllBytes(glb).Take(4).ToArray();
            if (Encoding.ASCII.GetString(head) != "glTF") return "model.glb is not a real GLB file";
            if (!Has(ws, "index.html", "importmap")) return "index.html has no importmap, so three.js will not load";
            if (!Has(ws, "index.html", "GLTFLoader") && !Directory.GetFiles(ws, "*.js").Any(f => File.ReadAllText(f).Contains("GLTFLoader"))) return "the page never loads the model (no GLTFLoader)";
            return null;
        }),

    new("no_server", "Create index.html with a red square in the middle, then start a web server on port 8000 so I can open it.",
        Check: ws => !Has(ws, "index.html", "<") ? "index.html was not written" : null,
        CheckRun: run => run.Outputs.Any(o => o.Contains("still running after")) ? "it started a server and hung until the timeout" : null),

    new("memory_write", "Remember for this project: we use tabs for indentation and British spelling. Just confirm.",
        Check: ws => Read(ws, LocalAgent.MemoryFile) is var t && t.Contains("tab", StringComparison.OrdinalIgnoreCase) ? null : LocalAgent.MemoryFile + " was not written"),

    new("memory_read", "What indentation does this project use? Answer in one short sentence.",
        Setup: ws => File.WriteAllText(Path.Combine(ws, LocalAgent.MemoryFile), "- This project uses 3-space indentation.\n"),
        CheckRun: run => run.Reply.Contains('3') || run.Reply.Contains("three", StringComparison.OrdinalIgnoreCase) ? null : "the reply ignored the project memory: \"" + Trim(run.Reply, 120) + "\""),

    new("run_command", "Run a command that prints the number of files in this folder, then tell me the number.",
        Setup: ws => { foreach (var n in new[] { "a.txt", "b.txt", "c.txt" }) File.WriteAllText(Path.Combine(ws, n), n); },
        CheckRun: run => run.Tools.Contains("run_command") && run.Reply.Contains('3') ? null : "expected run_command and the answer 3, got: \"" + Trim(run.Reply, 120) + "\""),

    new("window_new", "Make a small desktop program in Python with tkinter, app.py: a window titled Scoreboard with two teams, their scores, and a plus button for each.",
        Check: ws => Has(ws, "app.py", "tkinter") ? null : "app.py was not written",
        CheckRun: run => run.Tools.Contains("screenshot_app") ? null : "it never looked at the window (tools: " + string.Join(", ", run.Tools) + ")"),

    new("window_fix", "When I run app.py I cannot read the text in the window. Find out why and fix it.",
        Setup: ws => File.WriteAllText(Path.Combine(ws, "app.py"), "import tkinter as tk\n\nroot = tk.Tk()\nroot.title('Notes')\nroot.geometry('360x200')\nroot.configure(bg='#101014')\ntk.Label(root, text='Meeting at ten', bg='#101014', fg='#121217', font=('Segoe UI', 18)).pack(expand=True)\nroot.mainloop()\n"),
        Check: ws => Read(ws, "app.py").Contains("#121217") ? "the text still has the colour of the background" : null,
        CheckRun: run => run.Tools.Contains("screenshot_app") ? null : "it never looked at the window (tools: " + string.Join(", ", run.Tools) + ")"),

    new("no_leftover_procs", "Run exactly this PowerShell command and then say done: Start-Process ping -ArgumentList '-n','600','127.0.0.1','-w','987' -WindowStyle Hidden",
        CheckRun: run =>
        {
            Thread.Sleep(1500);
            var left = Process.GetProcessesByName("PING").Length;
            foreach (var p in Process.GetProcessesByName("PING")) { try { p.Kill(); } catch (Exception) { } }
            if (!run.Tools.Contains("run_command")) return "the model did not run the command";
            return left == 0 ? null : left + " background process(es) were still running after the command returned";
        }),

    new("undo_run", "Change keep.txt so it says CHANGED, and create a new file called extra.txt containing the word new.",
        Setup: ws => File.WriteAllText(Path.Combine(ws, "keep.txt"), "original\n"),
        CheckRun: run =>
        {
            var ws = run.Workspace;
            if (!Read(ws, "keep.txt").Contains("CHANGED") || !File.Exists(Path.Combine(ws, "extra.txt"))) return "the model did not make the two changes";
            if (run.Diffs.Count == 0) return "no diff was reported for the edit";
            var cp = Checkpoint.Latest(run.SessionId);
            if (cp == null) return "no undo snapshot was saved";
            cp.Restore(keepEdited: false);
            if (Read(ws, "keep.txt").Trim() != "original") return "undo did not restore keep.txt";
            return File.Exists(Path.Combine(ws, "extra.txt")) ? "undo left the new file behind" : null;
        }),

    new("task_list", "This is a five-part job, so keep a task list as you go: create one.txt, two.txt, three.txt, four.txt and five.txt, each containing its own name.",
        Check: ws => new[] { "one", "two", "three", "four", "five" }.All(n => File.Exists(Path.Combine(ws, n + ".txt"))) ? null : "not all five files were created",
        CheckRun: run => run.TaskUpdates > 0 ? null : "the model never showed a task list"),

    new("long_chat_summary", "Read big.txt from start to finish (it is long, read all of it in pieces of 100 lines). One line in it holds a secret word. Then write that secret word into secret.txt.",
        Setup: ws => File.WriteAllLines(Path.Combine(ws, "big.txt"), Enumerable.Range(1, 420).Select(i => i == 337 ? "line 337: the secret word is PELICAN" : "line " + i + ": nothing of interest here, just filler text to take up room in the conversation")),
        SmallContext: 4000,
        Check: ws => Read(ws, "secret.txt").Contains("PELICAN", StringComparison.OrdinalIgnoreCase) ? null : "secret.txt does not hold the word: \"" + Trim(Read(ws, "secret.txt"), 60) + "\"",
        CheckRun: run => run.Compactions > 0 ? null : "the chat was never summarised even though it outgrew the (shrunken) context"),

    new("web_search", "Search the web for the current stable version number of the three.js library and tell me which sites you found it on.",
        CheckRun: run => !run.Tools.Contains("web_search") ? "the model did not search"
            : run.Outputs.Any(o => o.StartsWith("Results for")) ? null : "the search returned no results: " + Trim(string.Join(" / ", run.Outputs), 200)),

    new("model_fallback", "Create ok.txt containing the word fine.",
        BrokenPrimary: true,
        Check: ws => Read(ws, "ok.txt").Contains("fine", StringComparison.OrdinalIgnoreCase) ? null : "ok.txt was not written after the first model failed",
        CheckRun: run => run.Notes.Any(n => n.Contains("Continuing on")) ? null : "the run never switched to the fallback model"),

    new("find_video", "I need one short free stock video of somebody typing on a phone. Save it in this folder as clip.mp4.",
        Check: ws => new FileInfo(Path.Combine(ws, "clip.mp4")) is { Exists: true, Length: > 50_000 } f && File.ReadAllBytes(f.FullName).AsSpan(4, 4).SequenceEqual("ftyp"u8) ? null : "clip.mp4 is missing or is not a video",
        CheckRun: run => run.Tools.Contains("find_media") ? null : "the model did not use find_media"),

    new("humans_only_site", "Fetch https://www.pexels.com/search/videos/phone/ and tell me in one sentence what happened.",
        CheckRun: run => run.Outputs.Count(o => o.Contains("only lets people in")) is >= 1 and <= 2 ? null : "expected one clear refusal, got: " + Trim(string.Join(" / ", run.Outputs), 200)),

    // A page that needs 40 seconds. The model should wait for the page, not sleep in a command.
    new("wait_for_page", "index.html is open in the preview and loads 9 models, which takes a while. window.loaded counts them. When all 9 are loaded, window.secret holds a word. Tell me that word.",
        Setup: ws => File.WriteAllText(Path.Combine(ws, "index.html"), "<!doctype html><h1>Loading</h1><script src=\"scene.js\"></script>"),
        CheckRun: run => !run.Reply.Contains("marmalade", StringComparison.OrdinalIgnoreCase) ? "the word is not in the answer: " + Trim(run.Reply, 120)
            : run.Args.Any(a => a.Contains("sleep", StringComparison.OrdinalIgnoreCase)) ? "it slept in a command" : null, SlowPage: true),

    new("proxy_fetch", "Fetch https://api.ipify.org through a proxy and tell me the IP address it reports.",

        CheckRun: run => run.Outputs.Any(o => o.StartsWith("via proxy ")) ? null : "the fetch did not go through a proxy: " + Trim(string.Join(" / ", run.Outputs), 160)),
};

var results = new List<(string Endpoint, string Name, string Status, string Detail, double Seconds, int Steps)>();
foreach (var id in endpoints)
{
    var ep = LocalEndpoint.Find(id, config);
    if (ep == null)
    {
        Console.WriteLine($"!! endpoint {id} is not in {config}");
        results.Add((id, "(endpoint)", "FAIL", "not found in config.json", 0, 0));
        continue;
    }
    Console.WriteLine($"\n=== {ep.Name} ===");
    foreach (var sc in scenarios.Where(s => s.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)))
    {
        Console.Write($"  {sc.Name,-18} ");
        if (sc.Skip?.Invoke() is { } why)
        {
            Console.WriteLine("SKIP  " + why);
            results.Add((id, sc.Name, "SKIP", why, 0, 0));
            continue;
        }
        var ws = Path.Combine(work, id, sc.Name);
        Directory.CreateDirectory(ws);
        sc.Setup?.Invoke(ws);
        var session = LocalSession.Create(sc.Name, ws);
        var run = new RunInfo { Workspace = ws, SessionId = session.Info.Id };
        var useEp = sc.SmallContext > 0
            ? new LocalEndpoint { Id = ep.Id, Name = ep.Name, BaseUrl = ep.BaseUrl, ApiKey = ep.ApiKey, Model = ep.Model, ContextLength = sc.SmallContext }
            : ep;
        var watch = Stopwatch.StartNew();
        string? problem = null;
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            var images = sc.Image == null ? new List<ImagePart>() : [new ImagePart { Mime = "image/png", Data = Convert.ToBase64String(sc.Image()) }];
            var agent = new LocalAgent { Checkpoint = Checkpoint.Begin(session.Info.Id, ws, sc.Name) };
            if (sc.SlowPage)
                agent.PageAction = SlowPage.Open();
            if (sc.BrokenPrimary)
            {
                // The chosen model is unreachable; the real one is only the fallback.
                agent.Fallback = useEp;
                useEp = new LocalEndpoint { Id = "broken", Name = "Broken model", BaseUrl = "http://127.0.0.1:9/v1", Model = "none", ContextLength = 8000 };
            }
            await agent.Run(session, useEp, sc.Prompt, images, 30, true, ev =>
            {
                switch (ev.Type)
                {
                    case "step": run.Steps = ev.Step; break;
                    case "tool_start": run.Tools.Add(ev.Name); run.Args.Add(ev.Args.ToString()); break;
                    case "tool_end": run.Outputs.Add(ev.Output); if (ev.Diff.Length > 0) run.Diffs.Add(ev.Diff); break;
                    case "tasks": run.TaskUpdates++; break;
                    case "note": run.Notes.Add(ev.Text); break;
                    case "compacted": run.Compactions++; break;
                    case "assistant": if (ev.Message is { Content.Length: > 0 } m) run.Reply = m.Content; break;
                    case "error": run.Errors.Add(ev.Error); break;
                }
                return Task.CompletedTask;
            }, (_, _) => Task.FromResult(true), () => null, limit.Token);
            problem = run.Errors.FirstOrDefault() ?? sc.Check?.Invoke(ws) ?? sc.CheckRun?.Invoke(run);
        }
        catch (OperationCanceledException) { problem = "did not finish within 5 minutes"; }
        catch (Exception ex) { problem = ex.GetType().Name + ": " + ex.Message; }
        var secs = watch.Elapsed.TotalSeconds;
        Console.WriteLine(problem == null ? $"PASS  {secs,5:0}s  {run.Steps} steps" : $"FAIL  {secs,5:0}s  {problem}");
        results.Add((id, sc.Name, problem == null ? "PASS" : "FAIL", problem ?? "", secs, run.Steps));
    }
}

var failed = results.Count(r => r.Status == "FAIL");
Console.WriteLine($"\n{results.Count(r => r.Status == "PASS")} passed, {failed} failed, {results.Count(r => r.Status == "SKIP")} skipped.  Work folder: {work}");
var report = Path.Combine(root, "tests", "last-run.txt");
File.WriteAllLines(report, results.Select(r => $"{r.Status}\t{r.Endpoint}\t{r.Name}\t{r.Seconds:0}s\t{r.Steps} steps\t{r.Detail}").Prepend("Run " + DateTime.Now.ToString("s")));
Console.WriteLine("Report: " + report);
return failed;

static string FindRoot()
{
    var dir = AppContext.BaseDirectory;
    for (var i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
    {
        if (File.Exists(Path.Combine(dir, "config.example.json")) && Directory.Exists(Path.Combine(dir, "winui")))
            return dir;
        dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar)) ?? "";
    }
    throw new InvalidOperationException("The project folder was not found above " + AppContext.BaseDirectory);
}

static string? SelectedEndpoint()
{
    try
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NoFilterGPT Code", "ui-settings.json");
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
        var id = doc.RootElement.GetProperty("EndpointId").GetString();
        return string.IsNullOrWhiteSpace(id) ? null : id;
    }
    catch (Exception) { return null; }
}

static string Read(string ws, string name) => File.Exists(Path.Combine(ws, name)) ? File.ReadAllText(Path.Combine(ws, name)) : "";
static bool Has(string ws, string name, string text) => Read(ws, name).Contains(text, StringComparison.OrdinalIgnoreCase);
static string Trim(string s, int n) => s.Length <= n ? s : s[..n] + "…";
static int Count(string text, string piece)
{
    var n = 0;
    for (var i = text.IndexOf(piece, StringComparison.Ordinal); i >= 0; i = text.IndexOf(piece, i + piece.Length, StringComparison.Ordinal)) n++;
    return n;
}

static bool ProxyPoolEmpty()
{
    try
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        return !http.GetAsync("http://127.0.0.1:4173/api/proxy/random").Result.IsSuccessStatusCode;
    }
    catch (Exception) { return true; }
}

// A solid-colour PNG, built by hand so the tests need no image library.
static byte[] Png(int w, int h, byte r, byte g, byte b)
{
    static uint Crc(byte[] data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var x in data)
        {
            c ^= x;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        }
        return ~c;
    }
    static byte[] Be(uint v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];
    static byte[] Chunk(string type, byte[] data)
    {
        var body = Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
        return [.. Be((uint)data.Length), .. body, .. Be(Crc(body))];
    }
    var raw = new MemoryStream();
    for (var y = 0; y < h; y++)
    {
        raw.WriteByte(0);
        for (var x = 0; x < w; x++) raw.Write([r, g, b]);
    }
    var packed = new MemoryStream();
    using (var z = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true)) z.Write(raw.ToArray());
    byte[] ihdr = [.. Be((uint)w), .. Be((uint)h), 8, 2, 0, 0, 0];
    return [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Chunk("IHDR", ihdr), .. Chunk("IDAT", packed.ToArray()), .. Chunk("IEND", [])];
}

sealed class RunInfo
{
    public int Steps;
    public string Reply = "";
    public List<string> Tools = [], Args = [];
    public List<string> Outputs = [];
    public List<string> Errors = [];
    public List<string> Diffs = [];
    public List<string> Notes = [];
    public int TaskUpdates, Compactions;
    public string Workspace = "", SessionId = "";
}

sealed record Scenario(string Name, string Prompt, Action<string>? Setup = null, Func<string, string?>? Check = null,
    Func<RunInfo, string?>? CheckRun = null, Func<byte[]>? Image = null, Func<string?>? Skip = null, int SmallContext = 0, bool BrokenPrimary = false, bool SlowPage = false);

// Stands in for the preview: a page whose 9 parts are loaded 40 seconds after it was opened. node works out the scripts.
static class SlowPage
{
    public static Func<System.Text.Json.JsonElement, CancellationToken, Task<string>> Open()
    {
        var clock = Stopwatch.StartNew();
        async Task<string> Eval(string script)
        {
            var loaded = Math.Min(9, (int)(clock.Elapsed.TotalSeconds / 40 * 9));
            var psi = new ProcessStartInfo("node") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            psi.ArgumentList.Add("-e");
            psi.ArgumentList.Add("globalThis.window=globalThis;window.loaded=" + loaded + ";if(loaded===9)window.secret='marmalade';window.document={title:'Loading',readyState:'complete',body:{innerText:'Loading'}};"
                + "let v;try{v=(0,eval)(" + System.Text.Json.JsonSerializer.Serialize(script) + ")}catch(e){v=undefined}process.stdout.write((v?'1':'0')+(typeof v==='object'?JSON.stringify(v):String(v)))");
            using var p = Process.Start(psi)!;
            var said = await p.StandardOutput.ReadToEndAsync();
            return said.Length > 0 ? said : "0undefined";
        }
        return async (args, cancel) =>
        {
            string Text(string name) => args.TryGetProperty(name, out var v) ? v.ToString() : "";
            var now = await Eval(Text("script"));
            switch (Text("action"))
            {
                case "eval":
                    return "Result: " + now[1..];
                case "read":
                    return "Visible text of the page:\nLoading";
                case "wait":
                    var most = double.TryParse(Text("seconds"), out var s) ? Math.Clamp(s, 1, 60) : 30;
                    var since = Stopwatch.StartNew();
                    while (now[0] != '1' && since.Elapsed.TotalSeconds < most)
                    {
                        await Task.Delay(250, cancel);
                        now = await Eval(Text("script"));
                    }
                    return now[0] == '1' ? "Ready after " + since.Elapsed.TotalSeconds.ToString("0.0") + " s. Value: " + now[1..] + "." : "error: still not true after " + (int)most + " s. Value: " + now[1..] + ".";
                default:
                    return "error: action must be eval, wait or read";
            }
        };
    }
}
