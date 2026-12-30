using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace NoFilterGPT.Code.Web;

// A page in the Mac's WebKit (native/web.m). All of it runs on the window's thread.
sealed unsafe class MacEngine : Engine
{
    static readonly Dictionary<int, MacEngine> Open = [];
    static readonly Dictionary<long, TaskCompletionSource<string>> Results = [];
    static readonly Dictionary<long, TaskCompletionSource<byte[]>> Pictures = [];
    static int _ids;
    static long _tickets;
    static bool _set;

    readonly CoreWebView2 _core;
    readonly FrameworkElement _owner;
    readonly ContentPresenter _presenter = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    readonly int _id = ++_ids;
    object? _element;
    bool _proxySet;

    public MacEngine(CoreWebView2 core, FrameworkElement owner)
    {
        (_core, _owner) = (core, owner);
        _presenter.Loaded += (_, _) =>
        {
            if (_element == null)
                return;
            nfg_web_home(_id, WindowOf(_presenter));
            _presenter.InvalidateArrange();
        };
        if (_set)
            return;
        _set = true;
        nfg_web_callbacks(&OnStarting, &OnDone, &OnSource, &OnMessage, &OnDownload, &OnNewWindow, &OnResult, &OnPicture);
    }

    public override FrameworkElement View => _presenter;
    public override bool CanGoBack => nfg_web_can_back(_id) == 1;

    // Uno places native Mac views with a class of its own that is not public.
    static readonly Type Holder = Type.GetType("Uno.UI.Runtime.Skia.MacOS.MacOSNativeElement, Uno.UI.Runtime.Skia.MacOS", throwOnError: true)!;
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static nint WindowOf(FrameworkElement view)
    {
        var window = typeof(XamlRoot).GetProperty("HostWindow", Any)?.GetValue(view.XamlRoot) ?? App.Window!;
        var native = window.GetType().GetProperty("NativeWindow", Any)!.GetValue(window)!;
        return (nint)native.GetType().GetProperty("Handle", Any)!.GetValue(native)!;
    }

    public override Task Begin()
    {
        if (_core.Proxy != null && !OperatingSystem.IsMacOSVersionAtLeast(14))
            throw new InvalidOperationException("opening pages through proxies needs macOS 14 or newer");
        var view = nfg_web_new(_id, WindowOf(_owner), _core.IsBrowser ? 1 : 0, _core.Proxy != null ? PageTools.NoWebRtc : null);
        Open[_id] = this;
        if (_core.NearOnly)
            nfg_web_offline(_id);
        _element = Activator.CreateInstance(Holder, nonPublic: true)!;
        Holder.GetProperty("NativeHandle", Any)!.SetValue(_element, view);
        _presenter.Content = _element;
        return Task.CompletedTask;
    }

    public override void Navigate(string url)
    {
        if (_core.Proxy is { } proxy && !_proxySet)
        {
            var (name, password) = _core.ProxyLogin();
            if (nfg_web_proxy(_id, proxy.Host, proxy.Port.ToString(), name, password) != 1)
                throw new InvalidOperationException("the proxy could not be set for this page");        // never open it directly instead
            _proxySet = true;
        }
        nfg_web_go(_id, url);
    }

    public override void Reload() => nfg_web_reload(_id);
    public override void GoBack() => nfg_web_back(_id);

    public override Task<string> Run(string js)
    {
        var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ticket = ++_tickets;
        Results[ticket] = done;
        nfg_web_run(_id, ticket, js);
        return done.Task;
    }

    public override Task<byte[]> Picture()
    {
        var done = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ticket = ++_tickets;
        Pictures[ticket] = done;
        nfg_web_picture(_id, ticket);
        return done.Task;
    }

    public override Task ReportErrors()
    {
        nfg_web_at_start(_id, PageTools.Errors);
        return Task.CompletedTask;
    }

    public override void Close()
    {
        Open.Remove(_id);
        _presenter.Content = null;
        nfg_web_close(_id);
        if (_element != null)
            Holder.GetMethod("DisposeNativePeer", Any)!.Invoke(_element, null);
        _element = null;
    }

    static MacEngine? Of(int id) => Open.GetValueOrDefault(id);
    static string Text(byte* s) => Marshal.PtrToStringUTF8((nint)s) ?? "";

    // Nothing may be thrown back into WebKit.
    static void Safe(Action act) { try { act(); } catch (Exception ex) { App.LogCrash("Web page", ex); } }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static int OnStarting(int id, byte* url)
    {
        var go = false;
        var u = Text(url);
        Safe(() => go = Of(id)?._core.Starting(u) ?? false);
        return go ? 1 : 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnDone(int id, int ok, int status, byte* error)
    {
        var why = Text(error);
        var kind = why == "Replaced" ? CoreWebView2WebErrorStatus.OperationCanceled : Enum.TryParse<CoreWebView2WebErrorStatus>(why, out var k) ? k : CoreWebView2WebErrorStatus.Unknown;
        Safe(() => Of(id)?._core.Completed(ok == 1, status, kind, replaced: why == "Replaced"));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnSource(int id, byte* url) { var u = Text(url); Safe(() => Of(id)?._core.Moved(u)); }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnMessage(int id, byte* json) { var j = Text(json); Safe(() => Of(id)?._core.Message(j)); }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnDownload(int id, byte* url) { var u = Text(url); Safe(() => Of(id)?._core.Download(u)); }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static int OnNewWindow(int id, byte* url)
    {
        var taken = true;
        var u = Text(url);
        Safe(() => taken = Of(id)?._core.NewWindow(u) ?? true);
        return taken ? 1 : 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnResult(long ticket, byte* json)
    {
        if (Results.Remove(ticket, out var done))
            done.TrySetResult(Text(json));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnPicture(long ticket, byte* png, int size)
    {
        if (!Pictures.Remove(ticket, out var done))
            return;
        if (size > 0)
            done.TrySetResult(new ReadOnlySpan<byte>(png, size).ToArray());
        else
            done.TrySetException(new InvalidOperationException("the page could not be photographed"));
    }

    const string Lib = "nfg";
    [DllImport(Lib)]
    static extern void nfg_web_callbacks(delegate* unmanaged[Cdecl]<int, byte*, int> starting, delegate* unmanaged[Cdecl]<int, int, int, byte*, void> done,
        delegate* unmanaged[Cdecl]<int, byte*, void> source, delegate* unmanaged[Cdecl]<int, byte*, void> message, delegate* unmanaged[Cdecl]<int, byte*, void> download,
        delegate* unmanaged[Cdecl]<int, byte*, int> newWindow, delegate* unmanaged[Cdecl]<long, byte*, void> result, delegate* unmanaged[Cdecl]<long, byte*, int, void> picture);
    [DllImport(Lib)] static extern nint nfg_web_new(int id, nint window, int browser, [MarshalAs(UnmanagedType.LPUTF8Str)] string? atStart);
    [DllImport(Lib)]
    static extern int nfg_web_proxy(int id, [MarshalAs(UnmanagedType.LPUTF8Str)] string host, [MarshalAs(UnmanagedType.LPUTF8Str)] string port,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string password);
    [DllImport(Lib)] static extern void nfg_web_at_start(int id, [MarshalAs(UnmanagedType.LPUTF8Str)] string js);
    [DllImport(Lib)] static extern void nfg_web_go(int id, [MarshalAs(UnmanagedType.LPUTF8Str)] string url);
    [DllImport(Lib)] static extern void nfg_web_offline(int id);
    [DllImport(Lib)] static extern void nfg_web_reload(int id);
    [DllImport(Lib)] static extern void nfg_web_back(int id);
    [DllImport(Lib)] static extern int nfg_web_can_back(int id);
    [DllImport(Lib)] static extern void nfg_web_run(int id, long ticket, [MarshalAs(UnmanagedType.LPUTF8Str)] string js);
    [DllImport(Lib)] static extern void nfg_web_picture(int id, long ticket);
    [DllImport(Lib)] static extern void nfg_web_close(int id);
    [DllImport(Lib)] static extern void nfg_web_home(int id, nint window);
}
