using NoFilterGPT.Code.Web;

namespace NoFilterGPT.Code.Services;

// The same as winui/Services/PageCalls.cs: everything the app asks a web page goes through here, because a frozen page never answers.
static class PageCalls
{
    static readonly TimeSpan Most = TimeSpan.FromSeconds(20);

    public static Task<string> Script(CoreWebView2 core, string js, CancellationToken cancel) => core.ExecuteScriptAsync(js).WaitAsync(Most, cancel);
    public static Task Tool(CoreWebView2 core, string method, string json, CancellationToken cancel) => core.CallDevToolsProtocolMethodAsync(method, json).WaitAsync(Most, cancel);
    public static Task<byte[]> Picture(CoreWebView2 core, CancellationToken cancel) => core.Picture().WaitAsync(Most, cancel);

    // Is the page alive? A healthy one answers within milliseconds.
    public static async Task<bool> Answers(CoreWebView2 core)
    {
        try
        {
            await core.ExecuteScriptAsync("1").WaitAsync(TimeSpan.FromSeconds(3));
            return true;
        }
        catch (Exception) { return false; }
    }
}
