// run-tests.ps1 read_first : the agent has to read an existing file before it may replace it. No real model: a small server in
// here plays one, with a fixed plan of tool calls, and the app's own agent loop does the rest.
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NoFilterGPT.Code.Models;
using NoFilterGPT.Code.Services;

static class ReadFirstTests
{
    // What the pretend model does in one turn. Before runs while it "thinks": the user changing a file, for example.
    sealed record Step(Action? Before, params (string Tool, object Args)[] Calls);
    sealed record Done(string Tool, string Output, bool Ok);

    static readonly List<string> Sent = [];      // every request, as it went out
    static Queue<Step> _plan = new();
    static int _id;
    static bool _json;
    static string _base = "";

    static Step Do(string tool, object args) => new(null, (tool, args));
    static Step Write(string content, string path = "index.html") => Do("write_file", new { path, content });
    static Step ReadIt(string path = "index.html", int offset = 1, int limit = 400) => Do("read_file", new { path, offset, limit });
    static Step Edit(string from, string to, string path = "index.html") => Do("edit_file", new { path, old_string = from, new_string = to });

    static void Serve()
    {
        var socket = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        var port = ((IPEndPoint)socket.LocalEndpoint).Port;
        socket.Stop();
        var web = new HttpListener();
        _base = "http://127.0.0.1:" + port;
        web.Prefixes.Add(_base + "/");
        web.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                var c = await web.GetContextAsync();
                byte[] body;
                if (c.Request.HttpMethod == "GET")
                {
                    c.Response.ContentType = "text/plain";
                    body = "downloaded text"u8.ToArray();
                }
                else
                {
                    var ask = await new StreamReader(c.Request.InputStream, Encoding.UTF8).ReadToEndAsync();
                    lock (Sent) Sent.Add(ask);
                    c.Response.ContentType = "text/event-stream";
                    body = Encoding.UTF8.GetBytes(Reply(ask));
                }
                await c.Response.OutputStream.WriteAsync(body);
                c.Response.Close();
            }
        });
    }

    static string Reply(string ask)
    {
        var parts = new List<object>();
        if (ask.Contains("You write working notes for a coding agent"))
            parts.Add(new { content = "Notes: the user wants index.html changed. The file was read earlier. Still to do: write it." });
        else if (_plan.Count == 0)
            parts.Add(new { content = "All done." });
        else
        {
            var step = _plan.Dequeue();
            step.Before?.Invoke();
            if (_json)
                parts.Add(new { content = JsonSerializer.Serialize(new { tool = step.Calls[0].Tool, arguments = step.Calls[0].Args }) });
            else
                parts.AddRange(step.Calls.Select((call, i) => new { tool_calls = new[] { new { index = i, id = "call_" + ++_id, type = "function", function = new { name = call.Tool, arguments = JsonSerializer.Serialize(call.Args) } } } }));
        }
        var lines = parts.Select(p => (object)new { choices = new[] { new { index = 0, delta = p } } })
            .Append(new { choices = new[] { new { index = 0, delta = new { }, finish_reason = "stop" } }, usage = new { prompt_tokens = ask.Length / 4, completion_tokens = 10, total_tokens = ask.Length / 4 + 10 } });
        return string.Concat(lines.Select(l => "data: " + JsonSerializer.Serialize(l) + "\n\n")) + "data: [DONE]\n\n";
    }

    static async Task<List<Done>> Play(LocalSession chat, int context, params Step[] steps)
    {
        _plan = new(steps);
        var got = new List<Done>();
        var agent = new LocalAgent { Checkpoint = Checkpoint.Begin(chat.Info.Id, chat.Info.Workspace, "test") };
        var ep = new LocalEndpoint { Id = "pretend", Name = "Pretend", BaseUrl = _base + "/v1", Model = "pretend", ContextLength = context, JsonTools = _json };
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await agent.Run(chat, ep, "go", [], 60, true, ev =>
        {
            if (ev.Type == "tool_end") got.Add(new Done(ev.Name, ev.Output, ev.Ok));
            if (ev.Type == "compacted") got.Add(new Done("summary", "", true));
            if (ev.Type == "error") got.Add(new Done("error", ev.Error, false));
            return Task.CompletedTask;
        }, (_, _) => Task.FromResult(true), () => null, limit.Token);
        return got;
    }

    public static async Task<int> Run(string work)
    {
        Serve();
        var bad = 0;
        var n = 0;
        void Check(string name, bool ok, string detail = "")
        {
            n++;
            if (!ok) bad++;
            Console.WriteLine($"  {(ok ? "PASS" : "FAIL")}  {name}{(ok ? "" : "   " + detail)}");
        }
        LocalSession Chat(string name, string? index = null)
        {
            var ws = Path.Combine(work, "read_first", name);
            Directory.CreateDirectory(ws);
            if (index != null) File.WriteAllText(Path.Combine(ws, "index.html"), index);
            return LocalSession.Create(name, ws);
        }
        static string At(LocalSession c, string file = "index.html") => Path.Combine(c.Info.Workspace, file);
        static string Text(LocalSession c, string file = "index.html") => File.ReadAllText(At(c, file));
        static string Show(List<Done> all) => string.Join(" / ", all.Select(d => (d.Ok ? "ok " : "NO ") + d.Tool + ": " + (d.Output.Length > 170 ? d.Output[..170] + "…" : d.Output).Replace("\n", " | ")));
        const string page = "<h1>Black hole</h1>\n<p>the user's own words</p>\n<script src=\"hole.js\"></script>\n";
        const int roomy = 200_000;

        var chat = Chat("unread", page);
        var r = await Play(chat, roomy, Write("NEW"));
        Check("an unread file is not replaced", !r[0].Ok && Text(chat) == page, Show(r));
        Check("the answer shows what is in it", r[0].Output.Contains("2\t<p>the user's own words</p>") && r[0].Output.Contains("you have not read it"), Show(r));
        Check("nothing to undo after a refusal", Checkpoint.Latest(chat.Info.Id) is not { } cp || cp.Restore(false).Count == 0);
        r = await Play(chat, roomy, Write("NEW"));
        Check("after that it may be replaced, also in the next message", r[0].Ok && Text(chat) == "NEW", Show(r));

        chat = Chat("read", page);
        r = await Play(chat, roomy, ReadIt(), Write("NEW"));
        Check("a file that was read is replaced at once", r[1].Ok && Text(chat) == "NEW", Show(r));

        chat = Chat("same_turn", page);
        r = await Play(chat, roomy, new Step(null, ("read_file", new { path = "index.html" }), ("write_file", new { path = "index.html", content = "NEW" })), Write("NEW"));
        Check("reading and replacing in one breath does not count as read", r[0].Ok && !r[1].Ok && r[2].Ok, Show(r));

        chat = Chat("same_turn_twice", page);
        r = await Play(chat, roomy, new Step(null, ("write_file", new { path = "index.html", content = "A" }), ("write_file", new { path = "index.html", content = "B" })));
        Check("two tries in one breath are both refused", !r[0].Ok && !r[1].Ok && Text(chat) == page, Show(r));

        chat = Chat("own");
        r = await Play(chat, roomy, Write("one"), Write("two"), Write("three"));
        Check("new files, and files it wrote itself, need no reading", r.All(d => d.Ok) && Text(chat) == "three", Show(r));
        var again = LocalSession.Load(chat.Info.Id)!;
        r = await Play(again, roomy, Write("four"));
        Check("that still holds after the app was restarted", r[0].Ok && Text(chat) == "four", Show(r));
        File.WriteAllText(At(chat), "the user changed this by hand");
        r = await Play(again, roomy, Write("five"), Write("five!"));
        Check("a change by the user in between is seen first", !r[0].Ok && r[0].Output.Contains("changed since") && r[0].Output.Contains("by hand") && r[1].Ok, Show(r));

        chat = Chat("between", page);
        var there = At(chat);
        r = await Play(chat, roomy, ReadIt(), new Step(() => File.AppendAllText(there, "added while it was thinking\n"), ("write_file", new { path = "index.html", content = "NEW" })));
        Check("a change while the model was thinking is not lost", !r[1].Ok && Text(chat).Contains("added while"), Show(r));

        chat = Chat("another_chat", page);
        await Play(chat, roomy, ReadIt());
        var other = LocalSession.Create("second", chat.Info.Workspace);
        r = await Play(other, roomy, Write("NEW"));
        Check("reading it in one chat does not count in another", !r[0].Ok && Text(chat) == page, Show(r));

        chat = Chat("empty", " \r\n\r\n");
        r = await Play(chat, roomy, Write("NEW"));
        Check("an empty file may be filled", r[0].Ok, Show(r));

        chat = Chat("names", page);
        r = await Play(chat, roomy, ReadIt("./index.html"), Write("NEW", At(chat).ToUpperInvariant()));
        Check("the same file under another spelling", r[1].Ok, Show(r));

        chat = Chat("bom");
        File.WriteAllText(At(chat), page.Replace("\n", "\r\n"), new UTF8Encoding(true));
        r = await Play(chat, roomy, ReadIt(), Write("NEW"));
        Check("Windows line endings and a UTF-8 mark", r[1].Ok, Show(r));

        // ---- long files
        string Long(int lines) => string.Join("\n", Enumerable.Range(1, lines).Select(i => "line " + i + " with some text in it to give it a normal length"));
        chat = Chat("long", Long(900));
        r = await Play(chat, roomy, ReadIt(), Write("NEW"), ReadIt(offset: 600), ReadIt(offset: 800), Write("NEW"), Write(Long(900) + "\nBETTER"));
        Check("a long file read in part is not replaced, and it gets the part it missed", !r[1].Ok && r[1].Output.Contains("only a part") && r[1].Output.Contains("\n230\t") && !r[1].Output.Contains("\n229\t")
            && !r[4].Ok && r[4].Output.Contains("\n500\t"), Show(r));
        Check("an answer never goes past the limit for tool output", r.All(d => !d.Output.Contains("more characters not shown")), Show(r));
        Check("once all of it was read it may be replaced", r[^1].Ok && Text(chat).EndsWith("BETTER"), Show(r));

        chat = Chat("long_stubborn", Long(900));
        r = await Play(chat, roomy, [.. Enumerable.Range(1, 9).Select(_ => Write("NEW"))]);
        var tries = r.FindIndex(d => d.Ok);
        Check("a model that only repeats itself gets there too, having been shown every line", tries is > 3 and < 8
            && Enumerable.Range(1, 900).All(i => r.Take(tries).Any(d => d.Output.Contains("\n" + i + "\tline " + i + " "))), Show(r));

        chat = Chat("cut_line", "<img src=\"data:" + new string('A', 9000) + "\">\n<p>two</p>");
        r = await Play(chat, roomy, ReadIt(), Write("NEW"), Write("NEW!"));
        Check("a line too long to show is pointed out once", r[0].Ok && !r[1].Ok && r[1].Output.Contains("line cut here") && r[2].Ok, Show(r));

        // ---- the same blind text once more
        var cafe = Long(12);
        chat = Chat("blind_again", cafe);
        r = await Play(chat, roomy, Write("NEW"), ReadIt(), Write("NEW, a little different"));
        Check("a blind version that comes again, hardly changed, is stopped with what would be lost", !r[2].Ok && Text(chat) == cafe && r[2].Output.Contains("is missing from your new version") && r[2].Output.Contains("\nline 7 with"), Show(r));
        Check("a model that then says it is done is told once that it is not", Sent[^2].Contains("index.html has not been changed") is false && Sent[^1].Contains("index.html has not been changed")
            && chat.Messages.Count(m => LocalSession.TextOf(m!["content"]).Contains("has not been changed")) == 1, Sent[^1][^Math.Min(400, Sent[^1].Length)..]);
        chat = Chat("blind_better", cafe);
        r = await Play(chat, roomy, Write("NEW"), Write("<b>" + cafe.Replace(" with", "</b>\n<i>with</i>") + "\nNEW"));
        Check("a version that keeps the content goes through at once, also in a new shape", r[1].Ok && !chat.Messages.Any(m => LocalSession.TextOf(m!["content"]).Contains("has not been changed")), Show(r));
        chat = Chat("blind_edit", cafe);
        r = await Play(chat, roomy, Write("NEW"), Edit("line 7 with", "line seven with"));
        Check("or an edit instead", r[1].Ok && !chat.Messages.Any(m => LocalSession.TextOf(m!["content"]).Contains("has not been changed")), Show(r));
        chat = Chat("blind_wanted", cafe);
        r = await Play(chat, roomy, Write("NEW"), Write("NEW"), Write("NEW"), Write("NEW"));
        Check("wanted all the same, the third time it is done, and nothing calls it a loop", !r[0].Ok && !r[1].Ok && r[2].Ok && r.All(d => !d.Output.Contains("exact call")) && Text(chat) == "NEW", Show(r));

        // ---- edits
        chat = Chat("edits", Long(300));
        r = await Play(chat, roomy, ReadIt(), ReadIt(offset: 200), Edit("line 50 with some text", "a\nb\nc line 50"), Edit("line 200 with some text", "changed"), Write("NEW"));
        Check("its own edits after reading count as known", r.All(d => d.Ok) && Text(chat) == "NEW", Show(r));
        chat = Chat("edit_unread", page);
        r = await Play(chat, roomy, Edit("Black hole", "White hole"), Write("NEW"));
        Check("an edit alone is not reading", r[0].Ok && !r[1].Ok && Text(chat).Contains("White hole"), Show(r));

        // ---- what cannot be shown
        chat = Chat("picture");
        File.WriteAllBytes(At(chat, "logo.png"), [0x89, 0x50, 0, 0, 1, 2, 3]);
        r = await Play(chat, roomy, Write("NEW", "logo.png"), Write("NEW", "logo.png"));
        Check("a picture is not overwritten without a warning", !r[0].Ok && r[0].Output.Contains("cannot be shown as text") && r[1].Ok, Show(r));
        chat = Chat("protected");
        File.WriteAllText(At(chat, ".env"), "SECRET=abc123");
        r = await Play(chat, roomy, Write("NEW", ".env"));
        Check("a protected file stays protected and is not shown", !r[0].Ok && !r[0].Output.Contains("abc123") && Text(chat, ".env") == "SECRET=abc123", Show(r));

        // ---- downloads
        chat = Chat("download", page);
        var get = new { url = _base + "/file.txt", save_as = "index.html" };
        r = await Play(chat, roomy, Do("web_fetch", get));
        Check("a download does not land on an unread file", !r[0].Ok && Text(chat) == page, Show(r));
        r = await Play(chat, roomy, Do("web_fetch", get), Do("web_fetch", new { url = _base + "/file2.txt", save_as = "index.html" }), Write("NEW"), Write("NEW!"));
        Check("asked for again it does, and a new try over its own download too", r[0].Ok && r[1].Ok, Show(r));
        Check("a downloaded file is read before it is rewritten", !r[2].Ok && r[2].Output.Contains("downloaded text") && r[3].Ok, Show(r));

        // ---- long chats
        chat = Chat("summarised", page);
        r = await Play(chat, 6000, [ReadIt(), .. Enumerable.Range(1, 8).Select(i => Write(new string('x', 1500) + i, "other" + i + ".txt")), Write("NEW"), Write("NEW!")]);
        var sum = r.FindIndex(d => d.Tool == "summary");
        r.RemoveAll(d => d.Tool == "summary");
        Check("when the chat was summarised the file is read again", sum > 0 && !r[^2].Ok && r[^2].Output.Contains("own words") && r[^1].Ok, Show(r));

        chat = Chat("small_model", Long(1500));
        r = await Play(chat, 9000, [Write("NEW"), .. Enumerable.Range(0, 7).Select(i => ReadIt(offset: 200 + i * 200)), Write(Long(1500) + "\nBETTER")]);
        Check("a file larger than the model's memory can still be replaced", r.Any(d => d.Tool == "summary") && r.Last(d => d.Tool == "write_file").Ok && Text(chat).EndsWith("BETTER"), Show(r));

        chat = Chat("trimmed", page + new string('y', 1500));
        await Play(chat, roomy, ReadIt(), Do("list_files", new { path = "" }), Do("list_files", new { path = "." }), Do("list_files", new { path = "./" }));
        chat.Messages.Add(new JsonObject { ["role"] = "user", ["content"] = new string('z', 30_000) });
        chat.Messages.Add(new JsonObject { ["role"] = "assistant", ["content"] = "ok" });
        var asked = Sent.Count;
        r = await Play(chat, 12_000, Write("NEW"));
        Check("text that was trimmed from the chat no longer counts as read", Sent[asked].Contains("older tool output removed") && !r[0].Ok, Show(r));

        chat = Chat("old_chat", page);
        await Play(chat, roomy, ReadIt());
        foreach (var m in chat.Messages) (m as JsonObject)!.Remove(ReadFirst.Mark);
        r = await Play(chat, roomy, Write("NEW"), Write("NEW!"));
        Check("chats from before this version go on working", !r[0].Ok && r[1].Ok, Show(r));

        _json = true;
        chat = Chat("json_tools", page);
        r = await Play(chat, roomy, Write("NEW"), Write("NEW!"));
        Check("models without native tools follow the same rule", !r[0].Ok && r[1].Ok, Show(r));
        _json = false;

        Check("the notes never leave the computer", Sent.Count > 60 && !Sent.Any(s => s.Contains(ReadFirst.Mark)), Sent.Count + " requests");

        // ---- many random edits: whatever it lets through must really have been shown or written by the model
        var (wrong, passed, stopped) = Random();
        Check($"3000 random mixes of reading, editing and replacing ({passed} let through, {stopped} stopped)", wrong == 0 && passed > 300 && stopped > 300, wrong + " wrong");

        Console.WriteLine(bad == 0 ? $"all {n} ok" : bad + " of " + n + " FAILED");
        return bad;

        (int Wrong, int Passed, int Stopped) Random()
        {
            var dice = new Random(7);
            int wrongs = 0, lets = 0, stops = 0;
            var file = At(Chat("random"));
            for (var round = 0; round < 3000; round++)
            {
                var unique = 0;
                var lines = Enumerable.Range(0, dice.Next(1, 14)).Select(_ => "l" + unique++).ToList();
                var known = new HashSet<string>();
                var rule = new ReadFirst();
                var messages = new JsonArray();
                void Note(JsonObject note) => messages.Add(new JsonObject { ["role"] = "tool", [ReadFirst.Mark] = note });
                for (var step = dice.Next(1, 7); step > 0; step--)
                {
                    if (dice.Next(2) == 0)
                    {
                        int from = dice.Next(lines.Count), to = dice.Next(from, lines.Count) + 1;
                        if (dice.Next(2) == 0) (from, to) = (0, lines.Count);
                        Note(ReadFirst.Read(file, [.. lines], from, to, []));
                        known.UnionWith(lines.Skip(from).Take(to - from));
                    }
                    else
                    {
                        var before = string.Join("\n", lines);
                        int from = dice.Next(lines.Count), count = dice.Next(0, Math.Min(3, lines.Count - from) + 1);
                        var put = Enumerable.Range(0, dice.Next(count == lines.Count ? 1 : 0, 4)).Select(_ => "l" + unique++).ToList();
                        lines.RemoveRange(from, count);
                        lines.InsertRange(from, put);
                        Note(ReadFirst.Edited(file, before, string.Join("\n", lines)));
                        known.UnionWith(put);
                    }
                    if (dice.Next(9) == 0)
                        lines[dice.Next(lines.Count)] = "l" + unique++;      // somebody else changed it
                }
                File.WriteAllText(file, string.Join("\n", lines));
                rule.Sent(messages, messages.Count, []);
                if (rule.Stop(file, "index.html", 14000, "x") == null)
                {
                    lets++;
                    if (!lines.All(known.Contains)) wrongs++;
                }
                else stops++;
            }
            return (wrongs, lets, stops);
        }
    }
}
