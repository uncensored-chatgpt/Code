using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace NoFilterGPT.Code.Services;

// Decides how a page is reached, per site, and remembers what worked:
//   1. directly, trying again by itself when the connection drops or the site has a hiccup;
//   2. when the site refuses this address or cannot be reached from here: through the proxies, one after the other;
//   3. when the site only lets people in (a "prove you are human" page): not at all. Every proxy gets the same page, so the
//      app says so at once and names ways that do work, instead of burning ten proxies on it.
public static class WebRouter
{
    sealed record Route(string Proxy, bool HumansOnly, DateTime Until);
    static readonly ConcurrentDictionary<string, Route> Routes = new(StringComparer.OrdinalIgnoreCase);
    static readonly TimeSpan Memory = TimeSpan.FromMinutes(30);

    public sealed class HumansOnlyException(string host) : Exception(
        host + " only lets people in: it answers every program with a \"prove you are human\" page, through a proxy as well. Do not try this site again. "
        + "For stock videos, photos or illustrations use find_media. If the user needs exactly this site, open it with the browser tool, where the user can answer the question. For anything else search for another source, or look for the site's official API or download page.");

    static Route? Known(string host) => Routes.TryGetValue(host, out var r) && r.Until > DateTime.UtcNow ? r : null;
    static void Remember(string host, string proxy, bool humansOnly = false) => Routes[host] = new(proxy, humansOnly, DateTime.UtcNow + Memory);
    public static void Forget(string host) => Routes.TryRemove(host, out _);
    public static string RememberedProxy(string host) => Known(host)?.Proxy ?? "";

    // Cloudflare says it in a header; the others are known by the page they send.
    public static bool IsHumanCheck(HttpResponseMessage res) =>
        (res.Headers.TryGetValues("cf-mitigated", out var v) && v.Any(x => x.Contains("challenge", StringComparison.OrdinalIgnoreCase)))
        || (res.StatusCode == HttpStatusCode.Forbidden && (res.Headers.Contains("x-datadome") || res.Headers.Contains("x-px-block")));

    public static void ThrowIfHumansOnly(Uri uri, HttpResponseMessage res)
    {
        if (!IsHumanCheck(res))
            return;
        Remember(uri.Host, "", humansOnly: true);
        res.Dispose();
        throw new HumansOnlyException(uri.Host);
    }

    // Own machine and home network: never through somebody else's computer.
    public static bool IsPublic(Uri uri)
    {
        if (uri.IsLoopback || uri.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) || !uri.Host.Contains('.') && uri.HostNameType == UriHostNameType.Dns)
            return false;
        if (!IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip))
            return true;
        if (ip.AddressFamily != AddressFamily.InterNetwork)
            return !(ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal || IPAddress.IsLoopback(ip));
        var b = ip.GetAddressBytes();
        return !(b[0] is 0 or 10 or 127 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254 || b[0] == 100 && b[1] is >= 64 and <= 127);
    }

    // The ordinary way to open a page. Returns the answer, what to tell the model about the way taken, and the client to dispose.
    public static async Task<(HttpResponseMessage Response, string Via, HttpClient? Owner)> Open(
        Uri uri, Func<HttpRequestMessage> request, HttpClient direct, bool mayUseProxies, CancellationToken cancel)
    {
        var known = Known(uri.Host);
        if (known?.HumansOnly == true)
            throw new HumansOnlyException(uri.Host);
        // Plain http would show the whole page to the proxy's owner, so only https goes through one unasked.
        mayUseProxies = mayUseProxies && uri.Scheme == "https" && IsPublic(uri);
        if (known is { Proxy.Length: > 0 } && mayUseProxies && await Through(uri, request, 1, cancel).ConfigureAwait(false) is { } again)
            return again;

        HttpResponseMessage? answer = null;
        Exception? trouble = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            answer?.Dispose();
            answer = null;
            trouble = null;
            try
            {
                using var first = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                first.CancelAfter(TimeSpan.FromSeconds(20));
                answer = await direct.SendAsync(request(), HttpCompletionOption.ResponseHeadersRead, first.Token).ConfigureAwait(false);
            }
            catch (HttpRequestException ex)
            {
                trouble = ex;
                // The name does not exist or nothing listens there: trying again changes nothing.
                if (!IsPublic(uri) || ex.HttpRequestError == HttpRequestError.NameResolutionError)
                    throw;
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { trouble = new HttpRequestException(uri.Host + " did not answer within 20 seconds"); }
            if (answer != null)
            {
                ThrowIfHumansOnly(uri, answer);
                var code = (int)answer.StatusCode;
                if (code == 429)
                {
                    // Too many requests: the site says how long to wait. Waiting is the answer, not another address.
                    var wait = answer.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(4);
                    if (attempt == 2 || wait > TimeSpan.FromSeconds(20))
                        return (answer, "", null);
                    await Task.Delay(wait, cancel).ConfigureAwait(false);
                    continue;
                }
                if (code is not (500 or 502 or 503 or 504))
                    break;
            }
            if (attempt < 2)
                await Task.Delay(TimeSpan.FromMilliseconds(700 * (attempt + 1)), cancel).ConfigureAwait(false);
        }
        if (answer != null && (int)answer.StatusCode is not (403 or 451))
            return (answer, "", null);
        // Refused here, or not reachable from here: another address may be let in.
        if (mayUseProxies && await Through(uri, request, 5, cancel).ConfigureAwait(false) is { } other)
        {
            answer?.Dispose();
            return other;
        }
        if (answer != null)
            return (answer, "", null);
        throw trouble ?? new HttpRequestException(uri.Host + " could not be reached");
    }

    // Tries working proxies until one brings a real answer; null when none did.
    static async Task<(HttpResponseMessage, string, HttpClient?)?> Through(Uri uri, Func<HttpRequestMessage> request, int tries, CancellationToken cancel)
    {
        var pool = ProxyPool.Instance;
        var tried = new List<string>();
        var first = RememberedProxy(uri.Host);
        for (var i = 0; i < tries; i++)
        {
            ProxyPool.Item? pick = null;
            if (i == 0 && first.Length > 0)
                pick = pool.Rows(500).FirstOrDefault(r => r.Url == first);
            pick ??= pool.Pick(tried);
            if (pick == null)
                return null;
            tried.Add(pick.Url);
            var client = ProxyPool.Client(pick.Url, TimeSpan.FromSeconds(7));
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                limit.CancelAfter(TimeSpan.FromSeconds(12));
                var res = await client.SendAsync(request(), HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
                ThrowIfHumansOnly(uri, res);
                if ((int)res.StatusCode is 403 or 407 or 429 or 451 or >= 500)
                {
                    res.Dispose();
                    client.Dispose();
                    continue;
                }
                pool.Report(pick.Url, true);
                Remember(uri.Host, pick.Url);
                return (res, pick.Via + "(this site refused the direct way) ", client);
            }
            catch (HumansOnlyException)
            {
                client.Dispose();
                throw;
            }
            catch (Exception) when (!cancel.IsCancellationRequested)
            {
                client.Dispose();
                pool.Report(pick.Url, false);
            }
        }
        Forget(uri.Host);
        return null;
    }

    // ---------------------------------------------------------------- an address for scripts

    static string _address = "";
    static string _token = "";
    static readonly object Gate = new();

    // A small proxy on this PC for scripts the agent runs (Python, Node, curl). Scripts use one fixed address; behind it every
    // connection goes out through a proxy that works right now, and a dead one is replaced without the script noticing.
    public static string ScriptProxy()
    {
        lock (Gate)
        {
            if (_address.Length > 0)
                return _address;
            try
            {
                _token = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
                var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                // The name and password keep other programs and web pages on this PC from using it.
                _address = "http://agent:" + _token + "@127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
                _ = Task.Run(async () =>
                {
                    while (true)
                    {
                        TcpClient client;
                        try { client = await listener.AcceptTcpClientAsync().ConfigureAwait(false); }
                        catch (Exception) { await Task.Delay(500).ConfigureAwait(false); continue; }
                        _ = Task.Run(() => Serve(client));
                    }
                });
            }
            catch (SocketException) { return ""; }
            return _address;
        }
    }

    static async Task Serve(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.NoDelay = true;
                var stream = client.GetStream();
                using var slow = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                var head = await ReadHead(stream, slow.Token).ConfigureAwait(false);
                var lines = head.Split("\r\n");
                var parts = lines[0].Split(' ');
                async Task Say(string status, string text, string extra = "") =>
                    await stream.WriteAsync(Encoding.UTF8.GetBytes("HTTP/1.1 " + status + "\r\n" + extra + "Content-Type: text/plain\r\nContent-Length: " + Encoding.UTF8.GetByteCount(text) + "\r\nConnection: close\r\n\r\n" + text)).ConfigureAwait(false);
                var expected = "Basic " + Convert.ToBase64String(Encoding.ASCII.GetBytes("agent:" + _token));
                if (!lines.Any(l => l.StartsWith("Proxy-Authorization:", StringComparison.OrdinalIgnoreCase) && l[(l.IndexOf(':') + 1)..].Trim() == expected))
                {
                    await Say("407 Proxy Authentication Required", "name and password needed", "Proxy-Authenticate: Basic realm=\"agent\"\r\n").ConfigureAwait(false);
                    return;
                }
                if (parts.Length < 2 || parts[0] != "CONNECT")
                {
                    await Say("501 Not Implemented", "Only https addresses go through this proxy.").ConfigureAwait(false);
                    return;
                }
                var colon = parts[1].LastIndexOf(':');
                if (colon <= 0 || !int.TryParse(parts[1][(colon + 1)..], out var port) || !Uri.TryCreate("https://" + parts[1], UriKind.Absolute, out var target) || !IsPublic(target))
                {
                    await Say("403 Forbidden", "This address is on your own network; open it without a proxy.").ConfigureAwait(false);
                    return;
                }
                // Say yes first and keep the script's opening message. Many proxies accept a connection and then go dead, so one
                // only counts once the site has answered that message; until then the next proxy gets the same one.
                await stream.WriteAsync("HTTP/1.1 200 Connection established\r\n\r\n"u8.ToArray()).ConfigureAwait(false);
                var hello = await ReadHello(stream, slow.Token).ConfigureAwait(false);
                var (tunnel, answer) = await Tunnel(target.Host, port, hello).ConfigureAwait(false);
                if (tunnel == null)
                    return;
                using var _ = tunnel;
                await stream.WriteAsync(answer).ConfigureAwait(false);
                var far = tunnel.GetStream();
                await Task.WhenAny(stream.CopyToAsync(far), far.CopyToAsync(stream)).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The script or the proxy hung up.
            }
        }
    }

    static async Task<string> ReadHead(NetworkStream stream, CancellationToken cancel)
    {
        var buffer = new byte[1];
        var head = new MemoryStream();
        while (head.Length < 16384)
        {
            if (await stream.ReadAsync(buffer, cancel).ConfigureAwait(false) == 0)
                throw new IOException("closed");
            head.WriteByte(buffer[0]);
            if (buffer[0] == '\n' && head.Length >= 4)
            {
                var b = head.GetBuffer();
                var n = (int)head.Length;
                if (b[n - 2] == '\r' && b[n - 3] == '\n' && b[n - 4] == '\r')
                    return Encoding.Latin1.GetString(b, 0, n - 4);
            }
        }
        throw new IOException("too long");
    }

    // The first message of a secure connection, whole: its length is in bytes 4 and 5.
    static async Task<byte[]> ReadHello(NetworkStream stream, CancellationToken cancel)
    {
        var head = new byte[5];
        await stream.ReadExactlyAsync(head, cancel).ConfigureAwait(false);
        if (head[0] != 0x16)
            throw new IOException("not a secure connection");
        var rest = new byte[head[3] << 8 | head[4]];
        await stream.ReadExactlyAsync(rest, cancel).ConfigureAwait(false);
        return [.. head, .. rest];
    }

    // The user's own proxy when it did not answer at all: left out for a minute, or every connection would wait for it again.
    static (string Proxy, DateTime Until) _ownGone;

    // The user's own proxy first (two tries), then up to eight from the pool; the one that worked for this site before goes
    // first there. Returns the site's first answer too.
    static async Task<(TcpClient? Tunnel, byte[] Answer)> Tunnel(string host, int port, byte[] hello)
    {
        if (Offline.On)
            return (null, []);
        var pool = ProxyPool.Instance;
        var own = pool.OwnProxy.Trim();
        var gone = _ownGone;
        if (own.Length > 0 && (gone.Proxy != own || gone.Until < DateTime.UtcNow)
            && Uri.TryCreate(own.Contains("://", StringComparison.Ordinal) ? own : "http://" + own, UriKind.Absolute, out var mine) && mine.Scheme != "https")
        {
            var reached = false;
            for (var i = 0; i < 2; i++)
            {
                var got = await Through(mine, host, port, hello).ConfigureAwait(false);
                if (got.Tunnel != null)
                    return (got.Tunnel, got.Answer);
                reached |= got.Reached;
            }
            if (!reached)
                _ownGone = (own, DateTime.UtcNow.AddMinutes(1));
        }
        await pool.WaitForAny(TimeSpan.FromSeconds(20), CancellationToken.None).ConfigureAwait(false);
        var tried = new List<string>();
        var first = RememberedProxy(host);
        for (var i = 0; i < 8; i++)
        {
            var pick = (i == 0 && first.Length > 0 ? pool.Rows(500).FirstOrDefault(r => r.Url == first) : null) ?? pool.Pick(tried);
            if (pick == null)
                break;
            tried.Add(pick.Url);
            if (pick.Protocol == "https")
                continue;       // spoken to over TLS; the app's own fetches can use those
            var (tunnel, answer, _) = await Through(new Uri(pick.Url), host, port, hello).ConfigureAwait(false);
            pool.Report(pick.Url, tunnel != null);
            if (tunnel != null)
            {
                Remember(host, pick.Url);
                return (tunnel, answer);
            }
        }
        Forget(host);
        return (null, []);
    }

    // One proxy, at most 8 seconds. It only counts when the site itself answers. Reached = the proxy at least said something.
    static async Task<(TcpClient? Tunnel, byte[] Answer, bool Reached)> Through(Uri proxy, string host, int port, byte[] hello)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var tcp = new TcpClient { NoDelay = true };
        var reached = false;
        try
        {
            await tcp.ConnectAsync(proxy.Host, proxy.Port, limit.Token).ConfigureAwait(false);
            var open = await Handshake(tcp.GetStream(), proxy, host, port, limit.Token).ConfigureAwait(false);
            reached = true;
            if (open)
            {
                var s = tcp.GetStream();
                await s.WriteAsync(hello, limit.Token).ConfigureAwait(false);
                var buffer = new byte[16384];
                var n = await s.ReadAsync(buffer, limit.Token).ConfigureAwait(false);
                // 0x16 = the site carries on with the secure connection.
                if (n > 0 && buffer[0] == 0x16)
                    return (tcp, buffer[..n], true);
            }
        }
        catch (Exception) { }
        tcp.Dispose();
        return (null, [], reached);
    }

    static async Task<bool> Handshake(NetworkStream s, Uri proxy, string host, int port, CancellationToken cancel)
    {
        var login = proxy.UserInfo.Split(':', 2);
        var user = login[0].Length > 0 ? Encoding.UTF8.GetBytes(Uri.UnescapeDataString(login[0])) : [];
        var pass = login.Length > 1 ? Encoding.UTF8.GetBytes(Uri.UnescapeDataString(login[1])) : [];
        byte[] p = [(byte)(port >> 8), (byte)port];
        async Task<byte[]> Read(int n)
        {
            var b = new byte[n];
            await s.ReadExactlyAsync(b, cancel).ConfigureAwait(false);
            return b;
        }
        switch (proxy.Scheme)
        {
            case "http":
                var auth = user.Length > 0 ? "Proxy-Authorization: Basic " + Convert.ToBase64String([.. user, (byte)':', .. pass]) + "\r\n" : "";
                await s.WriteAsync(Encoding.ASCII.GetBytes("CONNECT " + host + ":" + port + " HTTP/1.1\r\nHost: " + host + ":" + port + "\r\n" + auth + "\r\n"), cancel).ConfigureAwait(false);
                var answer = await ReadHead(s, cancel).ConfigureAwait(false);
                return answer.StartsWith("HTTP/1.", StringComparison.Ordinal) && answer.Length > 12 && answer[9..12] == "200";
            case "socks4" or "socks4a":
                // SOCKS4a: the proxy looks the name up. Plain SOCKS4 needs the address.
                byte[] ip = [0, 0, 0, 1];
                byte[] name = [.. Encoding.ASCII.GetBytes(host), 0];
                if (proxy.Scheme == "socks4")
                {
                    ip = (await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, cancel).ConfigureAwait(false))[0].GetAddressBytes();
                    name = [];
                }
                await s.WriteAsync((byte[])[4, 1, .. p, .. ip, .. user, 0, .. name], cancel).ConfigureAwait(false);
                return (await Read(8).ConfigureAwait(false))[1] == 0x5a;
            case "socks5":
                await s.WriteAsync(user.Length > 0 ? (byte[])[5, 2, 0, 2] : [5, 1, 0], cancel).ConfigureAwait(false);
                var hello = await Read(2).ConfigureAwait(false);
                if (hello[0] != 5 || hello[1] == 0xff)
                    return false;
                if (hello[1] == 2)
                {
                    await s.WriteAsync((byte[])[1, (byte)user.Length, .. user, (byte)pass.Length, .. pass], cancel).ConfigureAwait(false);
                    if ((await Read(2).ConfigureAwait(false))[1] != 0)
                        return false;
                }
                var site = Encoding.ASCII.GetBytes(host);
                await s.WriteAsync((byte[])[5, 1, 0, 3, (byte)site.Length, .. site, .. p], cancel).ConfigureAwait(false);
                var reply = await Read(4).ConfigureAwait(false);
                if (reply[1] != 0)
                    return false;
                await Read((reply[3] switch { 1 => 4, 4 => 16, _ => (await Read(1).ConfigureAwait(false))[0] }) + 2).ConfigureAwait(false);
                return true;
        }
        return false;
    }
}
