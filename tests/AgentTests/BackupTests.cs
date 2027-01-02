using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using NoFilterGPT.Code.Services;

// run-tests.ps1 backup : the second address, against a pretend firewall and pretend servers on this PC. Nothing reaches the real ones.
// run-tests.ps1 backup_live : asks the real normal address once, without a key, to see how this very network treats it.
static class BackupTests
{
    sealed class Place : IDisposable
    {
        readonly TcpListener _door = new(IPAddress.Loopback, 0);
        public readonly List<string> Got = [];
        public string How = "answer";       // answer, break (reads it, then hangs up), or a status number
        public int Port => ((IPEndPoint)_door.LocalEndpoint).Port;
        public int Count { get { lock (Got) return Got.Count; } }

        // firewall: takes the connection, sees the name in the first bytes and resets it, as a Meraki does.
        public Place(bool firewall = false)
        {
            _door.Start();
            _ = Task.Run(async () =>
            {
                while (true)
                {
                    var c = await _door.AcceptTcpClientAsync();
                    _ = Task.Run(async () =>
                    {
                        using (c)
                        {
                            var s = c.GetStream();
                            var b = new byte[65536];
                            var text = "";
                            while (true)
                            {
                                var n = await s.ReadAsync(b);
                                if (n == 0) return;
                                text += Encoding.UTF8.GetString(b, 0, n);
                                if (firewall) break;
                                var end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                                if (end < 0) continue;
                                var size = text.Split("\r\n").FirstOrDefault(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) is { } l2 ? int.Parse(l2[15..]) : 0;
                                if (text.Length - end - 4 >= size) break;
                            }
                            lock (Got) Got.Add(text);
                            if (firewall || How == "break") { c.Client.LingerState = new LingerOption(true, 0); return; }
                            var status = How == "answer" ? "200 OK" : How + " No";
                            await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 2\r\nConnection: close\r\n\r\n{{}}"));
                        }
                    });
                }
            });
        }
        public void Dispose() => _door.Stop();
    }

    static void Use(string? normal, string? second)
    {
        Environment.SetEnvironmentVariable("NOFILTERGPT_API", normal);
        Environment.SetEnvironmentVariable("NOFILTERGPT_BACKUP", second);
    }
    static void Forget() => typeof(Backup).GetProperty("InUse")!.SetValue(null, false);
    static HttpClient Client(int seconds = 2) => Offline.Client(TimeSpan.FromSeconds(30), new Backup(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(seconds) }));

    public static async Task<int> Run(bool live)
    {
        var failed = 0;
        void Check(string what, bool ok, string more = "") { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}{(ok ? "" : "  " + more)}"); if (!ok) failed++; }
        Offline.Start(new UiSettings());
        using var web = Client();
        HttpRequestMessage Chat() => new(HttpMethod.Post, Account.Server + "/api/code/v1/chat/completions")
        {
            Content = new StringContent("{\"hi\":\"there\"}", Encoding.UTF8, "application/json"),
            Headers = { { "Authorization", "Bearer made-up" } },
        };
        async Task<(HttpStatusCode? Status, Exception? Error)> Send(HttpRequestMessage req, CancellationToken cancel = default)
        {
            try { using var r = await web.SendAsync(req, cancel); return (r.StatusCode, null); }
            catch (Exception ex) { return (null, ex); }
        }

        using var second = new Place();
        var there = $"http://127.0.0.1:{second.Port}";
        if (live)
        {
            Use(null, there);
            var r = await Send(new(HttpMethod.Get, Account.Server + "/api/code/me"));
            Console.WriteLine($"{Account.Server}: {(second.Count > 0 ? "blocked here, took the second address" : "answered " + (int?)r.Status)} {r.Error?.Message}");
            Check("one of the two answered", r.Error == null);
            return failed;
        }

        using var normal = new Place();
        using var wall = new Place(firewall: true);
        string open = $"http://127.0.0.1:{normal.Port}", blocked = $"https://127.0.0.1:{wall.Port}", silent = "https://192.0.2.1";

        Use(open, there);
        Check("normal address works: only that one is used", (await Send(Chat())).Status == HttpStatusCode.OK && normal.Count == 1 && second.Count == 0 && !Backup.InUse);

        foreach (var status in new[] { "401", "402", "429", "502" })
        {
            normal.How = status;
            var r = await Send(Chat());
            Check($"our server says {status}: not asked again elsewhere", (int?)r.Status == int.Parse(status) && second.Count == 0);
        }
        normal.How = "break";
        var broke = await Send(Chat());
        Check("it broke off after our server had read it: not sent twice", broke.Error is HttpRequestException && second.Count == 0, broke.Error + " " + second.Count);
        normal.How = "answer";

        Use(blocked, there);
        var first = await Send(Chat());
        var sent = second.Count > 0 ? second.Got[^1] : "";
        Check("the firewall resets it: the second address answers", first.Status == HttpStatusCode.OK && wall.Count == 1 && second.Count == 1, first.Error + "");
        Check("with the same key and the same message", sent.StartsWith("POST /api/code/v1/chat/completions ") && sent.Contains("Authorization: Bearer made-up") && sent.EndsWith("{\"hi\":\"there\"}"), sent);
        Check("remembered", Backup.InUse);
        await Send(Chat());
        Check("the next one goes there right away", wall.Count == 1 && second.Count == 2, wall.Count + " " + second.Count);

        foreach (var path in new[] { "/api/code/tools", "/api/code/tools/face_swap", "/api/code/alive", "/api/media/audio", "/api/feedback", "/api/code/v1/chat/completions/x" })
        {
            var r = await Send(new(HttpMethod.Post, Account.Server + path));
            Check($"{path} stays away from it", r.Error != null && second.Count == 2);
        }
        var other = await Send(new(HttpMethod.Post, open + "/api/code/v1/chat/completions"));
        Check("another server with the same path stays itself", other.Status == HttpStatusCode.OK && second.Count == 2);

        Use(open, blocked);
        var before = normal.Count;
        Check("second address blocked later: back to the normal one", (await Send(Chat())).Status == HttpStatusCode.OK && normal.Count == before + 1 && !Backup.InUse);

        Use(blocked, blocked);
        var tries = wall.Count;
        var both = await Send(Chat());
        Check("both blocked: an error after one try each, no more", both.Error is HttpRequestException && wall.Count == tries + 2 && !Backup.InUse, both.Error?.GetType().Name + " " + (wall.Count - tries));

        Use("https://no-such-name.invalid", there);
        Forget();
        Check("the name is not found: the second address answers", (await Send(Chat())).Status == HttpStatusCode.OK);

        Use(silent, there);
        Forget();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var quiet = await Send(Chat());
        Check("the firewall swallows it: the second address answers after the wait", quiet.Status == HttpStatusCode.OK && clock.Elapsed.TotalSeconds is > 1.5 and < 6, quiet.Error + " " + clock.Elapsed);
        Forget();
        var count = second.Count;
        using (var stop = new CancellationTokenSource(500))
        {
            var r = await Send(Chat(), stop.Token);
            Check("stopped by the person: goes nowhere", r.Error is OperationCanceledException && second.Count == count);
        }

        Offline.Switch(true);
        var off = await Send(Chat());
        Check("offline mode: neither address", off.Error is OfflineException && second.Count == count, off.Error + "");
        Offline.Switch(false);

        string Address() => (string)typeof(Backup).GetProperty("Address", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        Use(open, null);
        Check("a server of its own has no second address", Address() == "");
        Use(null, null);
        Check("everybody else has ours", Address() == "https://api.nofiltercode.com", Address());
        Console.WriteLine(failed == 0 ? "All good." : failed + " failed.");
        return failed;
    }
}
