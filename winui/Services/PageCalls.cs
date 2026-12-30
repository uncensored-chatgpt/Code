using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.Web.WebView2.Core;
using Windows.Storage.Streams;

namespace NoFilterGPT.Code.Services;

// Everything the app asks a web page goes through here. A page that is frozen (an endless loop, an open alert box) or far
// too heavy never answers, and without a limit the agent, and the Stop button with it, would wait for ever.
// No answer in time is a TimeoutException.
static class PageCalls
{
    static readonly TimeSpan Most = TimeSpan.FromSeconds(20);

    public static Task<string> Script(CoreWebView2 core, string js, CancellationToken cancel) =>
        core.ExecuteScriptAsync(js).AsTask().WaitAsync(Most, cancel);

    public static Task Tool(CoreWebView2 core, string method, string json, CancellationToken cancel) =>
        core.CallDevToolsProtocolMethodAsync(method, json).AsTask().WaitAsync(Most, cancel);

    public static async Task<byte[]> Picture(CoreWebView2 core, CancellationToken cancel)
    {
        var mem = new InMemoryRandomAccessStream();
        var drawn = core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, mem).AsTask();
        // The browser may still write into it after the limit, so it only goes away when the picture is done.
        _ = drawn.ContinueWith(t => { _ = t.Exception; }, TaskScheduler.Default);
        await drawn.WaitAsync(Most, cancel);
        using (mem)
        {
            mem.Seek(0);
            var buffer = new Windows.Storage.Streams.Buffer((uint)mem.Size);
            await mem.ReadAsync(buffer, (uint)mem.Size, InputStreamOptions.None);
            return buffer.ToArray();
        }
    }

    // Is the page alive? A healthy one answers within milliseconds.
    public static async Task<bool> Answers(CoreWebView2 core)
    {
        try
        {
            await core.ExecuteScriptAsync("1").AsTask().WaitAsync(TimeSpan.FromSeconds(3));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
