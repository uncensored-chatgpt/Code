using System.IO;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Runtime.ExceptionServices;

namespace NoFilterGPT.Code.Services;

// Some networks block nofiltergpt.com by name. Our coding requests then take a second address by themselves, which passes
// them on to the same server. Nothing to set. There is one second address and never more, and
// mini-tools, voice, feedback and the community do not use it.
public sealed class Backup(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    static readonly HashSet<string> Coding = ["/api/code/me", "/api/code/exchange", "/api/code/signout", "/api/code/v1/chat/completions"];
    static readonly TimeSpan Keep = TimeSpan.FromMinutes(30);
    static long _until;

    // A server of its own (tests, somebody who builds the app) has no second address unless it names one.
    static string Address => Set("NOFILTERGPT_BACKUP") ?? (Set("NOFILTERGPT_API") == null ? "https://api.nofiltercode.com" : "");
    static string? Set(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v.TrimEnd('/') : null;

    // The normal address was blocked a moment ago and the second one worked. After a while, or on another network, the
    // normal one gets its chance again.
    public static bool InUse
    {
        get => Environment.TickCount64 < Volatile.Read(ref _until);
        private set => Volatile.Write(ref _until, value ? Environment.TickCount64 + (long)Keep.TotalMilliseconds : 0);
    }

    static Backup() => NetworkChange.NetworkAddressChanged += (_, _) => InUse = false;

    // What to say where only the normal address will do.
    public const string OnlyCoding = "This network blocks NoFilterGPT. Cloud models still work here, but this doesn't. Try another network, like your phone's hotspot.";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
    {
        if (Address.Length == 0 || request.RequestUri is not { } normal || !Coding.Contains(normal.AbsolutePath)
            || !normal.AbsoluteUri.StartsWith(Account.Server + "/", StringComparison.OrdinalIgnoreCase))
            return await base.SendAsync(request, cancel).ConfigureAwait(false);
        var second = new Uri(Address + normal.PathAndQuery);
        var began = InUse;
        try
        {
            request.RequestUri = began ? second : normal;
            return await base.SendAsync(request, cancel).ConfigureAwait(false);
        }
        catch (Exception first) when (NeverSent(first, cancel))
        {
            try
            {
                request.RequestUri = began ? normal : second;
                var res = await base.SendAsync(request, cancel).ConfigureAwait(false);
                InUse = !began;
                return res;
            }
            catch (Exception then) when (NeverSent(then, cancel))
            {
                InUse = false;
                ExceptionDispatchInfo.Throw(first);
                throw;
            }
        }
    }

    // No connection was made, so the server has not seen the request: only then may it go out again somewhere else.
    // Anything later could answer, and charge, twice.
    static bool NeverSent(Exception ex, CancellationToken cancel) => !cancel.IsCancellationRequested && ex switch
    {
        HttpRequestException http => http.HttpRequestError is HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError
            or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError,
        OperationCanceledException { InnerException: TimeoutException } => true,       // ConnectTimeout: a firewall that swallows the connection
        _ => false,
    };
}
