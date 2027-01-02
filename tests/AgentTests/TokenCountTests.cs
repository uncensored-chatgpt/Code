using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using NoFilterGPT.Code.Models;
using NoFilterGPT.Code.Services;

// run-tests.ps1 token_count : how many tokens a chat and a day used, against a pretend server on this PC (no model involved).
static class TokenCountTests
{
    sealed class Server : IDisposable
    {
        readonly HttpListener _web = new();
        public readonly string Url;
        public bool SaysKnown = true;       // tells which part of the chat it still knew
        public int Steps = 3, Grow = 200, First = 10_000, Summaries;
        public int Chats, Busy, AskedWhileBusy, AskedUse;
        public long Used;                   // what really counted today; while a chat runs, its whole size is set aside on top
        long _held;
        int _before;

        public Server()
        {
            var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            Url = "http://127.0.0.1:" + ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            _web.Prefixes.Add(Url + "/");
            _web.Start();
            _ = Task.Run(async () =>
            {
                while (_web.IsListening)
                {
                    HttpListenerContext c;
                    try { c = await _web.GetContextAsync(); } catch (Exception) { return; }
                    _ = Task.Run(() => Answer(c));
                }
            });
        }

        async Task Answer(HttpListenerContext c)
        {
            using var read = new StreamReader(c.Request.InputStream);
            var body = await read.ReadToEndAsync();
            if (c.Request.Url!.AbsolutePath.EndsWith("/me"))
            {
                AskedUse++;
                if (Busy > 0) AskedWhileBusy++;
                await Say(c, "{\"email\":\"made-up\",\"pro\":false,\"used\":" + (Used + _held) + ",\"limit\":1000000,\"models\":[]}");
                return;
            }
            Interlocked.Increment(ref Busy);
            _held = 500_000;
            var summary = body.Contains("working notes for a coding agent");
            int prompt = summary ? 3000 : First + Grow * Chats, written = summary ? 200 : 50, known = summary || Chats == 0 ? 0 : _before;
            if (summary) Summaries++;
            else { Chats++; _before = prompt + written; }
            await Task.Delay(150);
            var delta = summary ? "{\"content\":\"Notes: the user wants a list of the files. Everything is fine so far.\"}"
                : Chats < Steps ? "{\"tool_calls\":[{\"index\":0,\"id\":\"c" + Chats + "\",\"function\":{\"name\":\"list_files\",\"arguments\":\"{\\\"path\\\":\\\"d" + Chats + "\\\"}\"}}]}"
                : "{\"content\":\"All done.\"}";
            var use = $"{{\"prompt_tokens\":{prompt},\"completion_tokens\":{written},\"total_tokens\":{prompt + written}" + (SaysKnown ? $",\"prompt_tokens_details\":{{\"cached_tokens\":{known}}}" : "") + "}";
            await Say(c, $"data: {{\"choices\":[{{\"delta\":{delta},\"finish_reason\":\"stop\"}}]}}\n\ndata: {{\"choices\":[],\"usage\":{use}}}\n\ndata: [DONE]\n\n", "text/event-stream");
            Used += prompt + written - known;
            _held = 0;
            Interlocked.Decrement(ref Busy);
        }

        static async Task Say(HttpListenerContext c, string text, string type = "application/json")
        {
            c.Response.ContentType = type;
            await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(text));
            c.Response.Close();
        }
        public void Dispose() => _web.Close();
    }

    public static async Task<int> Run(string work)
    {
        var failed = 0;
        void Check(string what, bool ok, string more = "") { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}{(ok ? "" : "  " + more)}"); if (!ok) failed++; }
        Offline.Start(new UiSettings());
        var ws = Path.Combine(work, "tokens");
        Directory.CreateDirectory(ws);
        for (var i = 1; i < 10; i++)
        {
            Directory.CreateDirectory(Path.Combine(ws, "d" + i));
            File.WriteAllText(Path.Combine(ws, "d" + i, i + ".txt"), "hello");
        }

        async Task<(SessionInfo Info, List<SseEvent> Seen)> Chat(Server s, string baseUrl, int context = 0)
        {
            var session = LocalSession.Create("tokens", ws);
            var seen = new List<SseEvent>();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            await new LocalAgent().Run(session, new LocalEndpoint { Id = "t", Name = "Test", BaseUrl = baseUrl, Model = "test", ApiKey = "made-up", ContextLength = context }, "List the files", [], 30, true,
                ev => { lock (seen) seen.Add(ev); return Task.CompletedTask; }, (_, _) => Task.FromResult(true), () => null, limit.Token);
            return (session.Info, seen);
        }

        // Three steps that send 10,000, 10,200 and 10,400 tokens and write 50 each. Of those, 10,450 are new: the server still knew the rest, its own answers too.
        using (var s = new Server())
        {
            var (info, seen) = await Chat(s, s.Url + "/v1");
            Check("a chat sent again counts once", info.TotalTokens == 10_450 && s.Used == 10_450, $"app {info.TotalTokens}, server {s.Used}");
            Check("the window gets the same number", seen.Last(e => e.Type == "usage").SessionTotal == info.TotalTokens);
            Check("how full the chat's memory is stays the whole chat", seen.Last(e => e.Type == "usage").Prompt == 10_400 && info.LastPrompt == 10_400, info.LastPrompt + "");
            var saved = JsonSerializer.Serialize(info);
            Check("saved with the chat, and read back", JsonSerializer.Deserialize<SessionInfo>(saved) is { TotalTokens: 10_450, LastPrompt: 10_400 }, saved);
            Check("an old chat's far too high number is not carried over", JsonSerializer.Deserialize<SessionInfo>("{\"total_tokens\":9000000,\"cost_usd\":0.5}") is { TotalTokens: 0, CostUsd: 0.5 });
        }
        using (var s = new Server { SaysKnown = false })
        {
            var (info, _) = await Chat(s, s.Url + "/v1");
            Check("a server that does not say what it knew", info.TotalTokens == 10_550, info.TotalTokens + "");
        }
        using (var s = new Server { Steps = 8 })
        {
            var (info, seen) = await Chat(s, s.Url + "/v1", context: 13_000);
            Check("summing up a long chat counts too", s.Summaries > 0 && seen.Any(e => e.Type == "compacted") && info.TotalTokens == s.Used, $"{s.Summaries} summaries, app {info.TotalTokens}, server {s.Used}");
        }

        // The day's use, as a signed-in free account sees it.
        using (var s = new Server { Steps = 4 })
        {
            Environment.SetEnvironmentVariable("NOFILTERGPT_API", s.Url);
            var saved = typeof(Account).GetNestedType("Saved", BindingFlags.NonPublic | BindingFlags.Public)!;
            var now = Activator.CreateInstance(saved, nonPublic: true)!;
            saved.GetProperty("Key")!.SetValue(now, "made-up");
            saved.GetProperty("Limit")!.SetValue(now, 1_000_000L);
            typeof(Account).GetMethod("Store", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [now]);
            var highest = 0;
            Account.Changed += () => highest = Math.Max(highest, Account.UsedPercent);
            await Chat(s, Account.ModelsUrl);
            Check("today's use is looked up during a long task, between two steps", s.AskedUse == 1 && s.AskedWhileBusy == 0, $"asked {s.AskedUse}, while busy {s.AskedWhileBusy}");
            Check("so it never shows what is only set aside", highest == 2, highest + "%");
            await Account.RefreshSoon();
            Check("after the task it is what really counted", Account.UsedPercent == (int)Math.Ceiling(s.Used / 10_000.0), Account.UsedPercent + "% of " + s.Used);
        }
        return failed;
    }
}
