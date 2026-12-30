using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NoFilterGPT.Code.Web;
using Windows.Foundation;

// The web pages inside the app. The shared screens were written for WebView2 (Edge, on Windows). These classes have the same
// names and do the same things with the Mac's own WebKit (WebMac.cs, native/web.m), so those screens need no changes.
// On Windows the same classes sit on Uno's WebView2, only to try the screens there.
namespace NoFilterGPT.Code
{
    public sealed class WebView2 : UserControl
    {
        Engine? _engine;
        public CoreWebView2? CoreWebView2 { get; private set; }

        public async Task EnsureCoreWebView2Async(CoreWebView2Environment? environment = null)
        {
            if (CoreWebView2 != null)
                return;
            var core = new CoreWebView2(environment?.Proxy, isBrowser: environment != null);
            _engine = Services.Mac.Is ? new MacEngine(core, this) : new TryoutEngine(core);
            core.Engine = _engine;
            Content = _engine.View;
            await _engine.Begin();
            CoreWebView2 = core;
        }

        public void Close()
        {
            var engine = _engine;
            _engine = null;
            CoreWebView2 = null;
            Content = null;
            engine?.Close();
        }
    }

    static class WebTasks
    {
        // The Windows versions of these calls have to be turned into tasks first. Here they already are.
        public static Task<T> AsTask<T>(this Task<T> task) => task;
    }
}

namespace NoFilterGPT.Code.Web
{
    public sealed class CoreWebView2EnvironmentOptions { public string AdditionalBrowserArguments { get; set; } = ""; }

    public sealed class CoreWebView2Environment
    {
        public Uri? Proxy { get; private init; }

        // Nothing of the agent's browser is kept on disk on a Mac, so the folder is not needed.
        public static Task<CoreWebView2Environment> CreateWithOptionsAsync(string browser, string folder, CoreWebView2EnvironmentOptions options)
        {
            const string proxy = "--proxy-server=";
            var arg = options.AdditionalBrowserArguments.Split(' ').FirstOrDefault(a => a.StartsWith(proxy, StringComparison.Ordinal));
            return Task.FromResult(new CoreWebView2Environment { Proxy = arg == null ? null : new Uri(arg[proxy.Length..]) });
        }
    }

    public sealed class CoreWebView2Settings
    {
        public bool AreDefaultScriptDialogsEnabled { get; set; } = true;
        public bool IsPasswordAutosaveEnabled { get; set; }
        public bool IsGeneralAutofillEnabled { get; set; }
        public bool AreDevToolsEnabled { get; set; } = true;
    }

    public enum CoreWebView2PermissionState { Default, Allow, Deny }
    public enum CoreWebView2WebErrorStatus { Unknown, HostNameNotResolved, CannotConnect, ConnectionReset, Disconnected, Timeout, CertificateIsInvalid, OperationCanceled, TooManyRedirects, UnexpectedError }

    public sealed class CoreWebView2NavigationStartingEventArgs { public ulong NavigationId { get; init; } public string Uri { get; init; } = ""; public bool Cancel { get; set; } }
    public sealed class CoreWebView2NavigationCompletedEventArgs { public ulong NavigationId { get; init; } public bool IsSuccess { get; init; } public int HttpStatusCode { get; init; } public CoreWebView2WebErrorStatus WebErrorStatus { get; init; } }
    public sealed class CoreWebView2NewWindowRequestedEventArgs { public string Uri { get; init; } = ""; public bool Handled { get; set; } }
    public sealed class CoreWebView2PermissionRequestedEventArgs { public CoreWebView2PermissionState State { get; set; } }
    public sealed class CoreWebView2LaunchingExternalUriSchemeEventArgs { public string Uri { get; init; } = ""; public bool Cancel { get; set; } }
    public sealed class CoreWebView2DownloadOperation { public string Uri { get; init; } = ""; }
    public sealed class CoreWebView2DownloadStartingEventArgs { public bool Cancel { get; set; } public CoreWebView2DownloadOperation DownloadOperation { get; init; } = new(); }
    public sealed class CoreWebView2BasicAuthenticationResponse { public string UserName { get; set; } = ""; public string Password { get; set; } = ""; }
    public sealed class CoreWebView2BasicAuthenticationRequestedEventArgs { public string Uri { get; init; } = ""; public bool Cancel { get; set; } public CoreWebView2BasicAuthenticationResponse Response { get; } = new(); }
    public sealed class CoreWebView2DevToolsProtocolEventReceivedEventArgs { public string ParameterObjectAsJson { get; init; } = ""; }

    public sealed class CoreWebView2DevToolsProtocolEventReceiver
    {
        public event TypedEventHandler<CoreWebView2, CoreWebView2DevToolsProtocolEventReceivedEventArgs>? DevToolsProtocolEventReceived;
        internal void Raise(CoreWebView2 core, string json) => DevToolsProtocolEventReceived?.Invoke(core, new() { ParameterObjectAsJson = json });
    }

    public sealed class CoreWebView2(Uri? proxy, bool isBrowser)
    {
        internal Engine Engine = null!;
        internal Uri? Proxy => proxy;
        internal bool IsBrowser => isBrowser;
        // Offline mode, for the agent's browser: native/web.m lets nothing in from the internet.
        internal bool NearOnly => isBrowser && NoFilterGPT.Code.Services.Offline.On;
        readonly Dictionary<string, CoreWebView2DevToolsProtocolEventReceiver> _receivers = [];

        public CoreWebView2Settings Settings { get; } = new();
        public string Source { get; internal set; } = "about:blank";
        public bool CanGoBack => Engine.CanGoBack;

        public event TypedEventHandler<CoreWebView2, CoreWebView2NavigationStartingEventArgs>? NavigationStarting;
        public event TypedEventHandler<CoreWebView2, CoreWebView2NavigationCompletedEventArgs>? NavigationCompleted;
        public event TypedEventHandler<CoreWebView2, object>? SourceChanged;
        public event TypedEventHandler<CoreWebView2, CoreWebView2NewWindowRequestedEventArgs>? NewWindowRequested;
        public event TypedEventHandler<CoreWebView2, CoreWebView2DownloadStartingEventArgs>? DownloadStarting;
        public event TypedEventHandler<CoreWebView2, CoreWebView2BasicAuthenticationRequestedEventArgs>? BasicAuthenticationRequested;
#pragma warning disable CS0067 // native/web.m refuses these by itself: camera, microphone, and links that open other programs.
        public event TypedEventHandler<CoreWebView2, CoreWebView2PermissionRequestedEventArgs>? PermissionRequested;
        public event TypedEventHandler<CoreWebView2, CoreWebView2LaunchingExternalUriSchemeEventArgs>? LaunchingExternalUriScheme;
#pragma warning restore CS0067

        public void Navigate(string url) => Engine.Navigate(url);
        public void Reload() => Engine.Reload();
        public void GoBack() => Engine.GoBack();
        public Task<string> ExecuteScriptAsync(string js) => Engine.Run(js);
        internal Task<byte[]> Picture() => Engine.Picture();

        public CoreWebView2DevToolsProtocolEventReceiver GetDevToolsProtocolEventReceiver(string name) =>
            _receivers.TryGetValue(name, out var r) ? r : _receivers[name] = new();

        // The few of Chromium's developer tools the app uses, done with a script in the page.
        public async Task<string> CallDevToolsProtocolMethodAsync(string method, string json)
        {
            switch (method)
            {
                case "Runtime.enable": await Engine.ReportErrors(); break;
                case "Log.enable": break;
                case "Input.dispatchMouseEvent": await Run(PageTools.Mouse); break;
                case "Input.dispatchKeyEvent": await Run(PageTools.Key); break;
                case "Input.insertText": await Run(PageTools.Insert); break;
                default: throw new NotSupportedException(method + " is not available on a Mac");
            }
            return "{}";
            Task Run(string script) => ExecuteScriptAsync("(" + script + ")(" + json + ")");
        }

        ulong _navigation;

        internal bool Starting(string url)
        {
            var e = new CoreWebView2NavigationStartingEventArgs { NavigationId = ++_navigation, Uri = url };
            NavigationStarting?.Invoke(this, e);
            return !e.Cancel;
        }

        // replaced = another load took its place; that one has the newest number and still ends.
        internal void Completed(bool ok, int status, CoreWebView2WebErrorStatus error, bool replaced = false) =>
            NavigationCompleted?.Invoke(this, new() { NavigationId = replaced ? ulong.MaxValue : _navigation, IsSuccess = ok && status < 400, HttpStatusCode = status, WebErrorStatus = error });

        internal void Moved(string url)
        {
            Source = url;
            SourceChanged?.Invoke(this, this);
        }

        // False = nobody took care of it.
        internal bool NewWindow(string url)
        {
            var e = new CoreWebView2NewWindowRequestedEventArgs { Uri = url };
            NewWindowRequested?.Invoke(this, e);
            return e.Handled;
        }

        internal void Download(string url) =>
            DownloadStarting?.Invoke(this, new() { DownloadOperation = new() { Uri = url } });

        internal (string Name, string Password) ProxyLogin()
        {
            var e = new CoreWebView2BasicAuthenticationRequestedEventArgs { Uri = proxy!.ToString() };
            BasicAuthenticationRequested?.Invoke(this, e);
            return e.Cancel ? ("", "") : (e.Response.UserName, e.Response.Password);
        }

        // {"on":"Runtime.exceptionThrown","what":{...}}
        internal void Message(string json)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (_receivers.TryGetValue(doc.RootElement.GetProperty("on").GetString() ?? "", out var r))
                    r.Raise(this, doc.RootElement.GetProperty("what").GetRawText());
            }
            catch (Exception) { }       // a page may send anything
        }
    }

    abstract class Engine
    {
        public abstract FrameworkElement View { get; }
        public abstract bool CanGoBack { get; }
        public abstract Task Begin();
        public abstract void Navigate(string url);
        public abstract void Reload();
        public abstract void GoBack();
        public abstract Task<string> Run(string js);
        public abstract Task<byte[]> Picture();
        public abstract Task ReportErrors();
        public abstract void Close();
    }

    // Only for trying the screens on Windows: an empty place where the page would be. Pages themselves are tested on a Mac.
    sealed class TryoutEngine(CoreWebView2 core) : Engine
    {
        readonly Border _place = new() { Child = new TextBlock { Text = "The page is shown here on a Mac.", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        public override FrameworkElement View => _place;
        public override bool CanGoBack => false;
        public override Task Begin() => Task.CompletedTask;
        public override async void Navigate(string url)
        {
            if (!core.Starting(url))
                return;
            await Task.Delay(50);
            core.Moved(url);
            core.Completed(true, 200, CoreWebView2WebErrorStatus.Unknown);
        }
        public override void Reload() => Navigate(core.Source);
        public override void GoBack() { }
        public override Task<string> Run(string js) => Task.FromResult("null");
        public override Task<byte[]> Picture() => throw new NotSupportedException("pictures of pages only work on a Mac");
        public override Task ReportErrors() => Task.CompletedTask;
        public override void Close() { }
    }
}
