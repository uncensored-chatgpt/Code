using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace NoFilterGPT.Code.Services;

// Tiny static file server for previewing sites the agent builds.
// Serves one folder on 127.0.0.1 only, GET/HEAD only, no directory listing outside the root.
public sealed class PreviewServer : IDisposable
{
    readonly TcpListener _listener;
    readonly CancellationTokenSource _stop = new();
    readonly string _rootNoSep;

    public string Root { get; }
    public int Port { get; }
    public string Url => "http://127.0.0.1:" + Port + "/";

    PreviewServer(string root)
    {
        _rootNoSep = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        Root = _rootNoSep + Path.DirectorySeparatorChar;
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptLoop);
    }

    public static PreviewServer Start(string root) => new(root);

    public bool Contains(string file)
    {
        var full = Path.GetFullPath(file);
        return full.StartsWith(Root, StringComparison.OrdinalIgnoreCase);
    }

    // URL of a file under the served root, e.g. http://127.0.0.1:5000/realistic.html
    public string UrlFor(string file)
    {
        var rel = Path.GetRelativePath(_rootNoSep, Path.GetFullPath(file));
        var parts = rel.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString);
        return Url + string.Join("/", parts);
    }

    // Every .html/.htm file in the workspace (up to 3 levels down) with its last write time.
    public static Dictionary<string, DateTime> HtmlFiles(string workspace)
    {
        var result = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(workspace) || !Directory.Exists(workspace))
            return result;
        foreach (var dir in Walk(workspace, 0))
        {
            try
            {
                foreach (var f in Directory.EnumerateFiles(dir))
                {
                    var ext = Path.GetExtension(f);
                    if (ext.Equals(".html", StringComparison.OrdinalIgnoreCase) || ext.Equals(".htm", StringComparison.OrdinalIgnoreCase))
                        result[f] = File.GetLastWriteTimeUtc(f);
                }
            }
            catch (Exception) { }
        }
        return result;
    }

    public bool Serves(string folder) =>
        string.Equals(_rootNoSep, Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);

    async Task AcceptLoop()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false); }
            catch (Exception) { break; }
            _ = Task.Run(() => Handle(client));
        }
    }

    async Task Handle(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = 10000;
                client.SendTimeout = 10000;
                var stream = client.GetStream();
                var head = await ReadHead(stream).ConfigureAwait(false);
                if (head == null)
                    return;
                var first = head.Split("\r\n")[0].Split(' ');
                if (first.Length < 2)
                    return;
                var method = first[0];
                var isHead = method == "HEAD";
                if (method != "GET" && !isHead)
                {
                    await Write(stream, 405, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("method not allowed"), false).ConfigureAwait(false);
                    return;
                }
                if (!Ours(head))
                {
                    await Write(stream, 403, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("forbidden"), isHead).ConfigureAwait(false);
                    return;
                }
                var path = first[1].Split('?', '#')[0];
                path = Uri.UnescapeDataString(path).Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
                var full = Path.GetFullPath(Path.Combine(Root, path));
                var inside = full.Equals(_rootNoSep, StringComparison.OrdinalIgnoreCase)
                    || full.StartsWith(Root, StringComparison.OrdinalIgnoreCase);
                // A ":" would open the same file under another name, and the project's history is nothing a page needs. Read from the
                // full path, which has no short names (GIT~1) left in it.
                if (!inside || path.Contains(':') || Path.GetRelativePath(_rootNoSep, full).Split(Path.DirectorySeparatorChar).Any(p => p.TrimEnd('.', ' ').ToLowerInvariant() is ".git" or ".svn" or ".hg"))
                {
                    await Write(stream, 403, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("forbidden"), isHead).ConfigureAwait(false);
                    return;
                }
                if (Directory.Exists(full))
                    full = Path.Combine(full, "index.html");
                if (File.Exists(full) && Protected.Anywhere(full))
                {
                    // Keys and passwords: a page has no use for them, and a script on it could send them anywhere.
                    await Write(stream, 403, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("This file is protected."), isHead).ConfigureAwait(false);
                    return;
                }
                if (!File.Exists(full))
                {
                    var body = Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8><body style=\"background:#161616;color:#9ca3af;font-family:sans-serif\"><h3 style=\"color:#FF3860\">404</h3><p>" + WebUtility.HtmlEncode("/" + path.Replace('\\', '/')) + " is not in " + WebUtility.HtmlEncode(_rootNoSep) + "</p>");
                    await Write(stream, 404, "text/html; charset=utf-8", body, isHead).ConfigureAwait(false);
                    return;
                }
                byte[] bytes;
                using (var fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    bytes = new byte[fs.Length];
                    var read = 0;
                    while (read < bytes.Length)
                    {
                        var n = await fs.ReadAsync(bytes.AsMemory(read)).ConfigureAwait(false);
                        if (n == 0) break;
                        read += n;
                    }
                }
                await Write(stream, 200, Mime(full), bytes, isHead).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // A dropped preview connection is harmless.
            }
        }
    }

    // Only the previewed page itself reads its files. Any other website open in a browser on this PC knows this address
    // too: it may link here, but not fetch, and not reach it under a name of its own (Host).
    bool Ours(string head)
    {
        string Header(string name) => head.Split("\r\n").Skip(1).FirstOrDefault(l => l.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))?[(name.Length + 1)..].Trim() ?? "";
        string[] mine = ["127.0.0.1:" + Port, "localhost:" + Port];
        if (!mine.Contains(Header("Host"), StringComparer.OrdinalIgnoreCase))
            return false;
        if (Header("Origin") is { Length: > 0 } origin && !mine.Any(m => origin.Equals("http://" + m, StringComparison.OrdinalIgnoreCase)))
            return false;
        return Header("Sec-Fetch-Site") is "" or "none" or "same-origin" || Header("Sec-Fetch-Mode") == "navigate";
    }

    static async Task<string?> ReadHead(NetworkStream stream)
    {
        var buf = new byte[16384];
        var total = 0;
        while (total < buf.Length)
        {
            var n = await stream.ReadAsync(buf.AsMemory(total, buf.Length - total)).ConfigureAwait(false);
            if (n == 0)
                return total > 0 ? Encoding.ASCII.GetString(buf, 0, total) : null;
            total += n;
            var text = Encoding.ASCII.GetString(buf, 0, total);
            if (text.Contains("\r\n\r\n", StringComparison.Ordinal))
                return text;
        }
        return Encoding.ASCII.GetString(buf, 0, total);
    }

    // Offline mode: the page may load and call what is on this PC, nothing else.
    const string Local = "http://localhost:* http://127.0.0.1:* ws://localhost:* ws://127.0.0.1:*";
    const string OnlyNear = "default-src 'self' 'unsafe-inline' 'unsafe-eval' data: blob: " + Local + "; form-action 'self' " + Local + "; webrtc 'block'";

    static async Task Write(NetworkStream stream, int status, string type, byte[] body, bool headOnly)
    {
        var reason = status switch { 200 => "OK", 403 => "Forbidden", 404 => "Not Found", 405 => "Method Not Allowed", _ => "OK" };
        var header = "HTTP/1.1 " + status + " " + reason + "\r\n"
            + "Content-Type: " + type + "\r\n"
            + "Content-Length: " + body.Length + "\r\n"
            + "Cache-Control: no-store\r\n"
            + "Cross-Origin-Resource-Policy: same-origin\r\n"
            + "X-Content-Type-Options: nosniff\r\n"
            + (Offline.On ? "Content-Security-Policy: " + OnlyNear + "\r\n" : "")
            + "Connection: close\r\n\r\n";
        var hb = Encoding.ASCII.GetBytes(header);
        await stream.WriteAsync(hb).ConfigureAwait(false);
        if (!headOnly && body.Length > 0)
            await stream.WriteAsync(body).ConfigureAwait(false);
        await stream.FlushAsync().ConfigureAwait(false);
    }

    static string Mime(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".html" or ".htm" => "text/html; charset=utf-8",
        ".js" or ".mjs" or ".cjs" => "text/javascript; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".json" or ".map" => "application/json; charset=utf-8",
        ".txt" or ".md" => "text/plain; charset=utf-8",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".ico" => "image/x-icon",
        ".glb" => "model/gltf-binary",
        ".gltf" => "model/gltf+json",
        ".obj" => "text/plain; charset=utf-8",
        ".hdr" => "application/octet-stream",
        ".wasm" => "application/wasm",
        ".mp3" => "audio/mpeg",
        ".wav" => "audio/wav",
        ".ogg" => "audio/ogg",
        ".mp4" => "video/mp4",
        ".webm" => "video/webm",
        ".woff" => "font/woff",
        ".woff2" => "font/woff2",
        ".ttf" => "font/ttf",
        _ => "application/octet-stream",
    };

    // Finds the folder with an index.html that was touched most recently (workspace root or up to 3 levels down).
    public static string? FindSite(string workspace)
    {
        if (string.IsNullOrWhiteSpace(workspace) || !Directory.Exists(workspace))
            return null;
        string? best = null;
        var bestTime = DateTime.MinValue;
        foreach (var dir in Walk(workspace, 0))
        {
            if (!File.Exists(Path.Combine(dir, "index.html")))
                continue;
            var t = DateTime.MinValue;
            try
            {
                foreach (var f in Directory.EnumerateFiles(dir))
                {
                    var w = File.GetLastWriteTimeUtc(f);
                    if (w > t) t = w;
                }
            }
            catch (Exception) { }
            if (t > bestTime)
            {
                bestTime = t;
                best = dir;
            }
        }
        return best;
    }

    static IEnumerable<string> Walk(string dir, int depth)
    {
        yield return dir;
        if (depth >= 3)
            yield break;
        string[] subs = Array.Empty<string>();
        try { subs = Directory.GetDirectories(dir); }
        catch (Exception) { }
        foreach (var s in subs)
        {
            var name = Path.GetFileName(s);
            if (name.StartsWith('.') || name is "node_modules" or "bin" or "obj" or "__pycache__" or "venv")
                continue;
            foreach (var d in Walk(s, depth + 1))
                yield return d;
        }
    }

    public void Dispose()
    {
        try { _stop.Cancel(); } catch (Exception) { }
        try { _listener.Stop(); } catch (Exception) { }
    }
}
