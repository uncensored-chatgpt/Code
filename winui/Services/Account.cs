using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace NoFilterGPT.Code.Services;

// The user's NoFilterGPT account. They sign in on the website in their own browser; this app never sees a password.
// It gets a key of its own for this PC, which is used only with our server.
// The locks shown here are for convenience: the server checks the subscription on every request.
public static class Account
{
    static string Setting(string name, string normal) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v.TrimEnd('/') : normal;
    static string Site => Setting("NOFILTERGPT_SITE", "https://nofiltergpt.com");
    public static string Server => Setting("NOFILTERGPT_API", "https://api.nofiltergpt.com");
    static string Api => Server + "/api/code";
    public static string Page(string path) => Site + path;
    public static string NewsUrl => Site + "/changelog#code";
    public static string PlansUrl => Site + "/#pricing";
    public static string TokensUrl => Site + "/code-tokens";
    public static string ModelsUrl => Api + "/v1";

    public sealed record Pack(long Tokens, int Cents);
    // Free: this account is not charged for it.
    public sealed record Paid(string Model, double In, double Out, bool Free, string Name = "", int Context = 0, bool Sees = true, bool Tools = true, bool Off = false);

    sealed class Saved
    {
        public string Key { get; set; } = "";
        public string Email { get; set; } = "";
        public bool Pro { get; set; }
        public long Used { get; set; }
        public long Limit { get; set; }
        // Bought tokens still left, and the packs on sale.
        public long Extra { get; set; }
        public List<Pack> Packs { get; set; } = [];
        // Model names this account may use, as the server last said.
        public List<string> Allowed { get; set; } = [];
        // Every model name the server has, also those this account may not use.
        public List<string> Known { get; set; } = [];
        // May use other companies' cloud models with a key of their own. The server says which accounts can.
        public bool Others { get; set; }
        // Models that are paid from the balance: dollars per million tokens.
        public List<Paid> Paid { get; set; } = [];
    }

    // Connecting gets 8 seconds, so there is time left for the second address (Backup) when a firewall swallows the first.
    static readonly HttpClient Http = Offline.Client(TimeSpan.FromSeconds(20), new Backup(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(8) }));
    static readonly object Gate = new();
    static Saved? _saved;
    static string FilePath => Path.Combine(UiSettings.DirectoryPath, "account.dat");

    // Raised on any thread when someone signs in or out, or the plan or today's use changed.
    public static event Action? Changed;
    // Raised on any thread, once, when an account that was free has Pro now while the app is open.
    public static event Action? GotPro;

    static Saved Now
    {
        get
        {
            lock (Gate)
            {
                if (_saved != null)
                    return _saved;
                try
                {
                    if (File.Exists(FilePath))
                        _saved = JsonSerializer.Deserialize<Saved>(Protect(File.ReadAllBytes(FilePath), lockIt: false));
                }
                catch
                {
                    // Damaged, or copied from another PC: sign in again.
                }
                return _saved ??= new Saved();
            }
        }
    }

    public static bool SignedIn => Now.Key.Length > 0;
    public static string Key => Now.Key;
    public static string Email => Now.Email;
    public static bool Pro => Now.Pro;
    public static long Limit => Now.Limit;
    public static long Extra => Now.Extra;
    public static List<Pack> Packs => Now.Packs;
    public static bool Limited => Now.Limit > 0;
    public static double UsedShare => Now.Limit <= 0 ? 0 : (double)Now.Used / Now.Limit;
    public static int UsedPercent => Now.Limit <= 0 ? 0 : (int)Math.Min(100, Math.Ceiling(100.0 * Now.Used / Now.Limit));
    public static string Models => string.Join(",", Now.Allowed);
    public static bool Allows(string model) => Now.Allowed.Contains(model);
    public static string Known => string.Join(",", Now.Known);
    public static bool Others => Now.Others;
    // What a model costs this account, or null when it is part of the subscription.
    public static Paid? Price(string model) => Now.Paid.FirstOrDefault(p => p.Model == model);
    // "Alternative Cloud": other companies' models, paid from the balance. The server has the list, so it can change without a new app.
    public static List<Paid> Sold => Now.Paid;
    // Changes whenever a price does.
    public static string Prices => string.Join(",", Now.Paid.Select(p => p.Model + p.In + "/" + p.Out + p.Off));
    // A model that came later only shows while the server says it has it. A paid one needs an account to pay from.
    public static bool Offers(string model) => model == AppConfig.First || model != AppConfig.Retired && model != AppConfig.Hidden && SignedIn && Now.Known.Contains(model);

    // May this account use a model server at this address? Ours: the subscription is checked elsewhere. On this PC or the
    // home network: always. Anything else is somebody else's cloud.
    public static bool MayUse(string baseUrl) =>
        Others || IsOurs(baseUrl) || baseUrl == ModelsUrl || IsNear(baseUrl);

    public static bool IsNear(string baseUrl) => Uri.TryCreate(baseUrl, UriKind.Absolute, out var u) && !WebRouter.IsPublic(u);

    // NoFilterGPT's own models. They are reached with the key this PC got when the user signed in.
    public static bool IsOurs(string baseUrl) =>
        baseUrl.TrimEnd('/') == ModelsUrl || Uri.TryCreate(baseUrl, UriKind.Absolute, out var u) && u.Host.Equals("api.nofiltergpt.com", StringComparison.OrdinalIgnoreCase);

    static Saved Store(Saved next)
    {
        var was = Now;
        lock (Gate)
        {
            was = _saved ?? was;
            _saved = next;
            try
            {
                Directory.CreateDirectory(UiSettings.DirectoryPath);
                if (next.Key.Length == 0)
                    File.Delete(FilePath);
                else
                    File.WriteAllBytes(FilePath, Protect(JsonSerializer.SerializeToUtf8Bytes(next), lockIt: true));
            }
            catch (IOException)
            {
                // Still signed in until the app closes.
            }
        }
        Changed?.Invoke();
        return was;
    }

    static string Random(int bytes) => Url64(RandomNumberGenerator.GetBytes(bytes));
    static string Url64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    // Opens the website to sign in and waits for it to hand over a one-time code on this PC. Throws with a readable reason.
    // Signed in already (switching accounts): the old sign-in stays until the new one has worked, then it is switched off.
    public static async Task SignIn(Action<string>? open = null, CancellationToken cancel = default)
    {
        var before = Now.Key;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromMinutes(10));
        string verifier = Random(48), state = Random(24);
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var url = Site + "/code-connect?port=" + ((IPEndPoint)listener.LocalEndpoint).Port
                + "&challenge=" + Url64(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
                + "&state=" + state + "&device=" + Uri.EscapeDataString(Environment.MachineName);
            if (open != null)
                open(url);
            else
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            var code = await WaitForCode(listener, state, limit.Token).ConfigureAwait(false);
            HttpResponseMessage res;
            try
            {
                res = await Http.PostAsync(Api + "/exchange",
                    new StringContent(JsonSerializer.Serialize(new { code, verifier }), Encoding.UTF8, "application/json"), limit.Token).ConfigureAwait(false);
            }
            // Got the code from the browser, but our server would not answer: a firewall (company, school, Meraki) can block it.
            catch (Exception ex) when (ex is HttpRequestException or IOException or System.Net.Sockets.SocketException or TaskCanceledException or TimeoutException && !limit.IsCancellationRequested)
            {
                throw new InvalidOperationException(System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable()
                    ? LocalAgent.Blocked
                    : "You're not connected to the internet. Please check your connection and try again.");
            }
            using (res)
            {
            var text = await res.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
                throw new InvalidOperationException(AppConfig.ExtractError(text, (int)res.StatusCode));
            using var doc = JsonDocument.Parse(text);
            var next = new Saved { Key = doc.RootElement.GetProperty("key").GetString() ?? "", Email = Str(doc.RootElement, "email") };
            Store(next);
            if (before.Length > 0 && before != next.Key)
                _ = SwitchOff(before);
            }
        }
        finally { listener.Stop(); }
        await Refresh(cancel).ConfigureAwait(false);
    }

    static async Task<string> WaitForCode(TcpListener listener, string state, CancellationToken cancel)
    {
        while (true)
        {
            using var client = await listener.AcceptTcpClientAsync(cancel).ConfigureAwait(false);
            try
            {
                using var slow = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                slow.CancelAfter(TimeSpan.FromSeconds(5));      // a connection that says nothing must not block the real one
                var stream = client.GetStream();
                var buffer = new byte[4096];
                var got = 0;
                while (got < buffer.Length && !Encoding.ASCII.GetString(buffer, 0, got).Contains("\r\n"))
                {
                    var n = await stream.ReadAsync(buffer.AsMemory(got), slow.Token).ConfigureAwait(false);
                    if (n == 0)
                        break;
                    got += n;
                }
                var line = Encoding.ASCII.GetString(buffer, 0, got).Split("\r\n")[0].Split(' ');
                var query = line.Length > 1 && line[0] == "GET" && line[1].StartsWith("/?", StringComparison.Ordinal) ? line[1][2..] : "";
                var parts = query.Split('&').Select(p => p.Split('=', 2)).Where(p => p.Length == 2).GroupBy(p => p[0]).ToDictionary(g => g.Key, g => Uri.UnescapeDataString(g.First()[1]));
                var ok = parts.GetValueOrDefault("state") == state && parts.GetValueOrDefault("code") is { Length: 64 };
                var page = ok ? "<h1>You're signed in</h1><p>You can close this page and go back to NoFilterGPT Code.</p>" : "<h1>Nothing to see here</h1>";
                var html = "<!doctype html><meta charset=utf-8><title>NoFilterGPT Code</title><style>body{font:16px/1.6 'Segoe UI',sans-serif;background:#161616;color:#fff;display:grid;place-content:center;min-height:90vh;text-align:center}h1{font-size:28px;margin:0}p{color:#bbb}</style>"
                    // The one-time code is taken out of the address bar and the history.
                    + (ok ? "<script>history.replaceState(null,'','/')</script>" : "") + page;
                var body = Encoding.UTF8.GetBytes(html);
                await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 " + (ok ? "200 OK" : "404 Not Found") + "\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\nContent-Length: " + body.Length + "\r\n\r\n"), slow.Token).ConfigureAwait(false);
                await stream.WriteAsync(body, slow.Token).ConfigureAwait(false);
                client.Client.Shutdown(SocketShutdown.Send);
                if (ok)
                    return parts["code"];
            }
            catch (Exception ex) when (ex is IOException or SocketException || (ex is OperationCanceledException && !cancel.IsCancellationRequested))
            {
                // That connection broke off. Keep waiting for the real one.
            }
        }
    }

    // Asks the server for the plan and today's use. Offline, what was last known stays.
    public static async Task Refresh(CancellationToken cancel = default)
    {
        var before = Now;
        if (before.Key.Length == 0)
            return;
        _asked = DateTime.UtcNow;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, Api + "/me");
            // The version, and Windows or Mac: kept with the account. README "What it connects to" and the privacy page say so.
            req.Headers.UserAgent.ParseAdd($"NoFilterGPT-Code/{Updater.CurrentVersion} ({(OperatingSystem.IsMacOS() ? "mac" : "windows")})");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", before.Key);
            using var res = await Http.SendAsync(req, cancel).ConfigureAwait(false);
            if (res.StatusCode == HttpStatusCode.Unauthorized)
            {
                Forget(before.Key);
                return;
            }
            if (!res.IsSuccessStatusCode)
                return;
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(cancel).ConfigureAwait(false));
            var r = doc.RootElement;
            var next = new Saved
            {
                Key = before.Key,
                Email = Str(r, "email"),
                Pro = r.GetProperty("pro").GetBoolean(),
                Used = r.GetProperty("used").GetInt64(),
                Limit = r.GetProperty("limit").GetInt64(),
                Extra = r.TryGetProperty("extra", out var extra) ? extra.GetInt64() : 0,
                Packs = r.TryGetProperty("packs", out var packs) ? packs.EnumerateArray().Select(p => new Pack(p.GetProperty("tokens").GetInt64(), p.GetProperty("cents").GetInt32())).ToList() : [],
                Paid = r.GetProperty("models").EnumerateArray().Where(m => m.TryGetProperty("price", out var p) && p.ValueKind == JsonValueKind.Object)
                    .Select(m => new Paid(Str(m, "id"), m.GetProperty("price").GetProperty("in").GetDouble(), m.GetProperty("price").GetProperty("out").GetDouble(),
                        m.TryGetProperty("free", out var free) && free.ValueKind == JsonValueKind.True, Str(m, "name"),
                        m.TryGetProperty("context", out var room) && room.TryGetInt32(out var tokens) ? tokens : 0,
                        !(m.TryGetProperty("sees", out var sees) && sees.ValueKind == JsonValueKind.False), !(m.TryGetProperty("tools", out var tools) && tools.ValueKind == JsonValueKind.False),
                        m.TryGetProperty("off", out var off) && off.ValueKind == JsonValueKind.True)).ToList(),
                Others = r.TryGetProperty("others", out var others) && others.ValueKind == JsonValueKind.True,
                Known = r.GetProperty("models").EnumerateArray().Select(m => Str(m, "id")).ToList(),
                Allowed = r.GetProperty("models").EnumerateArray().Where(m => m.GetProperty("allowed").GetBoolean()).Select(m => Str(m, "id")).ToList(),
            };
            if (Now.Key != before.Key)      // signed out meanwhile
                return;
            // Known is empty right after signing in, before the server has said anything about the plan.
            if (Store(next) is { Pro: false, Known.Count: > 0 } && next.Pro)
                GotPro?.Invoke();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
        }
    }

    static DateTime _asked;

    // A long task can use up a day's tokens by itself, so the use is looked up while it works as well, once a minute.
    // Between two steps, never during one: while a model answers, the server has the whole chat set aside as used.
    public static async Task LookUpUse(CancellationToken cancel)
    {
        if (!Limited || DateTime.UtcNow - _asked < TimeSpan.FromMinutes(1))
            return;
        using var soon = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        soon.CancelAfter(4000);
        await Refresh(soon.Token).ConfigureAwait(false);
    }

    // After a run: a moment later, when the server has counted the last answer (or the part that came before Stop).
    public static async Task RefreshSoon()
    {
        await Task.Delay(1500).ConfigureAwait(false);
        await Refresh().ConfigureAwait(false);
    }

    // The window came to the front: whoever just subscribed in the browser or on a phone sees it here, without starting the app again.
    public static void LookAgain()
    {
        if (SignedIn && !Offline.On && DateTime.UtcNow - _asked > (Pro ? TimeSpan.FromMinutes(10) : TimeSpan.FromSeconds(15)))
            _ = Refresh();
    }

    static System.Threading.Timer? _waiting;
    static int _waitTicks, _waitGen;

    // A free account was sent to the plans on the website: asks now and then until it has Pro, for half an hour at most.
    // A plain timer, not an async loop, so it keeps ticking even while the window is hidden or the UI thread is busy.
    public static void AwaitPro()
    {
        if (!SignedIn || Pro)
            return;
        Interlocked.Exchange(ref _waiting, null)?.Dispose();
        _waitTicks = 0;
        var gen = ++_waitGen;
        System.Threading.Timer mine = null!;
        mine = new System.Threading.Timer(_ => Ask(), null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
        _waiting = mine;

        async void Ask()
        {
            if (gen != _waitGen)        // a newer wait replaced this one
                return;
            if (!SignedIn || Pro || ++_waitTicks > 200)        // ~30 min
            {
                StopWaiting();
                return;
            }
            try { await Refresh().ConfigureAwait(false); }
            catch { }
            if (_waitTicks == 30)       // after ~2 min, ease off to every 20 s
                mine.Change(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(20));
            if (Pro)
                StopWaiting();
        }
    }

    static void StopWaiting() => Interlocked.Exchange(ref _waiting, null)?.Dispose();

    // The server no longer knows this key: it was switched off on the website, or on another sign-in.
    public static void Forget(string key)
    {
        if (key.Length > 0 && Now.Key == key)
            Store(new Saved());
    }

    public static async Task SignOut()
    {
        var key = Now.Key;
        Store(new Saved());
        if (key.Length > 0)
            await SwitchOff(key).ConfigureAwait(false);
    }

    // Tells the server to stop taking this key.
    static async Task SwitchOff(string key)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, Api + "/signout");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var _ = await Http.SendAsync(req).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            // Offline: the key is gone from this PC, and can still be switched off on the website.
        }
    }

    static string Str(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    // Windows encrypts the file for this Windows user on this PC.
    [StructLayout(LayoutKind.Sequential)]
    struct Blob { public int Size; public IntPtr Data; }
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CryptProtectData(ref Blob input, string? name, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("crypt32.dll", SetLastError = true)]
    static extern bool CryptUnprotectData(ref Blob input, IntPtr name, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr memory);

    static byte[] Protect(byte[] data, bool lockIt)
    {
        var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var input = new Blob { Size = data.Length, Data = pin.AddrOfPinnedObject() };
            Blob output;
            const int noWindow = 1;
            if (!(lockIt ? CryptProtectData(ref input, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, noWindow, out output)
                         : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, noWindow, out output)))
                throw new CryptographicException(Marshal.GetLastWin32Error());
            var made = new byte[output.Size];
            Marshal.Copy(output.Data, made, 0, output.Size);
            LocalFree(output.Data);
            return made;
        }
        finally { pin.Free(); }
    }
}
