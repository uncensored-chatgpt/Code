using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.UI.Dispatching;
using Microsoft.Web.WebView2.Core;

namespace NoFilterGPT.Code.Services;

// Runs a mini-tool the user made: a hidden page inside the app, a program, or a web address.
public static class ToolRunner
{
    static readonly TimeSpan Most = TimeSpan.FromMinutes(5);
    const int MostAsks = 40, MostOutput = 40_000_000;

    // Asks the model that is chosen on the Code page. Set by the window.
    public static Func<string, MiniTools.Picture?, CancellationToken, Task<string>>? Ask { get; set; }
    public static DispatcherQueue? Ui { get; set; }

    public static async Task<MiniTools.Result> Run(MyTools.Tool tool, string text, MiniTools.Picture? picture, CancellationToken cancel)
    {
        if (!tool.Shared)
            tool = MyTools.Read(tool.Folder);       // as it is now: Code may have changed it since
        if (tool.Problem.Length > 0)
            throw new MiniTools.Refused(tool.Problem, "fix");
        if (!MyTools.MayStart(tool))
            throw new MiniTools.Refused("This tool wants to start another program than before. Open it again under Mini-tools.");
        using var most = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        most.CancelAfter(Most);
        try
        {
            var result = tool.Kind switch
            {
                "program" => await Program(tool, text, picture, most.Token).ConfigureAwait(false),
                "service" => await Service(tool, text, picture, most.Token).ConfigureAwait(false),
                _ => await OnUi(() => Page(tool, text, picture, most.Token)).ConfigureAwait(false),
            };
            return result.Text.Length > 0 || result.Picture != null ? result : throw new MiniTools.Refused("The tool gave nothing back.", "fix");
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new MiniTools.Refused("The tool was not done after five minutes, so it was stopped.", "fix"); }
    }

    public static Task<T> OnUi<T>(Func<Task<T>> work)
    {
        if (Ui == null || Ui.HasThreadAccess)
            return work();
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Ui.TryEnqueue(async () =>
        {
            try { done.SetResult(await work()); }
            catch (Exception ex) { done.SetException(ex); }
        }))
            done.SetCanceled();
        return done.Task;
    }

    public static MiniTools.Result Answer(JsonElement body)
    {
        string S(string key) => body.ValueKind == JsonValueKind.Object && body.TryGetProperty(key, out var v)
            ? v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ValueKind == JsonValueKind.Null ? "" : v.ToString() : "";
        if (S("error") is { Length: > 0 } error)
            throw new MiniTools.Refused(error.Length > 600 ? error[..600] + "…" : error, "fix");
        var image = S("image");
        var picture = MiniTools.ReadPicture(image);
        if (image.Length > 0 && picture is not { Mime: "image/png" or "image/jpeg" or "image/webp", Bytes.Length: > 0 })
            throw new MiniTools.Refused("The tool gave back a picture that cannot be read.", "fix");
        return new MiniTools.Result(S("text"), picture);
    }

    // ------------------------------------------------------------------ a page

    static Task<CoreWebView2Environment>? _environment;
    // Tools have a browser profile of their own, away from the preview and the agent's browser.
    public static Task<CoreWebView2Environment> Environment()
    {
        if (_environment is not { IsFaulted: false, IsCanceled: false })
            _environment = CoreWebView2Environment.CreateWithOptionsAsync("", Path.Combine(UiSettings.DirectoryPath, "tools-web"), new CoreWebView2EnvironmentOptions
            {
                AdditionalBrowserArguments = "--disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows",
            }).AsTask();
        return _environment;
    }

    // Tools from other users have one more, whose way to the internet leads nowhere: every connection goes to a closed door.
    static Task<CoreWebView2Environment>? _locked;
    public static Task<CoreWebView2Environment> Environment(MyTools.Tool tool)
    {
        if (!tool.Shared)
            return Environment();
        if (_locked is not { IsFaulted: false, IsCanceled: false })
            _locked = CoreWebView2Environment.CreateWithOptionsAsync("", Path.Combine(UiSettings.DirectoryPath, "shared-web"), new CoreWebView2EnvironmentOptions
            {
                AdditionalBrowserArguments = "--disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows"
                    + " --proxy-server=http://127.0.0.1:1 --proxy-bypass-list=<-loopback> --host-resolver-rules=\"MAP * ~NOTFOUND , EXCLUDE 127.0.0.1\" --force-webrtc-ip-handling-policy=disable_non_proxied_udp"
                    + " --disable-background-networking --dns-prefetch-disable",
            }).AsTask();
        return _locked;
    }

    // What the page of a shared tool may load: its own files and what it makes itself.
    const string Rules = "default-src 'self' data: blob: 'unsafe-inline' 'unsafe-eval'; connect-src 'self' data: blob:; frame-src 'self' data: blob:; form-action 'none'; base-uri 'none'; object-src 'none'; webrtc 'block'";
    const string NoCalls = "for (const n of ['RTCPeerConnection', 'webkitRTCPeerConnection', 'RTCDataChannel', 'WebSocket', 'EventSource', 'WebTransport']) try { Object.defineProperty(window, n, { value: undefined, writable: false, configurable: false }); } catch { }";

    // Gives the page its files, and nothing to any other address.
    static void Serve(CoreWebView2 core, MyTools.Tool tool)
    {
        var root = Path.GetFullPath(tool.Folder) + "\\";
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        core.WebResourceRequested += (_, e) =>
        {
            CoreWebView2WebResourceResponse No(int code) => core.Environment.CreateWebResourceResponse(null, code, "No", "Content-Security-Policy: " + Rules);
            if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var at) || at.Scheme is "data" or "blob" or "about")
                return;
            if (at.Scheme != "https" || !at.Host.Equals(Host(tool), StringComparison.OrdinalIgnoreCase))
            {
                e.Response = No(403);
                return;
            }
            try
            {
                var file = Path.GetFullPath(Path.Combine(tool.Folder, Uri.UnescapeDataString(at.AbsolutePath).TrimStart('/').Replace('/', '\\')));
                e.Response = !file.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(file) ? No(404)
                    : core.Environment.CreateWebResourceResponse(new MemoryStream(File.ReadAllBytes(file)).AsRandomAccessStream(), 200, "OK",
                        "Content-Type: " + SharedTools.Mime(file) + "\r\nContent-Security-Policy: " + Rules + "\r\nX-Content-Type-Options: nosniff\r\nCache-Control: no-store");
            }
            catch (Exception) { e.Response = No(404); }
        };
        core.DownloadStarting += (_, e) => e.Cancel = true;     // results leave through tool.result, where the user saves them
    }

    // Each tool has its own address, so it can keep things for itself and does not see those of another tool.
    static string Host(MyTools.Tool tool) => tool.Id + ".tool.example";
    public static string Address(MyTools.Tool tool) => "https://" + Host(tool) + "/tool.html";

    // Connects a page to the app: it may ask the AI, and what it sends otherwise goes to "got".
    public static async Task Connect(CoreWebView2 core, MyTools.Tool tool, Action<JsonElement> got, CancellationToken cancel)
    {
        var s = core.Settings;
        s.AreDefaultScriptDialogsEnabled = false;       // an alert() in a hidden page would wait forever
        s.IsPasswordAutosaveEnabled = false;
        s.IsGeneralAutofillEnabled = false;
        s.IsStatusBarEnabled = false;
        s.AreDevToolsEnabled = false;
        if (tool.Shared)
        {
            s.IsBuiltInErrorPageEnabled = false;
            Serve(core, tool);
            await core.AddScriptToExecuteOnDocumentCreatedAsync(NoCalls);
        }
        else
            core.SetVirtualHostNameToFolderMapping(Host(tool), tool.Folder, CoreWebView2HostResourceAccessKind.DenyCors);
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
        bool Own(string address) => Uri.TryCreate(address, UriKind.Absolute, out var at) && at.Scheme == "https" && at.Host.Equals(Host(tool), StringComparison.OrdinalIgnoreCase);
        // A link the user pressed opens in their browser. The page itself never goes anywhere else.
        void Outside(string address, bool pressed)
        {
            if (pressed && !tool.Shared && !OneCopy.TestCopy && Uri.TryCreate(address, UriKind.Absolute, out var at) && at.Scheme is "https" or "http")
                Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
        core.NavigationStarting += (_, e) =>
        {
            if (Own(e.Uri))
                return;
            e.Cancel = true;
            Outside(e.Uri, e.IsUserInitiated);
        };
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            Outside(e.Uri, e.IsUserInitiated);
        };
        var asks = 0;
        core.WebMessageReceived += async (_, e) =>
        {
            if (!Own(e.Source))
                return;
            JsonElement m;
            try
            {
                using var doc = JsonDocument.Parse(e.WebMessageAsJson);
                m = doc.RootElement.Clone();
            }
            catch (JsonException) { return; }
            if (m.ValueKind != JsonValueKind.Object)
                return;
            if (!m.TryGetProperty("ask", out var ask) || ask.ValueKind != JsonValueKind.Number || !ask.TryGetInt32(out var number))
            {
                got(m);
                return;
            }
            string answer = "", error = "";
            try
            {
                static string Word(JsonElement o, string key) => o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                if (tool.Shared && !SharedTools.Got(tool.Folder).UsesAi)
                    throw new MiniTools.Refused("This tool may not use the AI: its maker did not say that it does.");
                if (++asks > MostAsks)
                    throw new MiniTools.Refused("The tool asked the AI more than " + MostAsks + " times, so it was stopped. Open it again to go on.");
                var picture = Word(m, "image") is { Length: > 0 } url ? MiniTools.ReadPicture(url) ?? throw new MiniTools.Refused("The picture for the AI cannot be read.") : null;
                if (Ask == null)
                    throw new MiniTools.Refused("The AI is not ready.");
                // With a picture there are two who can answer: the chosen model, and the account's picture readings.
                answer = picture == null ? await Ask(Word(m, "text"), null, cancel)
                    : (await PictureReader.Run(picture, Word(m, "text"), modelFirst: !(m.TryGetProperty("look", out var look) && look.ValueKind == JsonValueKind.True), cancel)).Text;
            }
            catch (OperationCanceledException) { error = "Stopped."; }
            catch (Exception ex) { error = ex.Message; }
            try { core.PostWebMessageAsJson(JsonSerializer.Serialize(new { answer = number, text = answer, error })); }
            catch (Exception) { }       // the page was closed meanwhile
        };
        await core.AddScriptToExecuteOnDocumentCreatedAsync(MyTools.Kit("bridge.js"));
        // Always the files as they are now, never an older copy.
        await core.CallDevToolsProtocolMethodAsync("Network.enable", "{}");
        await core.CallDevToolsProtocolMethodAsync("Network.setCacheDisabled", "{\"cacheDisabled\":true}");
    }

    static async Task<MiniTools.Result> Page(MyTools.Tool tool, string text, MiniTools.Picture? picture, CancellationToken cancel)
    {
        var environment = await Environment(tool);
        var window = CoreWebView2ControllerWindowReference.CreateFromWindowHandle((ulong)WinRT.Interop.WindowNative.GetWindowHandle(App.Window));
        var controller = await environment.CreateCoreWebView2ControllerAsync(window);
        try
        {
            controller.IsVisible = false;
            controller.Bounds = new Windows.Foundation.Rect(0, 0, 1000, 800);
            var core = controller.CoreWebView2;
            core.IsMuted = true;
            core.DownloadStarting += (_, e) => e.Cancel = true;
            var done = new TaskCompletionSource<JsonElement>();
            var open = new TaskCompletionSource<bool>();
            await Connect(core, tool, m => { if (m.TryGetProperty("done", out _)) done.TrySetResult(m); }, cancel);
            core.NavigationCompleted += (_, e) => open.TrySetResult(e.IsSuccess);
            core.ProcessFailed += (_, _) =>
            {
                open.TrySetResult(false);
                done.TrySetException(new MiniTools.Refused("The tool crashed.", "fix"));
            };
            core.Navigate(Address(tool));
            if (!await open.Task.WaitAsync(cancel))
                throw new MiniTools.Refused("tool.html could not be opened.", "fix");
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new { go = true, text, image = picture?.Url }));
            var m = await done.Task.WaitAsync(cancel);
            if (m.TryGetProperty("error", out var error) && error.GetString() is { Length: > 0 } why)
                throw new MiniTools.Refused(why.Length > 600 ? why[..600] + "…" : why, "fix");
            return m.TryGetProperty("result", out var result) ? Answer(result) : new MiniTools.Result();
        }
        finally { controller.Close(); }
    }

    // ------------------------------------------------------------------ a program

    static ProcessStartInfo Command(MyTools.Tool tool)
    {
        var psi = new ProcessStartInfo("cmd.exe")
        {
            Arguments = "/d /s /c \"" + tool.Start + "\"", WorkingDirectory = tool.Folder, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        psi.Environment["PYTHONUTF8"] = "1";
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        Offline.Fence(psi);
        return psi;
    }

    static async Task<MiniTools.Result> Program(MyTools.Tool tool, string text, MiniTools.Picture? picture, CancellationToken cancel)
    {
        using var proc = Process.Start(Command(tool)) ?? throw new MiniTools.Refused("The program could not be started.", "fix");
        using var job = LocalAgent.ProcessJob.Around(proc);     // nothing it starts stays behind
        async Task<string> All(StreamReader from)
        {
            var said = new StringBuilder();
            var part = new char[16384];
            int n;
            while ((n = await from.ReadAsync(part, cancel).ConfigureAwait(false)) > 0)
                if (said.Length < MostOutput)
                    said.Append(part, 0, n);
            return said.ToString();
        }
        try
        {
            Task<string> output = All(proc.StandardOutput), errors = All(proc.StandardError);
            try
            {
                await proc.StandardInput.WriteAsync(JsonSerializer.Serialize(new { text, image = picture?.Url }).AsMemory(), cancel).ConfigureAwait(false);
                proc.StandardInput.Close();
            }
            catch (IOException) { }     // it does not read its input
            await proc.WaitForExitAsync(cancel).ConfigureAwait(false);
            job.EndAll();
            string said = (await output.ConfigureAwait(false)).Trim(), bad = (await errors.ConfigureAwait(false)).Trim();
            foreach (var piece in new[] { said[(said.LastIndexOf('\n') + 1)..].Trim(), said })
                if (piece.StartsWith('{'))
                    try
                    {
                        using var doc = JsonDocument.Parse(piece);
                        return Answer(doc.RootElement);
                    }
                    catch (JsonException) { }
            if (proc.ExitCode != 0 || said.Length == 0)
                throw new MiniTools.Refused("The program stopped" + (bad.Length > 0 ? ": " + (bad.Length > 500 ? "…" + bad[^500..] : bad) : " without an answer."), "fix");
            return new MiniTools.Result(said);      // plain words are fine too
        }
        catch (OperationCanceledException)
        {
            job.EndAll();
            throw;
        }
    }

    // ------------------------------------------------------------------ a web address

    static readonly HttpClient Http = Offline.Client(TimeSpan.FromSeconds(90));
    static readonly Dictionary<string, (Process Program, LocalAgent.ProcessJob Job)> Servers = new(StringComparer.OrdinalIgnoreCase);
    static readonly SemaphoreSlim Starting = new(1, 1);

    static async Task<MiniTools.Result> Service(MyTools.Tool tool, string text, MiniTools.Picture? picture, CancellationToken cancel)
    {
        async Task<HttpResponseMessage> Send() => await Http.PostAsync(tool.Url,
            new StringContent(JsonSerializer.Serialize(new { id = Guid.NewGuid().ToString("N"), user = "you", text, image = picture?.Url }), Encoding.UTF8, "application/json"), cancel).ConfigureAwait(false);
        MiniTools.Refused Silent(Exception ex) => new("The service does not answer at " + tool.Url + ". " + ex.Message, "fix");
        HttpResponseMessage res;
        try
        {
            try { res = await Send().ConfigureAwait(false); }
            catch (HttpRequestException) when (tool.Runs)
            {
                await Serve(tool, cancel).ConfigureAwait(false);
                res = await Send().ConfigureAwait(false);
            }
        }
        catch (HttpRequestException ex) { throw Silent(ex); }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new MiniTools.Refused("The service did not answer within 90 seconds.", "fix"); }
        using (res)
        {
            var body = await res.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
            try
            {
                using var doc = JsonDocument.Parse(body);
                var answer = Answer(doc.RootElement);
                if (res.IsSuccessStatusCode)
                    return answer;
            }
            catch (JsonException) { }
            throw new MiniTools.Refused(res.IsSuccessStatusCode ? "The service did not answer with JSON." : "The service answered with error " + (int)res.StatusCode + ".", "fix");
        }
    }

    // Starts the tool's own server and waits until it listens. It ends with the app.
    static async Task Serve(MyTools.Tool tool, CancellationToken cancel)
    {
        await Starting.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            Restart(tool.Folder);
            var proc = Process.Start(Command(tool)) ?? throw new MiniTools.Refused("The server could not be started.", "fix");
            var job = LocalAgent.ProcessJob.Around(proc);
            Servers[tool.Folder] = (proc, job);
            var said = new StringBuilder();
            void Hear(object _, DataReceivedEventArgs e)
            {
                lock (said)
                    if (e.Data != null && said.Length < 4000)
                        said.Append(e.Data).Append('\n');
            }
            proc.OutputDataReceived += Hear;
            proc.ErrorDataReceived += Hear;
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            var at = new Uri(tool.Url);
            for (var i = 0; i < 100; i++)
            {
                await Task.Delay(300, cancel).ConfigureAwait(false);
                if (proc.HasExited)
                {
                    string why;
                    lock (said)
                        why = said.ToString().Trim();
                    throw new MiniTools.Refused("The server stopped right away" + (why.Length > 0 ? ": " + (why.Length > 500 ? "…" + why[^500..] : why) : "."), "fix");
                }
                try
                {
                    using var knock = new System.Net.Sockets.TcpClient();
                    await knock.ConnectAsync(at.Host, at.Port, cancel).ConfigureAwait(false);
                    return;
                }
                catch (System.Net.Sockets.SocketException) { }
            }
            throw new MiniTools.Refused("The server did not start listening at " + tool.Url + " within 30 seconds.", "fix");
        }
        finally { Starting.Release(); }
    }

    // Ends the tool's server, if it runs. The next use starts it again, with the files as they are then.
    public static void Restart(string folder)
    {
        if (!Servers.Remove(folder, out var old))
            return;
        try { old.Job.EndAll(); } catch (Exception) { }
        old.Job.Dispose();
    }

    public static void StopAll()
    {
        foreach (var folder in Servers.Keys.ToList())
            Restart(folder);
    }
}
