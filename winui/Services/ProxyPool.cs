using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace NoFilterGPT.Code.Services;

// The proxy pool, in the app. It downloads public proxy lists, tests candidates for real (an HTTPS request
// through each one), and keeps going until at least Target of them work. Working proxies are re-tested when
// they get old, dropped the moment one fails a fetch, and the pool tops itself up in the background.
// A proxy the user supplies is always tried first.
public sealed class ProxyPool
{
    public static ProxyPool Instance { get; } = new();

    public const int Target = 40;
    static readonly TimeSpan Fresh = TimeSpan.FromMinutes(15);
    static readonly TimeSpan Recheck = TimeSpan.FromMinutes(6);
    const string CheckUrl = "https://api.ipify.org";
    const string ConfirmUrl = "https://www.cloudflare.com/cdn-cgi/trace";

    public sealed class Item
    {
        public string Url { get; set; } = "";        // protocol://host:port
        public string Protocol { get; set; } = "";
        public string Host { get; set; } = "";
        public int Port { get; set; }
        public int LatencyMs { get; set; }
        public string ExitIp { get; set; } = "";
        public DateTime LastOk { get; set; }
        public int Successes { get; set; }
        public string Country { get; set; } = "";    // two-letter code of where the traffic comes out
        public string Isp { get; set; } = "";        // who owns the exit address
        public string Kind { get; set; } = "";       // datacenter, residential or mobile
        public bool Mine { get; set; }               // added by the user: used first, and given three chances before it goes
        public int Misses { get; set; }
        // Without the user name and password.
        // What people and the model get to read. The address of a shared proxy is nobody's business but the app's.
        [System.Text.Json.Serialization.JsonIgnore] public string Via => (Mine ? "via your proxy " + Protocol + "://" + Host + ":" + Port + " (" : "via proxy (")
            + (Country.Length > 0 ? Country + ", " : "") + (Kind.Length > 0 ? Kind + ", " : "") + LatencyMs + " ms) ";
    }

    static readonly (string Url, string Protocol)[] Sources =
    [
        ("https://raw.githubusercontent.com/proxifly/free-proxy-list/main/proxies/all/data.txt", ""),
        ("https://raw.githubusercontent.com/monosans/proxy-list/main/proxies/http.txt", "http"),
        ("https://raw.githubusercontent.com/monosans/proxy-list/main/proxies/socks5.txt", "socks5"),
        ("https://raw.githubusercontent.com/TheSpeedX/PROXY-List/master/http.txt", "http"),
        ("https://raw.githubusercontent.com/TheSpeedX/PROXY-List/master/socks5.txt", "socks5"),
        ("https://api.proxyscrape.com/v4/free-proxy-list/get?request=display_proxies&proxy_format=protocolipport&format=text", ""),
    ];

    static readonly HttpClient Direct = Offline.Client(TimeSpan.FromSeconds(25), new SocketsHttpHandler { UseProxy = false, AutomaticDecompression = DecompressionMethods.All });

    readonly object _gate = new();
    readonly Dictionary<string, Item> _live = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> _dead = new(StringComparer.OrdinalIgnoreCase);
    Task? _filling;
    int _candidates, _checkedRun, _foundRun;
    bool _loaded;

    public bool Checking { get; private set; }
    public string DirectIp { get; private set; } = "";
    public string LastError { get; private set; } = "";

    // The user's own proxy: http://host:port, http://user:pass@host:port, socks5://host:port. Empty = none.
    public string OwnProxy { get; set; } = "";

    static string FilePath => Path.Combine(UiSettings.DirectoryPath, "proxies.json");

    // Optional: the address of a server that keeps a tested list, one line in proxy-feed.txt. It answers GET /proxies with
    // {"proxies":[{"url":"socks5://1.2.3.4:1080"}]}. Without one the app tests the public lists itself.
    static string FeedFile => Path.Combine(UiSettings.DirectoryPath, "proxy-feed.txt");

    public static string FeedUrl
    {
        get
        {
            try { return File.Exists(FeedFile) && File.ReadAllText(FeedFile).Trim().TrimEnd('/') is { Length: > 0 } own ? own : ""; }
            catch (Exception) { return ""; }
        }
    }

    Timer? _keeper;
    public string Source { get; private set; } = "";

    // Called once when the app opens: fill now, then look after the pool every few minutes for as long as the app runs,
    // so proxies are tested and ready before anyone asks for one.
    public void Start()
    {
        if (_keeper != null)
            return;
        _ = Fill(force: false, CancellationToken.None);
        _keeper = new Timer(_ => _ = Fill(force: false, CancellationToken.None), null, TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(3));
    }

    void Load()
    {
        if (_loaded)
            return;
        _loaded = true;
        try
        {
            if (!File.Exists(FilePath))
                return;
            foreach (var item in JsonSerializer.Deserialize<List<Item>>(File.ReadAllText(FilePath)) ?? [])
                if (item.Url.Length > 0)
                    _live[item.Url] = item;
        }
        catch (Exception) { }
    }

    void Save()
    {
        try
        {
            List<Item> copy;
            lock (_gate) copy = _live.Values.ToList();
            Directory.CreateDirectory(UiSettings.DirectoryPath);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(copy));
        }
        catch (Exception) { }
    }

    public int FreshCount
    {
        get
        {
            lock (_gate)
            {
                Load();
                var cutoff = DateTime.UtcNow - Fresh;
                return _live.Values.Count(i => i.LastOk > cutoff);
            }
        }
    }

    public (int Pool, int Live, int Dead, int CheckedRun, int FoundRun) Counts()
    {
        lock (_gate)
        {
            Load();
            return (Math.Max(_candidates, _live.Count + _dead.Count), FreshCountUnlocked(), _dead.Count, _checkedRun, _foundRun);
        }
    }

    int FreshCountUnlocked()
    {
        var cutoff = DateTime.UtcNow - Fresh;
        return _live.Values.Count(i => i.LastOk > cutoff);
    }

    public List<Item> Rows(int limit)
    {
        lock (_gate)
        {
            Load();
            // Only what passed a test lately. The user's own ones always show, so a failing one can be seen and removed.
            var cutoff = DateTime.UtcNow - Fresh;
            return _live.Values.Where(i => i.Mine || i.LastOk > cutoff).OrderByDescending(i => i.Mine).ThenBy(i => i.LatencyMs).Take(limit).ToList();
        }
    }

    // Starts a top-up in the background when fewer than Target fresh proxies are known. Safe to call often.
    public void EnsureFilling()
    {
        if (FreshCount >= Target)
            return;
        _ = Fill(force: false, CancellationToken.None);
    }

    // One fill at a time; later callers join the one in flight.
    public Task Fill(bool force, CancellationToken cancel)
    {
        if (Offline.On)
            return Task.CompletedTask;      // nothing found then would be of any use now
        lock (_gate)
        {
            if (_filling is { IsCompleted: false })
                return _filling;
            _filling = Task.Run(() => FillCore(force, cancel), cancel);
            return _filling;
        }
    }

    // Waits (up to the given time) for at least one usable proxy, starting a fill if needed.
    public async Task<bool> WaitForAny(TimeSpan patience, CancellationToken cancel)
    {
        if (FreshCount > 0)
            return true;
        EnsureFilling();
        var until = DateTime.UtcNow + patience;
        while (DateTime.UtcNow < until && !cancel.IsCancellationRequested)
        {
            if (FreshCount > 0)
                return true;
            Task? filling;
            lock (_gate) filling = _filling;
            if (filling == null || filling.IsCompleted)
                break;
            await Task.Delay(400, cancel).ConfigureAwait(false);
        }
        return FreshCount > 0;
    }

    async Task FillCore(bool force, CancellationToken cancel)
    {
        Checking = true;
        LastError = "";
        lock (_gate)
        {
            Load();
            _checkedRun = 0;
            _foundRun = 0;
        }
        var budget = Stopwatch.StartNew();
        try
        {
            try
            {
                DirectIp = (await Direct.GetStringAsync(CheckUrl, cancel).ConfigureAwait(false)).Trim();
            }
            catch (Exception ex) when (!cancel.IsCancellationRequested)
            {
                LastError = "No internet connection for the check (" + ex.Message + ")";
                return;
            }

            // 1. Re-test what we already believe works (including the ones saved from last time the app ran).
            //    Anything that fails is dropped. This takes seconds, so a relaunch has proxies almost at once.
            List<Item> known;
            lock (_gate) known = _live.Values.Where(i => force || i.LastOk < DateTime.UtcNow - Recheck).OrderByDescending(i => i.Mine).ToList();
            await CheckMany(known.Select(i => i.Url), int.MaxValue, budget, cancel).ConfigureAwait(false);
            if (FreshCount >= Target && !force)
                return;

            // 2. The list of the server in proxy-feed.txt, if there is one: tested already, so these go first.
            var feed = FeedUrl;
            if (feed.Length > 0)
            {
                try
                {
                    var json = await Direct.GetStringAsync(feed + "/proxies", cancel).ConfigureAwait(false);
                    using var doc = JsonDocument.Parse(json);
                    var fromFeed = new List<string>();
                    foreach (var entry in doc.RootElement.GetProperty("proxies").EnumerateArray())
                    {
                        var url = Normalise(entry.GetProperty("url").GetString() ?? "", "");
                        if (url != null)
                            fromFeed.Add(url);
                    }
                    Source = "Your proxy server (" + fromFeed.Count + " pre-tested)";
                    lock (_gate) fromFeed = fromFeed.Where(u => !_live.ContainsKey(u)).ToList();
                    await CheckMany(fromFeed, int.MaxValue, budget, cancel).ConfigureAwait(false);
                    if (FreshCount >= Target && !force)
                        return;
                }
                catch (Exception ex) when (!cancel.IsCancellationRequested)
                {
                    Source = "Your proxy server is not reachable (" + ex.Message + ")";
                }
            }

            // 3. New candidates from the public lists, in random order, until enough work.
            var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await Task.WhenAll(Sources.Select(async source =>
            {
                try
                {
                    var text = await Direct.GetStringAsync(source.Url, cancel).ConfigureAwait(false);
                    foreach (var line in text.Split('\n'))
                    {
                        var url = Normalise(line, source.Protocol);
                        if (url != null)
                            lock (candidates) candidates.Add(url);
                    }
                }
                catch (Exception) when (!cancel.IsCancellationRequested)
                {
                    // One list being down is fine; the others carry on.
                }
            })).ConfigureAwait(false);
            List<string> todo;
            lock (_gate)
            {
                _candidates = candidates.Count;
                todo = candidates.Where(c => !_live.ContainsKey(c) && !_dead.Contains(c)).ToList();
            }
            if (todo.Count == 0 && FreshCount == 0)
                LastError = "The public proxy lists could not be downloaded.";
            Random.Shared.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(todo));
            await CheckMany(todo, Target, budget, cancel).ConfigureAwait(false);
            if (FreshCount < Target && LastError.Length == 0)
                LastError = "Only " + FreshCount + " of the " + _checkedRun + " proxies tested this round work. Free proxies die quickly; the app keeps looking by itself.";
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            try { await Describe(cancel).ConfigureAwait(false); } catch (Exception) { }
            Checking = false;
            LastCheck = DateTime.UtcNow;
            Save();
        }
    }

    // Looks up who owns each exit address and what kind of network it is (datacenter, home connection, mobile).
    // One request for up to 100 addresses to ip-api.com; only the proxies' public exit addresses are sent.
    async Task Describe(CancellationToken cancel)
    {
        List<Item> unknown;
        lock (_gate) unknown = _live.Values.Where(i => i.Kind.Length == 0 && i.ExitIp.Length > 0).Take(100).ToList();
        if (unknown.Count == 0)
            return;
        var body = JsonSerializer.Serialize(unknown.Select(i => i.ExitIp).Distinct().ToList());
        using var req = new HttpRequestMessage(HttpMethod.Post, "http://ip-api.com/batch?fields=query,status,countryCode,isp,hosting,mobile")
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
        };
        using var res = await Direct.SendAsync(req, cancel).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode)
            return;
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(cancel).ConfigureAwait(false));
        lock (_gate)
        {
            foreach (var row in doc.RootElement.EnumerateArray())
            {
                if (!row.TryGetProperty("status", out var st) || st.GetString() != "success")
                    continue;
                var ip = row.GetProperty("query").GetString();
                foreach (var item in _live.Values.Where(i => i.ExitIp == ip))
                {
                    item.Isp = row.TryGetProperty("isp", out var isp) ? isp.GetString() ?? "" : "";
                    if (item.Country.Length == 0 && row.TryGetProperty("countryCode", out var cc))
                        item.Country = cc.GetString() ?? "";
                    item.Kind = row.TryGetProperty("mobile", out var mob) && mob.ValueKind == JsonValueKind.True ? "mobile"
                        : row.TryGetProperty("hosting", out var host) && host.ValueKind == JsonValueKind.True ? "datacenter" : "residential";
                }
            }
        }
    }

    // Tests candidates 160 at a time. Stops early once `enough` fresh proxies are known or eight minutes have passed.
    async Task CheckMany(IEnumerable<string> urls, int enough, Stopwatch budget, CancellationToken cancel)
    {
        using var slots = new SemaphoreSlim(160);
        var running = new ConcurrentBag<Task>();
        foreach (var url in urls)
        {
            if (cancel.IsCancellationRequested || budget.Elapsed > TimeSpan.FromMinutes(8) || FreshCount >= enough)
                break;
            await slots.WaitAsync(cancel).ConfigureAwait(false);
            running.Add(Task.Run(async () =>
            {
                try
                {
                    var item = await Test(url, DirectIp, cancel).ConfigureAwait(false);
                    lock (_gate)
                    {
                        _checkedRun++;
                        if (item != null)
                        {
                            if (_live.TryGetValue(url, out var old))
                            {
                                item.Successes = old.Successes + 1;
                                item.Isp = old.Isp;
                                item.Kind = old.Kind;
                                item.Mine = old.Mine;
                            }
                            _live[url] = item;
                            _dead.Remove(url);
                            _foundRun++;
                        }
                        else
                        {
                            Drop(url);
                        }
                    }
                }
                finally
                {
                    slots.Release();
                }
            }, cancel));
        }
        try { await Task.WhenAll(running).ConfigureAwait(false); }
        catch (OperationCanceledException) { }
    }

    // A proxy works when an HTTPS request through it comes back with an address that is not ours.
    public static async Task<Item?> Test(string url, string directIp, CancellationToken cancel)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return null;
        try
        {
            using var client = Client(url, TimeSpan.FromSeconds(6));
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(TimeSpan.FromSeconds(8));
            var watch = Stopwatch.StartNew();
            var body = (await client.GetStringAsync(CheckUrl, limit.Token).ConfigureAwait(false)).Trim();
            if (!IPAddress.TryParse(body, out _) || (directIp.Length > 0 && body == directIp))
                return null;    // not an address, or the proxy passed our own address straight through
            // Many free proxies answer once and then stall. A second request, to a different site, has to work too.
            using var second = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            second.CancelAfter(TimeSpan.FromSeconds(8));
            var trace = await client.GetStringAsync(ConfirmUrl, second.Token).ConfigureAwait(false);
            if (!trace.Contains("ip=", StringComparison.Ordinal) || (directIp.Length > 0 && trace.Contains("ip=" + directIp + "\n", StringComparison.Ordinal)))
                return null;
            // The same reply says which country the traffic comes out in.
            var country = "";
            foreach (var line in trace.Split('\n'))
                if (line.StartsWith("loc=", StringComparison.Ordinal))
                    country = line[4..].Trim();
            return new Item
            {
                Url = url,
                Protocol = uri.Scheme,
                Host = uri.Host,
                Port = uri.Port,
                LatencyMs = (int)watch.ElapsedMilliseconds,
                ExitIp = body,
                LastOk = DateTime.UtcNow,
                Successes = 1,
                Country = country,
            };
        }
        catch (Exception)
        {
            return null;
        }
    }

    // An HttpClient that sends everything through the given proxy. Credentials in the URL are honoured.
    public static HttpClient Client(string proxyUrl, TimeSpan connectTimeout)
    {
        var uri = new Uri(proxyUrl);
        var proxy = new WebProxy(uri.Scheme + "://" + uri.Host + ":" + uri.Port);
        if (uri.UserInfo.Length > 0)
        {
            var parts = uri.UserInfo.Split(':', 2);
            proxy.Credentials = new NetworkCredential(Uri.UnescapeDataString(parts[0]), parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : "");
        }
        return Offline.Client(Timeout.InfiniteTimeSpan, new SocketsHttpHandler
        {
            Proxy = proxy,
            UseProxy = true,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = connectTimeout,
        });
    }

    static string? Normalise(string line, string defaultProtocol)
    {
        line = line.Trim();
        if (line.Length < 9 || line.StartsWith('#'))
            return null;
        var scheme = defaultProtocol.Length > 0 ? defaultProtocol : "http";
        var at = line.IndexOf("://", StringComparison.Ordinal);
        if (at > 0)
        {
            scheme = line[..at].ToLowerInvariant();
            line = line[(at + 3)..];
        }
        if (scheme == "https")
            scheme = "http";
        if (scheme is not ("http" or "socks4" or "socks5"))
            return null;
        var colon = line.LastIndexOf(':');
        if (colon <= 0 || !int.TryParse(line[(colon + 1)..].Trim('/'), out var port) || port is <= 0 or > 65535)
            return null;
        var host = line[..colon];
        return IPAddress.TryParse(host, out _) ? scheme + "://" + host + ":" + port : null;
    }

    // Takes a proxy that failed out of use. One the user added is paid for or run by them, so it gets three chances in a row.
    void Drop(string url)
    {
        if (_live.TryGetValue(url, out var item) && item.Mine && ++item.Misses < 3)
        {
            item.LastOk = DateTime.MinValue;
            return;
        }
        _live.Remove(url);
        _dead.Add(url);
    }

    public DateTime LastCheck { get; private set; }

    public void Remove(string url)
    {
        lock (_gate) _live.Remove(url);
        Save();
    }

    // Reads one pasted line in any of the usual shapes and returns the addresses to try, best guess first:
    //   type://host:port   type://user:pass@host:port   host:port   user:pass@host:port   host:port:user:pass   user:pass:host:port
    // With no type written, HTTP, SOCKS5 and SOCKS4 are all tried.
    public static List<string> Read(string line)
    {
        var none = new List<string>();
        line = line.Trim().Trim(',', ';', '"', '\'');
        if (line.Length == 0 || line.StartsWith('#'))
            return none;
        string[] types = ["http", "socks5", "socks4", "https"];
        var at = line.IndexOf("://", StringComparison.Ordinal);
        if (at > 0)
        {
            types = line[..at].ToLowerInvariant() switch
            {
                "http" => ["http"],
                "https" => ["http", "https"],       // usually means "an HTTP proxy for https sites"; sometimes a proxy spoken to over TLS
                "socks5" or "socks5h" or "socks" => ["socks5"],
                "socks4" => ["socks4"],
                "socks4a" => ["socks4a"],
                _ => [],
            };
            line = line[(at + 3)..];
        }
        line = line.Split('/', '?', ' ', '\t')[0];
        static bool Port(string s) => int.TryParse(s, out var p) && p is > 0 and <= 65535;
        static bool Host(string s) => s.Length > 0 && Uri.CheckHostName(s) is UriHostNameType.IPv4 or UriHostNameType.Dns && (s.Contains('.') || s == "localhost");
        string host, port, user = "", pass = "";
        var sign = line.LastIndexOf('@');
        if (sign > 0)
        {
            var login = line[..sign].Split(':', 2);
            user = Uri.UnescapeDataString(login[0]);
            pass = login.Length > 1 ? Uri.UnescapeDataString(login[1]) : "";
            var end = line[(sign + 1)..].Split(':');
            if (end.Length != 2) return none;
            (host, port) = (end[0], end[1]);
        }
        else
        {
            var p = line.Split(':');
            if (p.Length == 2) (host, port) = (p[0], p[1]);
            else if (p.Length == 4 && Host(p[0]) && Port(p[1])) (host, port, user, pass) = (p[0], p[1], p[2], p[3]);
            else if (p.Length == 4) (user, pass, host, port) = (p[0], p[1], p[2], p[3]);
            else return none;
        }
        if (!Host(host) || !Port(port))
            return none;
        var sender = user.Length > 0 ? Uri.EscapeDataString(user) + ":" + Uri.EscapeDataString(pass) + "@" : "";
        return types.Select(t => t + "://" + sender + host + ":" + int.Parse(port)).ToList();
    }

    // Tests every pasted proxy for real and keeps only the ones that work. Says how each line went.
    public async Task<(int Added, List<string> Failed, List<string> Unreadable)> Add(string text, Action<int, int> progress, CancellationToken cancel)
    {
        var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).Distinct().Take(5000).ToList();
        var unreadable = lines.Where(l => Read(l).Count == 0).ToList();
        var todo = lines.Where(l => Read(l).Count > 0).ToList();
        if (DirectIp.Length == 0)
            try { DirectIp = (await Direct.GetStringAsync(CheckUrl, cancel).ConfigureAwait(false)).Trim(); } catch (Exception) when (!cancel.IsCancellationRequested) { }
        if (DirectIp.Length == 0)
            throw new HttpRequestException("There is no internet connection, so nothing could be tested.");
        int done = 0, added = 0;
        var failed = new List<string>();
        using var slots = new SemaphoreSlim(60);
        await Task.WhenAll(todo.Select(async line =>
        {
            await slots.WaitAsync(cancel).ConfigureAwait(false);
            try
            {
                Item? good = null;
                foreach (var url in Read(line))
                    if ((good = await Test(url, DirectIp, cancel).ConfigureAwait(false)) != null)
                        break;
                lock (_gate)
                {
                    Load();
                    if (good != null)
                    {
                        good.Mine = true;
                        _live[good.Url] = good;
                        _dead.Remove(good.Url);
                        added++;
                    }
                    else
                        failed.Add(line);
                    done++;
                }
                progress(done, todo.Count);
            }
            finally { slots.Release(); }
        })).ConfigureAwait(false);
        try { await Describe(cancel).ConfigureAwait(false); } catch (Exception) { }
        Save();
        return (added, failed, unreadable);
    }

    // A working proxy to try next: faster and longer-proven ones are favoured, the ones already tried are skipped.
    public Item? Pick(ICollection<string> tried, string country = "")
    {
        lock (_gate)
        {
            Load();
            var cutoff = DateTime.UtcNow - Fresh;
            // Yours first, then the pool.
            var own = _live.Values.Where(i => i.Mine && i.LastOk > cutoff && !tried.Contains(i.Url)
                && (country.Length == 0 || i.Country.Equals(country, StringComparison.OrdinalIgnoreCase))).OrderBy(i => i.LatencyMs).FirstOrDefault();
            if (own != null)
                return own;
            var usable = _live.Values.Where(i => i.LastOk > cutoff && !tried.Contains(i.Url)
                && (country.Length == 0 || i.Country.Equals(country, StringComparison.OrdinalIgnoreCase))).ToList();
            if (usable.Count == 0)
                return null;
            var weights = usable.Select(i => Math.Max(1.0, 6000.0 - Math.Min(i.LatencyMs, 5500)) * (1 + Math.Min(i.Successes, 5) * 0.3)).ToList();
            var roll = Random.Shared.NextDouble() * weights.Sum();
            for (var i = 0; i < usable.Count; i++)
            {
                roll -= weights[i];
                if (roll <= 0)
                    return usable[i];
            }
            return usable[^1];
        }
    }

    public void Report(string url, bool ok)
    {
        lock (_gate)
        {
            if (!_live.TryGetValue(url, out var item))
                return;
            if (ok)
            {
                item.LastOk = DateTime.UtcNow;
                item.Misses = 0;
                item.Successes++;
            }
            else
            {
                Drop(url);
            }
        }
        if (!ok)
            EnsureFilling();    // one down: keep the pool at strength
    }
}
