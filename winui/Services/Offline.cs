using System.Net.Http;
using System.Text.RegularExpressions;

namespace NoFilterGPT.Code.Services;

// Offline mode, switched on in Settings: the app uses only models and tools on this PC (or on the user's own network).
// Every request the app makes goes through Gate, so nothing has to remember to ask. What talks to the internet without
// an HttpClient (the community chat, proxies, git, the pages in its browsers) asks On or Near itself.
public static partial class Offline
{
    static UiSettings? _settings;
    static CancellationTokenSource _open = new();
    static readonly object Lock = new();

    public static bool On { get; private set; }
    public static event Action? Changed;

    public static void Start(UiSettings settings)
    {
        _settings = settings;
        On = settings.Offline;
    }

    public static void Switch(bool on)
    {
        if (On == on || _settings == null)
            return;
        On = _settings.Offline = on;
        _settings.Save();
        lock (Lock)
        {
            if (on)
                _open.Cancel();                 // what is being asked for right now
            else
                _open = new();
        }
        Changed?.Invoke();
    }

    /// An address on this PC or on the user's own network.
    public static bool Near(Uri address) => !WebRouter.IsPublic(address)
        || address.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) || address.Host.EndsWith(".test", StringComparison.OrdinalIgnoreCase);

    public static bool Blocks(Uri? address) =>
        On && address is { IsAbsoluteUri: true, Scheme: "http" or "https" or "ws" or "wss" or "ftp" } && !Near(address);

    public static string Sorry(string what) => what + " needs the internet, and offline mode is on.";

    public static HttpClient Client(TimeSpan timeout, HttpMessageHandler? inner = null) => new(new Gate(inner ?? new HttpClientHandler())) { Timeout = timeout };

    public sealed class Gate(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            if (request.RequestUri is not { } to || Near(to))
                return await base.SendAsync(request, cancel).ConfigureAwait(false);
            CancellationToken open;
            lock (Lock)
                open = _open.Token;
            if (On)
                throw new OfflineException();
            using var both = CancellationTokenSource.CreateLinkedTokenSource(cancel, open);
            try { return await base.SendAsync(request, both.Token).ConfigureAwait(false); }
            catch (Exception) when (On && !cancel.IsCancellationRequested) { throw new OfflineException(); }
        }
    }

    // Commands the agent runs. Programs that follow the usual proxy settings find no way out; pip and npm are told to not even try.
    public static void Fence(System.Diagnostics.ProcessStartInfo psi)
    {
        if (!On)
            return;
        foreach (var name in new[] { "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "http_proxy", "https_proxy", "all_proxy" })
            psi.Environment[name] = "http://127.0.0.1:9";
        psi.Environment["NO_PROXY"] = psi.Environment["no_proxy"] = "localhost,127.0.0.1,::1";
        psi.Environment["PIP_NO_INDEX"] = "1";
        psi.Environment["npm_config_offline"] = "true";
        psi.Environment.Remove("NOFILTERGPT_PROXY");
    }

    // What in a command goes online on its face, or null. Not a wall: a program can still find its own way out.
    public static string? InCommand(string command)
    {
        foreach (Match m in Address().Matches(command))
            if (Uri.TryCreate(m.Value.TrimEnd('.', ',', ')', '"', '\''), UriKind.Absolute, out var to) && !Near(to))
                return to.Host;
        return Online().Match(command) is { Success: true } found ? Regex.Replace(found.Value.Trim(' ', ';', '&', '|', '('), @"\s+", " ") : null;
    }

    [GeneratedRegex(@"\b(https?|wss?|ftp)://[^\s'""`<>|;]+", RegexOptions.IgnoreCase)] private static partial Regex Address();
    [GeneratedRegex(@"(?:^|[;&|(\n]\s*)(git\s+(push|pull|fetch|clone|ls-remote)|gh\s+(?!--?(version|help))\w+|npm\s+(install|i|ci|add|update|publish)|yarn\s+(add|install)|pnpm\s+(add|install|i)|(python3?\s+-m\s+)?pip3?\s+(install|download)|winget\s+\w+|choco\s+(install|upgrade)|brew\s+(install|upgrade|update)|ssh\s+\S+|scp\s+\S+|ping\s+(?!localhost|127\.)\S+|docker\s+(pull|push))(?=\s|$)", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex Online();
}

// Counts as a failed connection wherever that is handled already.
public sealed class OfflineException(string? message = null) : HttpRequestException(message ?? "This needs the internet, and offline mode is on.");
