using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using System.IO;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Controls;
using NoFilterGPT.Code.Models;
using NoFilterGPT.Code.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.System;
using WinRT.Interop;

namespace NoFilterGPT.Code.Views;

public sealed partial class AgentPage : UserControl
{
    readonly Dictionary<string, ToolCard> _cards = new();
    readonly Microsoft.UI.Dispatching.DispatcherQueue _queue;
    SessionInfo? _session;          // a chat that lives in the old engine
    LocalSession? _local;           // a chat run by the app's own agent loop
    readonly LocalAgent _agent = new();

    // Events from a run are queued and applied in batches. Applying each token and each output line as its own
    // UI job (with a full text re-layout and a scroll every time) is what froze the window under load.
    readonly System.Collections.Concurrent.ConcurrentQueue<SseEvent> _events = new();
    Microsoft.UI.Dispatching.DispatcherQueueTimer? _pump;
    TextBlock? _live;
    int _drainQueued;
    bool _scrollPending;
    int _previewTicket;
    // Typed while a run was going. Typed is what the user wrote; Text adds the note about attached files; Paths and Images are the attachments.
    sealed record QueuedItem(string Typed, string Text, List<string> Paths, List<ImagePart> Images);
    readonly System.Collections.Concurrent.ConcurrentQueue<QueuedItem> _queued = new();
    int _userBubbles;     // how many of the user's own messages are on screen; each bubble knows its number
    bool _stick = true;
    double _wasAt, _endAt = -1;
    bool _sawTool;        // the current run called at least one tool
    bool _shotSinceEdit;  // the agent already looked at its page after its last change   // follow new output unless the user scrolled up to read
    CancellationTokenSource? _run;
    bool _fillingModels;
    bool _loadingSessions;
    int _context;
    bool _costKnown = true;
    readonly List<string> _attachments = new();
    PreviewServer? _preview;
    WebView2? _web;
    string? _siteDir;
    bool _runTouchedSite;
    Dictionary<string, DateTime> _htmlBefore = new(StringComparer.OrdinalIgnoreCase);
    string? _runHint;          // html file the agent last wrote/edited this run (from tool args)
    string? _lastHtml;         // most recent html page shown or touched, used by the manual button
    string? _currentUrl;
    string? _shownStamp;       // path|mtime of the page already shown, so unrelated tools don't re-trigger
    readonly SemaphoreSlim _previewGate = new(1, 1);
    bool _previewDismissed;    // the user pressed Stop on the preview during this run
    bool _busy;
    int _bannerVersion;
    // Strong references to the preview browser's event plumbing. See WatchPage.
    readonly List<object> _webKeep = new();
    readonly List<(Microsoft.Web.WebView2.Core.CoreWebView2DevToolsProtocolEventReceiver Receiver,
        Windows.Foundation.TypedEventHandler<Microsoft.Web.WebView2.Core.CoreWebView2, Microsoft.Web.WebView2.Core.CoreWebView2DevToolsProtocolEventReceivedEventArgs> Handler)> _pageWatchers = new();
    readonly List<string> _pageErrors = new();   // console errors and failed requests from the page in the preview
    Action? _bannerAction;
    Button? _bannerButton;
    ToolCard? _lastCard;

    public UiSettings Settings { get; }

    // The folder of this chat. Every page has its own, so chats in different projects can work at the same time.
    string _workspace = "";
    string Workspace
    {
        get => _workspace;
        set { _workspace = value; _newProject = false; Settings.Workspace = value; }
    }
    // A new chat whose folder does not exist yet: it is made, and named after the first message, when that is sent.
    bool _newProject;

    // Supplied by the window, which holds one page per chat that is open.
    public Func<AgentPage?>? BesidePage { get; set; }             // a fresh page in front, or null when too many chats are working
    public Func<string, bool>? ShowChat { get; set; }           // brings the page that has this chat to the front, if there is one
    public Func<string, bool>? IsWorking { get; set; }
    public Func<bool>? AnyWorking { get; set; }
    public event Action<AgentPage>? StateChanged;               // started or finished working
    public bool Busy => _busy;
    public string ChatId => _local?.Info.Id ?? "";
    public string ChatTitle => _local == null ? "New chat" : ChatTitles().TryGetValue(_local.Info.Id, out var t) ? t : _local.Info.Title;
    public event Action? ModelsChanged;

    public AgentPage(UiSettings settings)
    {
        Settings = settings;
        _workspace = settings.Workspace;
        InitializeComponent();
        Hand.On(ModelButton);
        SetUpMentions();
        SetUpVoice();
        Hand.On(VoiceButton);
        Hand.On(RunLocalButton);
        _queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        ShowWorkspace();
        Steps.Text = settings.MaxSteps > 0 ? settings.MaxSteps.ToString() : "";
        AutoApprove.IsChecked = settings.AutoApprove;
        PreferProxy.IsChecked = settings.PreferProxy;
        BrowserBox.IsChecked = settings.AgentBrowser;
        BrowserProxyBox.IsChecked = settings.BrowserProxy;
        SelfCheckBox.IsChecked = settings.SelfCheck;
        OwnProxyBox.Text = settings.OwnProxy;
        FallbackBox.IsChecked = settings.Fallback;
        ProxyPool.Instance.OwnProxy = settings.OwnProxy;
        if (settings.PreferProxy)
            ProxyPool.Instance.EnsureFilling();     // have working proxies ready before they are needed
        SetUpPreview();
        SizeChanged += (_, e) => Adapt(e.NewSize.Width);
        // An installed copy updates itself; a build run from the source folder keeps the rebuild button.
        UpdateButton.Visibility = FindProjectRoot() == null || Updater.Installed ? Visibility.Collapsed : Visibility.Visible;
        _onUpdate = () => _queue.TryEnqueue(ShowUpdateReady);
        _onEngine = () => _queue.TryEnqueue(PaintWhere);
        Updater.Ready += _onUpdate;
        LocalEngine.Changed += _onEngine;
        _onAccount = () => _queue.TryEnqueue(AccountChanged);
        Account.Changed += _onAccount;
        TokenText.Text = "";
        BuildModelFilters();
        HelloMotion.Child = Motion.Make("hello", 120, loop: true, still: 0.7);
        _draftTimer = _queue.CreateTimer();
        _draftTimer.Interval = TimeSpan.FromMilliseconds(700);
        _draftTimer.IsRepeating = false;
        _draftTimer.Tick += (_, _) => SaveDraft();
        Prompt.TextChanged += (_, _) => KeepBoxSmall();
        Prompt.TextChanged += (_, _) => { if (_draftReady) { _draftTimer.Stop(); _draftTimer.Start(); } };
        // The wheel counts at once. Waiting for the page to move would let new text pull it down again first.
        TranscriptScroll.AddHandler(PointerWheelChangedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) =>
        {
            if (e.GetCurrentPoint(TranscriptScroll).Properties.MouseWheelDelta > 0)
                GoingUp();
        }), true);
        TranscriptScroll.ViewChanged += (_, _) =>
        {
            // Moving away from the end stops following the answer. Text that grows below the view must not, and neither
            // must a move of our own that the text has outgrown meanwhile.
            var at = TranscriptScroll.VerticalOffset;
            if (at >= TranscriptScroll.ScrollableHeight - 60)
                _stick = _since.Elapsed.TotalMilliseconds - _upAt > 400 || at >= TranscriptScroll.ScrollableHeight - 1;
            else if (Math.Abs(at - _wasAt) > 1 && Math.Abs(at - _endAt) > 1)
                _stick = false;
            _wasAt = at;
            if (Math.Abs(at - _ownMove) > 1)
                _scrolledAt = _since.Elapsed.TotalMilliseconds;
            WakeOlder();
        };
    }

    void ShowWorkspace()
    {
        var path = Workspace.TrimEnd(Path.DirectorySeparatorChar);
        var name = Path.GetFileName(path);
        var parent = Path.GetFileName(Path.GetDirectoryName(path) ?? "");
        WorkspaceText.Text = _newProject ? "New project" : IsOwnProject(path) ? name : parent.Length > 0 ? parent + "\\" + name : path;
        WorkspacePathItem.Text = Workspace;
    }

    async void QuickView_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await QuickView.Show(XamlRoot, Workspace, path =>
            {
                if (_attachments.Contains(path) || Guarded(path))
                    return;
                _attachments.Add(path);
                RenderAttachments();
            });
        }
        catch (Exception ex) { ShowBanner(ex.Message, InfoBarSeverity.Error); }
    }

    // What the agent remembers about this project (NOFILTERGPT.md): see, change and remove it. Once the menu has gone.
    void Memory_Click(object sender, RoutedEventArgs e) =>
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _ = MemoryDialog.Show(XamlRoot, Workspace));

    // Files the agent never opens or changes: the usual secret ones, and the project's own list.
    void Protect_Click(object sender, RoutedEventArgs e) =>
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _ = ProtectedDialog.Show(XamlRoot, Workspace));

    // The project's git: changes, branches, commits, history and GitHub.
    void Git_Click(object sender, RoutedEventArgs e) =>
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _ = GitDialog.Show(XamlRoot, Workspace));

    void CopyFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var data = new DataPackage();
            data.SetText(Workspace);
            Clipboard.SetContent(data);
            Clipboard.Flush();
            ShowBanner("Copied " + Workspace, InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            ShowBanner("Could not copy the path: " + ex.Message, InfoBarSeverity.Error);
        }
    }

    void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(Workspace);
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { Workspace }, UseShellExecute = false });
        }
        catch (Exception ex)
        {
            ShowBanner("Could not open the folder: " + ex.Message, InfoBarSeverity.Error);
        }
    }

    readonly Action _onUpdate, _onEngine, _onAccount;

    // For a page made later than the first one: the lists, without the crash restore.
    public async Task Prepare()
    {
        await ReloadModels();
        await ReloadSessions();
        _draftReady = true;
        if (Updater.ReadyVersion != null)
            ShowUpdateReady();
    }

    // The page leaves the window for good. Returns what was typed but not sent.
    public string Retire()
    {
        Updater.Ready -= _onUpdate;
        LocalEngine.Changed -= _onEngine;
        Account.Changed -= _onAccount;
        _draftTimer?.Stop();
        _draftReady = false;
        CloseBrowser();
        StopPreview();
        return Prompt.Text;
    }

    public void TakeDraft(string text)
    {
        if (Prompt.Text.Length == 0 && text.Trim().Length > 0)
            Prompt.Text = text;
    }

    public Task RefreshList() => ReloadSessionsQuietly();

    public void Announce(string text, string action, Action go) => ShowBanner(text, InfoBarSeverity.Informational, action, () => { Banner.IsOpen = false; go(); });

    // Used by "NoFilterGPT Code.exe" --send "text": start a new chat and send it.
    public async Task SendNow(string text)
    {
        StartChat(null);
        Prompt.Text = text;
        await Send();
    }

    public void TypeAndSend(string text)
    {
        Prompt.Text = text;
        _ = Send();
    }

    public void UseWorkspace(string path)
    {
        Directory.CreateDirectory(path);
        Workspace = Path.GetFullPath(path);
        ShowWorkspace();
        _session = null;
        _local = null;
    }

    void Transcript_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        Welcome.Visibility = Transcript.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        HelloMotion.Child = Welcome.Visibility == Visibility.Collapsed ? null : HelloMotion.Child ?? Motion.Make("hello", 120, loop: true, still: 0.7);
        FindLater();
    }

    void Starter_Click(object sender, RoutedEventArgs e)
    {
        SetPrompt((string)((Button)sender).Tag);
        Prompt.SelectionStart = Prompt.Text.Length;
    }

    void Prompt_Focus(object sender, RoutedEventArgs e) =>
        Composer.BorderBrush = (Brush)Application.Current.Resources[Prompt.FocusState == FocusState.Unfocused ? "LineBrush" : "AccentBrush"];

    // Stop and Undo are only there when there is something to stop or undo.
    void OnlyWhenUsable(object sender, DependencyPropertyChangedEventArgs e)
    {
        var button = (Button)sender;
        button.Visibility = button.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
    }

    public void SetPrompt(string text)
    {
        Prompt.Text = text;
        Prompt.Focus(FocusState.Programmatic);
    }

    public async Task OnReady()
    {
        try
        {
            var cfg = AppConfig.Public();
            if (Settings.DisplayName.StartsWith('\u2022'))
                Settings.DisplayName = "";
            if (string.IsNullOrWhiteSpace(Settings.DisplayName) && !cfg.Chat.DisplayName.StartsWith('\u2022'))
                Settings.DisplayName = cfg.Chat.DisplayName;
            if (string.IsNullOrWhiteSpace(Settings.Room) || Settings.Room == "code")
                Settings.Room = string.IsNullOrWhiteSpace(cfg.Chat.DefaultRoom) ? "code" : cfg.Chat.DefaultRoom;
            await ReloadModels();
            await ReloadSessions();
            RestoreDraft();
            // Starting in one of the app's own project folders means a new project; a folder you chose yourself is kept.
            if (ChatId.Length == 0 && IsOwnProject(Workspace))
                StartChat(NewProjectFolder("new-project"), fresh: true);
            OfferResume();
        }
        catch (Exception ex)
        {
            ShowBanner(ex.Message, InfoBarSeverity.Error);
        }
    }

    public async Task ReloadModels()
    {
        PublicConfig cfg;
        try { cfg = AppConfig.Public(); }
        catch (Exception ex)
        {
            ShowBanner(ex.Message, InfoBarSeverity.Error);
            return;
        }
        // NoFilterGPT's models first: those are the default. Then the models on this PC, Alternative Cloud, Workers AI.
        var choices = new List<ModelChoice>();
        // Models in somebody else's cloud only show for accounts that may use them.
        var ours = cfg.Endpoints.Where(ep => Account.IsOurs(ep.BaseUrl) && Account.Offers(ep.Model)).ToList();
        var near = cfg.Endpoints.Where(ep => Account.IsNear(ep.BaseUrl)).ToList();
        var custom = cfg.Endpoints.Where(ep => !Account.IsOurs(ep.BaseUrl) && !near.Contains(ep) && Account.Others).ToList();
        List<ModelChoice> paid = [];
        if (ours.Count > 0)
        {
            var groups = ours.Select(ep => EndpointChoice(ep)).ToLookup(c => c.Paid);
            if (groups[false].Any())
                choices.Add(new ModelChoice { Label = "NoFilterGPT cloud", Terms = Account.Pro ? "Included with your subscription" : "Included with NoFilterGPT Pro", Look = "ours", IsHeader = true });
            choices.AddRange(groups[false]);
            paid = [.. groups[true]];
        }
        choices.Add(new ModelChoice { Label = "On your PC", Terms = "Free and private", Look = "pc", IsHeader = true });
        try
        {
            var local = await ModelsDialog.LocalModels();
            choices.AddRange(local);
            if (local.Count == 0)
                choices.Add(new ModelChoice { Label = "None yet", Provider = "ollama", Model = "" });
        }
        catch
        {
            choices.Add(new ModelChoice { Label = "None yet", Provider = "ollama", Model = "" });
        }
        if (near.Count > 0)
        {
            choices.Add(new ModelChoice { Label = "Your own model servers", Terms = "On your network", Look = "pc", IsHeader = true });
            choices.AddRange(near.Select(ep => EndpointChoice(ep)));
        }
        // Other companies' models, paid from the NoFilterGPT balance.
        if (paid.Count > 0)
            choices.Add(new ModelChoice { Label = "Alternative Cloud", Terms = paid.All(c => Account.Price(c.Model) is { Free: true }) ? "No charge for your account" : "Paid from your NoFilterGPT balance", Look = "paid", IsHeader = true });
        choices.AddRange(paid);
        if (custom.Count > 0)
        {
            choices.Add(new ModelChoice { Label = "Your other cloud models", Terms = "Your own keys", IsHeader = true });
            choices.AddRange(custom.Select(ep => EndpointChoice(ep)));
        }
        if (Account.Others && cfg.Cloudflare.TokenSet && !string.IsNullOrWhiteSpace(cfg.Cloudflare.AccountId))
        {
            try
            {
                var cf = await AppConfig.CloudflareModels();
                if (cf.Count > 0)
                    choices.Add(new ModelChoice { Label = "Cloudflare", Terms = "Your own Cloudflare account", IsHeader = true });
                foreach (var model in cf)
                    choices.Add(new ModelChoice { Label = model.Name + " (Cloudflare)", Provider = "cloudflare", Model = model.Id });
            }
            catch
            {
                // Workers AI is optional. Local models and saved endpoints still work.
            }
        }
        FillModels(choices);
        PaintWhere();
        ModelsChanged?.Invoke();
    }

    public ModelChoice? SelectedModel => (Models.SelectedItem as ComboBoxItem)?.Tag as ModelChoice;

    // "Run a model on your own PC", under the model list: from now on Get models has its place in the top bar.
    void RunLocal_Click(object sender, RoutedEventArgs e)
    {
        ModelFlyout.Hide();
        KeepLocal();
        PaintWhere();
        GetModels_Click(sender, e);
    }

    void KeepLocal()
    {
        if (Settings.RunLocal)
            return;
        Settings.RunLocal = true;
        Settings.Save();
    }

    async Task DeleteModel(ModelChoice choice, bool asked = false)
    {
        ModelFlyout.Hide();
        try
        {
            if (await ModelsDialog.Delete(XamlRoot, choice, text => ShowBanner(text, InfoBarSeverity.Success), asked))
                await ReloadModels();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ShowBanner("Could not delete it: " + ex.Message, InfoBarSeverity.Error); }
    }

    // For pictures in test copies.
    public async void AskDelete(string model, bool afterUse)
    {
        for (var i = 0; XamlRoot == null && i < 100; i++)
            await Task.Delay(50);
        for (var i = 0; afterUse && i < 900 && (_busy || LocalEngine.Loaded.Length == 0 || LocalEngine.InUse); i++)
            await Task.Delay(100);
        if (Models.Items.OfType<ComboBoxItem>().Select(i => i.Tag as ModelChoice).FirstOrDefault(m => m is { Provider: "ollama" } && m.Model == model) is { } found)
            _ = DeleteModel(found, asked: afterUse);
    }
    public void PasteFile(string path)
    {
        if (IsImage(path))
        {
            if (!RefusePicture())
                SaveAttachment(File.ReadAllBytes(path), Path.GetFileName(path));
            return;
        }
        var text = File.ReadAllText(path);
        if (IsLong(text))
            AddPasted(text);
        else
            Prompt.Text = text;
    }
    public async void StepFind(int by)
    {
        for (var i = 0; i < 200 && _finder.Matches.Count == 0; i++)
            await Task.Delay(50);
        for (var i = 0; i < Math.Abs(by); i++)
            Step(Math.Sign(by));
    }
    public void SearchAll(string words) => ChatSearch.Text = words;
    public async void PickFound(string id)
    {
        for (var i = 0; i < 200 && !_hits.ContainsKey(id); i++)
            await Task.Delay(50);
        OpenChat(id);
    }
    public void OpenModelList() => ModelFlyout.ShowAt(ModelButton);
    public void ChooseLocal() => RunLocal_Click(RunLocalButton, new RoutedEventArgs());

    async void GetModels_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var got = await ModelsDialog.Show(XamlRoot);
            await ReloadModels();
            if (got == null)
                return;
            var item = Models.Items.OfType<ComboBoxItem>().FirstOrDefault(i =>
                i.Tag is ModelChoice { Provider: "ollama" } c && string.Equals(c.Model, got, StringComparison.OrdinalIgnoreCase));
            if (item != null)
                Models.SelectedItem = item;
        }
        catch (Exception ex)
        {
            ShowBanner(ex.Message, InfoBarSeverity.Error);
        }
    }

    string _accountSeen = AccountKind();
    static string AccountKind() => Account.SignedIn + "|" + Account.Pro + "|" + Account.Models + "|" + Account.Known + "|" + Account.Others + "|" + Account.Prices;

    // Signed in or out, or the plan changed: the locks in the model list change with it.
    // While there is still something left: say so, with a way to get more.
    void WarnBeforeEmpty()
    {
        if (InFront?.Invoke() == false || LimitDialog.Warning(Settings) is not { } text)
            return;
        if (Account.Packs.Count > 0)
            ShowBanner(text, InfoBarSeverity.Warning, "Get more", () => { Banner.IsOpen = false; _ = MoreTokens(ranOut: false); });
        else if (!Account.Pro)
            ShowBanner(text, InfoBarSeverity.Warning, "Get Pro", () => { Banner.IsOpen = false; GetPro(); });
        else
            ShowBanner(text, InfoBarSeverity.Warning);
    }

    async void AccountChanged()
    {
        WarnBeforeEmpty();
        if (_accountSeen == AccountKind())
            return;
        _accountSeen = AccountKind();
        await ReloadModels();
    }

    // Opened from the account line in the left menu.
    public async Task AccountMenu(FrameworkElement at)
    {
        if (!Account.SignedIn)
        {
            await SignIn();
            return;
        }
        var menu = new MenuFlyout();
        menu.Items.Add(new MenuFlyoutItem { Text = Account.Email, IsEnabled = false });
        if (!Account.Pro)
        {
            var plans = new MenuFlyoutItem { Text = "Get Pro" };
            plans.Click += (_, _) => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, GetPro);
            menu.Items.Add(plans);
        }
        if (Account.Limited && Account.Packs.Count > 0)      // the server has packs on sale
        {
            var tokens = new MenuFlyoutItem { Text = "Get more tokens" };
            tokens.Click += (_, _) => _ = MoreTokens(ranOut: false);
            menu.Items.Add(tokens);
        }
        var credits = new MenuFlyoutItem { Text = "Add credits" };
        // Once the menu has gone: a window opened while it is still closing can fail to show.
        credits.Click += (_, _) => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => AddCredits?.Invoke());
        menu.Items.Add(credits);
        var feedback = new MenuFlyoutItem { Text = "Feedback & support" };
        feedback.Click += (_, _) => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _ = FeedbackDialog.Show(XamlRoot));
        menu.Items.Add(feedback);
        menu.Items.Add(new MenuFlyoutSeparator());
        var other = new MenuFlyoutItem { Text = "Switch account" };
        other.Click += (_, _) => _ = SignIn();
        menu.Items.Add(other);
        var leave = new MenuFlyoutItem { Text = "Sign out" };
        leave.Click += (_, _) => _ = SignOut();
        menu.Items.Add(leave);
        menu.ShowAt(at);
        await Account.Refresh();
    }

    // The popup with the ways to get more. After a run that stopped for lack of tokens it offers to carry on.
    public async Task MoreTokens(bool ranOut)
    {
        try
        {
            await Account.Refresh();
            var more = await LimitDialog.Show(XamlRoot, ranOut);
            if (more == true)
                Celebrate("topup", Account.Extra > 0 ? LimitDialog.Amount(Account.Extra) + " extra tokens" : "More tokens", "Thank you! They are ready to use.");
            if (more == true && ranOut && !_busy)
                ShowBanner("You have more tokens. Carry on where it stopped?", InfoBarSeverity.Warning, "Continue",
                    () => { Banner.IsOpen = false; _ = Send("Continue where you stopped."); });
            else if (more == false && ranOut)
                ShowBanner("You have used today's tokens.", InfoBarSeverity.Warning, "Get more", () => { Banner.IsOpen = false; _ = MoreTokens(ranOut: true); });
        }
        catch (Exception ex) { ShowBanner(ex.Message, InfoBarSeverity.Error); }
    }

    async void GetPro()
    {
        try { await LimitDialog.ShowPro(XamlRoot); }
        catch (Exception ex) { ShowBanner(ex.Message, InfoBarSeverity.Error); }
    }

    // A free account has Pro now.
    public void WelcomePro()
    {
        if (_lockShown)
            Banner.IsOpen = _lockShown = false;
        Celebrate("done", "You have Pro now", "All models in your subscription are ready.");
    }

    static CancellationTokenSource? _signingIn;

    // Takes this PC's sign-in away. Signing in again works any time, with the same account or another one.
    public async Task SignOut()
    {
        _signingIn?.Cancel();
        await Account.SignOut();
        ShowBanner("You're signed out. Models on your PC still work.", InfoBarSeverity.Informational,
            "Sign in", () => { Banner.IsOpen = false; _ = SignIn(); });
    }

    // Also how to switch accounts: until the new sign-in has worked, the old one stays.
    public async Task SignIn()
    {
        if (Offline.On)
        {
            SigningIn?.Invoke();
            NeedsInternet("Signing in");
            return;
        }
        // Pressed again (the browser page was closed, say): start over with a fresh page.
        _signingIn?.Cancel();
        var mine = _signingIn = new CancellationTokenSource();
        SigningIn?.Invoke();
        var was = Account.SignedIn ? Account.Email : "";
        ShowBanner(was.Length > 0 ? "Your browser is open. Press \"Use a different account\" there, sign in and press Allow."
            : "Your browser is open. Sign in there and press Allow.", InfoBarSeverity.Informational);
        try
        {
            await Account.SignIn(OneCopy.TestCopy ? url => File.WriteAllText(Path.Combine(UiSettings.DirectoryPath, "sign-in-url.txt"), url) : null, mine.Token);
            Banner.IsOpen = false;
            Celebrate("done", Account.Email.Length > 0 && Account.Email != was ? "Signed in as " + Account.Email : "You're signed in",
                Account.Pro ? "All models in your subscription are ready." : "Have fun building.");
            SignedIn?.Invoke();
        }
        catch (OperationCanceledException)
        {
            if (!mine.IsCancellationRequested)
                ShowBanner("Signing in took too long. Press Sign in to try again.", InfoBarSeverity.Warning);
        }
        catch (Exception ex) { ShowBanner("Could not sign in: " + ex.Message, InfoBarSeverity.Error); }
        finally
        {
            if (ReferenceEquals(_signingIn, mine))
                _signingIn = null;
        }
    }

    int _cheers;

    // A card in the middle of the chat that goes away by itself. It never takes a click.
    public async void Celebrate(string motion, string title, string text)
    {
        var mine = ++_cheers;
        CheerTitle.Text = title;
        CheerText.Text = text;
        CheerMotion.Child = Motion.Make(motion, 150, loop: false);
        Cheer.Opacity = 1;
        Welcome.Opacity = 0;
        Cheer.Visibility = Visibility.Visible;
        await Task.Delay(3200);
        for (var o = 1.0; o > 0 && mine == _cheers; o -= 0.1)
        {
            Cheer.Opacity = o;
            await Task.Delay(Motion.Allowed ? 16 : 0);
        }
        if (mine != _cheers)
            return;
        Welcome.Opacity = 1;
        Cheer.Visibility = Visibility.Collapsed;
        CheerMotion.Child = null;
    }

    public void ShowFolderMenu()
    {
        for (DependencyObject? at = WorkspaceText; at != null; at = VisualTreeHelper.GetParent(at))
            if (at is Button { Flyout: { } menu } button)
            {
                menu.ShowAt(button);
                return;
            }
    }

    // For pictures in test copies: every animation at six moments.
    public void ShowMotions()
    {
        var all = new StackPanel { Spacing = 4 };
        foreach (var name in new[] { "topup", "done", "waiting", "empty", "hello", "working" })
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24 };
            row.Children.Add(new TextBlock { Text = name, Width = 70, VerticalAlignment = VerticalAlignment.Center });
            foreach (var at in new[] { 0.12, 0.25, 0.4, 0.55, 0.7, 1 })
                row.Children.Add(Motion.Make(name, 96, loop: false, still: -at));
            all.Children.Add(row);
        }
        Transcript.Children.Add(all);
    }

    // The balance is topped up on the Mini-tools page.
    public event Action? AddCredits;
    // Someone came back from the browser: the window should come forward.
    public event Action? SignedIn;
    // Signing in starts: it reports here, so this page should be the one showing.
    public event Action? SigningIn;

    bool _lockShown;

    void ExplainLock(string why, string? text = null)
    {
        if (why == "offline")
        {
            NeedsInternet(SelectedModel?.Label ?? "This model");
            _lockShown = true;
            return;
        }
        if (why == "off")
            text = (SelectedModel?.Label ?? "This model") + " is not available right now. Please choose another model.";
        if (why == "signin")
            ShowBanner(text ?? "Cloud models need a NoFilterGPT Pro subscription. Sign in if you have one. Models on your PC work without an account.", InfoBarSeverity.Warning,
                "Sign in", () => { Banner.IsOpen = false; _ = SignIn(); });
        else if (why == "subscribe")
            ShowBanner(text ?? "Cloud models need a NoFilterGPT Pro subscription. Models on your PC work without one.", InfoBarSeverity.Warning,
                "Get Pro", () => { Banner.IsOpen = false; GetPro(); });
        else
            ShowBanner(text ?? "", InfoBarSeverity.Warning);
        _lockShown = true;
    }

    async Task ReloadSessions()
    {
        var ticket = ++_listAsked;
        var items = await Task.Run(LocalSession.List);
        if (ticket < _listShown)
            return;         // a newer look at the folder is on screen already
        _listShown = ticket;
        var titles = ChatTitles();
        foreach (var session in items)
            if (titles.TryGetValue(session.Id, out var renamed))
                session.Title = renamed;
        _allSessions = items;
        FillSessions();
        if (ChatSearch.Text.Trim().Length >= ChatIndex.Shortest)
            _ = SearchChats(typed: false);      // a new chat, or more in an old one
    }

    List<SessionInfo> _allSessions = [];
    int _listAsked, _listShown;

    void FillSessions()
    {
        var filter = ChatSearch.Text.Trim();
        var keep = _local?.Info.Id ?? _session?.Id;
        _loadingSessions = true;
        Sessions.Items.Clear();
        foreach (var session in _allSessions)
        {
            var title = string.IsNullOrWhiteSpace(session.Title) ? "Chat" : session.Title;
            var project = Path.GetFileName((session.Workspace ?? "").TrimEnd(Path.DirectorySeparatorChar));
            var hit = _hits.GetValueOrDefault(session.Id);
            if (filter.Length > 0 && hit == null && !title.Contains(filter, StringComparison.OrdinalIgnoreCase) && !project.Contains(filter, StringComparison.OrdinalIgnoreCase))
                continue;
            var working = session.Id == ChatId ? _busy : IsWorking?.Invoke(session.Id) == true;
            var row = new Grid { ColumnSpacing = 8, Padding = new Thickness(0, 6, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var lines = new StackPanel();
            lines.Children.Add(new TextBlock { Text = title, FontSize = 13.5, TextTrimming = TextTrimming.CharacterEllipsis });
            if (project.Length > 0)
                lines.Children.Add(new TextBlock { Text = project, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = (Brush)Application.Current.Resources["MutedBrush"] });
            if (hit != null)
            {
                lines.Children.Add(Example(hit));
                lines.Children.Add(new TextBlock { Text = hit.Count == 1 ? "1 match" : hit.Count + " matches", FontSize = 11.5, Foreground = (Brush)Application.Current.Resources["MutedBrush"] });
            }
            row.Children.Add(lines);
            if (working)
            {
                var ring = new ProgressRing { IsActive = true, Width = 14, Height = 14, MinWidth = 0, MinHeight = 0, Foreground = (Brush)Application.Current.Resources["AccentBrush"], VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(ring, 1);
                row.Children.Add(ring);
            }
            var item = new ListViewItem { Content = row, Tag = session.Id, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(12, 0, 8, 0) };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(item, title + (working ? ", working" : ""));
            ToolTipService.SetToolTip(item, title + (string.IsNullOrEmpty(session.Workspace) ? "" : "\n" + session.Workspace));
            var menu = new MenuFlyout();
            var rename = new MenuFlyoutItem { Text = "Rename" };
            var delete = new MenuFlyoutItem { Text = "Delete" };
            var id = session.Id;
            rename.Click += (_, _) => _ = RenameChat(id, title);
            delete.Click += (_, _) => _ = DeleteChat(id, title);
            var deleteAll = new MenuFlyoutItem { Text = "Delete all chats" };
            deleteAll.Click += (_, _) => _ = DeleteAllChats();
            menu.Items.Add(rename);
            menu.Items.Add(delete);
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(deleteAll);
            item.ContextFlyout = menu;
            Sessions.Items.Add(item);
            if (id == keep)
                Sessions.SelectedItem = item;
        }
        _loadingSessions = false;
    }

    static string ChatTitlesFile => Path.Combine(UiSettings.DirectoryPath, "chat-titles.json");

    static Dictionary<string, string> ChatTitles()
    {
        try
        {
            if (File.Exists(ChatTitlesFile))
                return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(ChatTitlesFile)) ?? [];
        }
        catch (Exception) { }
        return [];
    }

    async Task RenameChat(string id, string current)
    {
        var box = new TextBox { Text = current, AcceptsReturn = false };
        var dialog = new ContentDialog { Title = "Rename chat", Content = box, PrimaryButtonText = "Rename", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary, XamlRoot = XamlRoot };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || box.Text.Trim().Length == 0)
            return;
        var title = box.Text.Trim();
        if (LocalSession.IsLocal(id))
        {
            var session = _local != null && _local.Info.Id == id ? _local : LocalSession.Load(id);
            if (session != null)
            {
                session.Info.Title = title;
                session.Save();
            }
        }
        else
        {
            var titles = ChatTitles();
            titles[id] = title;
            try { File.WriteAllText(ChatTitlesFile, JsonSerializer.Serialize(titles)); } catch (Exception) { }
        }
        await ReloadSessions();
    }

    async Task DeleteAllChats()
    {
        if (_busy || AnyWorking?.Invoke() == true)
        {
            ShowBanner("A chat is still working. Stop it first.", InfoBarSeverity.Warning);
            return;
        }
        var dialog = new ContentDialog
        {
            Title = "Delete all " + _allSessions.Count + " chats?",
            Content = new TextBlock { Text = "Every chat in the list will be removed. This cannot be undone. Files in the project folder are not touched.", TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = "Delete all",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;
        foreach (var session in _allSessions.ToList())
        {
            if (LocalSession.IsLocal(session.Id))
            {
                LocalSession.Delete(session.Id);
                Checkpoint.DeleteAll(session.Id);
            }
            else
            {
                HideChat(session.Id);
            }
        }
        StartChat(null);
        await ReloadSessions();
    }

    // Delete key on the selected chat.
    void Sessions_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Delete && Sessions.SelectedItem is ListViewItem { Tag: string id })
            _ = DeleteChat(id, _allSessions.FirstOrDefault(x => x.Id == id)?.Title ?? "Chat");
    }

    async Task DeleteChat(string id, string title)
    {
        if (id == ChatId ? _busy : IsWorking?.Invoke(id) == true)
        {
            ShowBanner("That chat is working. Stop it first, then delete it.", InfoBarSeverity.Warning);
            return;
        }
        var dialog = new ContentDialog
        {
            Title = "Delete this chat?",
            Content = new TextBlock { Text = "“" + title + "” will be removed from the list. This cannot be undone. Files in the project folder are not touched.", TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;
        Interrupted.Remove(id);
        try { File.Delete(StateFile(id)); } catch (Exception) { }
        if (LocalSession.IsLocal(id))
        {
            LocalSession.Delete(id);
            Checkpoint.DeleteAll(id);
        }
        else
        {
            HideChat(id);
        }
        if ((_local?.Info.Id ?? _session?.Id) == id && !_busy)
            StartChat(null);
        await ReloadSessions();
    }

    // Sent once, with the first message of a chat. Local models otherwise guess Linux, try bash commands,
    // and tell the user to start a web server by hand.
    const string EnvMarker = "\n\n[Environment: ";
    const string ErrMarker = "\n\n[Errors the live preview";

    static string EnvNote(string workspace) =>
        EnvMarker + "Windows. run_command runs in PowerShell, so use PowerShell syntax, not bash. "
        + "The workspace folder is " + workspace + ". "
        + "The app shows any .html file you write in a live preview next to the chat and reloads it after every edit, "
        + "so never start a web server and never tell the user to open the file. "
        + "When the user attaches a screenshot it is described to you in text; use it to check and fix your work.]";

    static string StripEnv(string text)
    {
        var at = text.IndexOf(EnvMarker, StringComparison.Ordinal);
        var err = text.IndexOf(ErrMarker, StringComparison.Ordinal);
        if (err >= 0 && (at < 0 || err < at))
            at = err;
        var paste = text.IndexOf(PasteMarker, StringComparison.Ordinal);
        if (paste >= 0 && (at < 0 || paste < at))
            at = paste;
        return at < 0 ? text : text[..at];
    }

    static string HiddenChatsFile => Path.Combine(UiSettings.DirectoryPath, "hidden-chats.json");

    static HashSet<string> HiddenChats()
    {
        try
        {
            if (File.Exists(HiddenChatsFile))
                return JsonSerializer.Deserialize<HashSet<string>>(File.ReadAllText(HiddenChatsFile)) ?? [];
        }
        catch (Exception) { }
        return [];
    }

    static void HideChat(string id)
    {
        var set = HiddenChats();
        set.Add(id);
        try { File.WriteAllText(HiddenChatsFile, JsonSerializer.Serialize(set)); }
        catch (Exception) { }
    }

    async Task ReloadSessionsQuietly()
    {
        try
        {
            await ReloadSessions();
            RefreshUndo();
            if (FilesTree.Visibility == Visibility.Visible)
                FillFiles();
        }
        catch (Exception)
        {
            _loadingSessions = false;
        }
    }

    void FillModels(List<ModelChoice> choices)
    {
        _fillingModels = true;
        Models.Items.Clear();
        ComboBoxItem? match = null;
        foreach (var choice in choices)
        {
            var item = new ComboBoxItem
            {
                Content = choice.Label,
                Tag = choice,
                IsEnabled = !choice.IsHeader && choice.Model.Length > 0,
                FontWeight = choice.IsHeader ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
                Foreground = choice.IsHeader ? (Brush)Application.Current.Resources["MutedBrush"] : (Brush)Application.Current.Resources["TextBrush"],
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(item, choice.Label
                + string.Concat(ModelsDialog.BadgesFor(choice).Select(b => " | " + ((TextBlock)b.Child).Text)) + (choice.Note.Length > 0 ? " | " + choice.Note : ""));
            Models.Items.Add(item);
            if (!choice.IsHeader && choice.Model.Length > 0 && match == null
                && choice.Provider == Settings.Provider
                && choice.Model == Settings.Model
                && choice.EndpointId == Settings.EndpointId)
                match = item;
        }
        _fillingModels = false;
        // Nothing saved (or the saved model is gone): the Ghost Model, then any of NoFilterGPT's that is not locked, then one on this PC, then whatever is there.
        var usable = Models.Items.OfType<ComboBoxItem>().Where(i => i.IsEnabled).ToList();
        // Offline: one that works without the internet, if there is any.
        if (Offline.On && match?.Tag is not ModelChoice { Locked: "" })
            match = usable.FirstOrDefault(i => i.Tag is ModelChoice { Provider: "ollama" }) ?? usable.FirstOrDefault(i => i.Tag is ModelChoice { Locked: "" }) ?? match;
        match ??= usable.FirstOrDefault(i => i.Tag is ModelChoice { EndpointId: "cdn-qwen4-abliterated", Locked: "" })
            ?? usable.FirstOrDefault(i => i.Tag is ModelChoice { Ours: true, Locked: "", Paid: false })
            ?? usable.FirstOrDefault(i => i.Tag is ModelChoice { Provider: "ollama" })
            ?? usable.FirstOrDefault(i => i.Tag is ModelChoice { Ours: true })
            ?? usable.FirstOrDefault();
        Models.SelectedItem = match;
        if (match?.Tag is ModelChoice picked && (picked.Model != Settings.Model || picked.EndpointId != Settings.EndpointId || picked.Provider != Settings.Provider))
        {
            Settings.Provider = picked.Provider;
            Settings.Model = picked.Model;
            Settings.EndpointId = picked.EndpointId;
            if (picked.ContextLength > 0)
                _context = picked.ContextLength;
            Settings.Save();
        }
    }

    // Puts the picker on the model a saved chat was using, so continuing it does not silently fork a new chat.
    void SelectModel(string provider, string model, string endpointId)
    {
        var item = Models.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.IsEnabled && i.Tag is ModelChoice c
            && c.Provider == provider && c.Model == model && c.EndpointId == endpointId);
        if (item != null && !ReferenceEquals(Models.SelectedItem, item))
            Models.SelectedItem = item;
    }

    // "35B" out of "Qwen4-35B Abliterated" or "nousresearch/hermes-4-405b".
    static string SizeInName(string name)
    {
        var m = System.Text.RegularExpressions.Regex.Match(name, @"(?i)(?<![a-z0-9.])(\d+(?:\.\d+)?)b(?![a-z0-9])");
        return m.Success ? m.Groups[1].Value + "B" : "";
    }

    static ModelChoice EndpointChoice(EndpointInfo ep)
    {
        var display = ep.Name;
        if (string.IsNullOrWhiteSpace(display))
            display = string.IsNullOrWhiteSpace(ep.Model) ? "model" : ep.Model;
        // Ours both read images and use tools (the agent is built around them). For paid ones the server says it.
        var ours = Account.IsOurs(ep.BaseUrl);
        // A key saved in Settings works without signing in.
        var locked = Offline.On && !Account.IsNear(ep.BaseUrl) ? "offline" : !ours || Account.Allows(ep.Model) ? "" : Account.SignedIn ? "subscribe" : ep.KeySet ? "" : "signin";
        var sold = ours ? Account.Price(ep.Model) : null;
        if (locked.Length == 0 && sold is { Off: true })
            locked = "off";
        var size = SizeInName(display);
        return new ModelChoice
        {
            Locked = locked,
            Sees = sold?.Sees ?? true,
            Tools = sold?.Tools ?? !ep.JsonTools,
            Vision = sold?.Sees ?? true,
            Size = size.Length > 0 ? size : SizeInName(ep.Model),
            // Where it runs is said by the heading and the badge.
            Label = display,
            Provider = "openai",
            Model = ep.Model,
            EndpointId = ep.Id,
            ContextLength = ep.ContextLength,
            Ours = ours,
            Near = !ours && Account.IsNear(ep.BaseUrl),
            JsonTools = ep.JsonTools,
        };
    }

    void ShowBanner(string text, InfoBarSeverity severity, string? actionText = null, Action? action = null)
    {
        Banner.Message = text;
        Banner.Severity = severity;
        _bannerAction = action;
        _lockShown = false;
        if (actionText != null && action != null)
        {
            if (_bannerButton == null)
            {
                _bannerButton = new Button { Style = (Style)Application.Current.Resources["PrimaryButton"], HorizontalAlignment = HorizontalAlignment.Right };
                _bannerButton.Click += (_, _) => _bannerAction?.Invoke();
            }
            _bannerButton.Content = actionText;
            Banner.ActionButton = _bannerButton;
        }
        else
        {
            Banner.ActionButton = null;
        }
        Banner.IsOpen = true;
        var version = ++_bannerVersion;
        if (severity is InfoBarSeverity.Success or InfoBarSeverity.Informational)
        {
            _ = Task.Delay(action == null ? 4000 : 9000).ContinueWith(_ => _queue.TryEnqueue(() =>
            {
                if (version == _bannerVersion)
                    Banner.IsOpen = false;
            }));
        }
    }

    async void ReloadModels_Click(object sender, RoutedEventArgs e) => await ReloadModels();

    static string ProjectsRoot => Environment.GetEnvironmentVariable("NOFILTERGPT_DATA") is { Length: > 0 }
        ? Path.Combine(UiSettings.DirectoryPath, "Projects")        // test copies stay out of the user's documents
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "NoFilterGPT Code", "Projects");

    static bool IsOwnProject(string folder) =>
        folder.StartsWith(ProjectsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
        || folder.Equals(UiSettings.DefaultWorkspace(), StringComparison.OrdinalIgnoreCase);

    // "Make a 3D snake game!" -> ...\Projects\make-a-3d-snake-game, with a number when that is taken.
    public static string NewProjectFolder(string text)
    {
        var words = System.Text.RegularExpressions.Regex.Replace(text.ToLowerInvariant(), @"[^\p{L}\p{N}]+", "-").Trim('-');
        if (words.Length > 40)
            words = words[..40].TrimEnd('-');
        if (words.Length == 0 || System.Text.RegularExpressions.Regex.IsMatch(words, "^(con|prn|aux|nul|com[0-9]|lpt[0-9])$"))
            words = "project";
        var folder = Path.Combine(ProjectsRoot, words);
        for (var n = 2; Directory.Exists(folder) || File.Exists(folder); n++)
            folder = Path.Combine(ProjectsRoot, words + "-" + n);
        return folder;
    }

    // The new project gets its real name from the first message. Pictures pasted before that are already in it and move along.
    void SettleProject(string message)
    {
        if (!_newProject)
            return;
        var from = _workspace;
        var to = NewProjectFolder(message.Split('\n')[0]);
        if (Directory.Exists(from))
        {
            try
            {
                Directory.Move(from, to);
                for (var i = 0; i < _attachments.Count; i++)
                    if (_attachments[i].StartsWith(from + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        _attachments[i] = to + _attachments[i][from.Length..];
            }
            catch (Exception) { to = from; }    // in use: keep the working name
        }
        Workspace = to;
        ShowWorkspace();
    }

    // Clears the page for a new chat. folder = null keeps the project that is open.
    public void StartChat(string? folder, bool fresh = false)
    {
        CloseFind();
        _opening++;
        ForgetOlder();
        _session = null;
        _local = null;
        if (folder != null)
        {
            CloseBrowser();
            StopPreview();
            _lastHtml = null;
            if (fresh)
            {
                _workspace = folder;
                _newProject = true;
            }
            else
                Workspace = folder;
            ShowWorkspace();
            if (FilesTree.Visibility == Visibility.Visible)
                FillFiles();
        }
        Transcript.Children.Clear();
        _userBubbles = 0;
        _cards.Clear();
        _lastCard = null;
        StepText.Text = "";
        Sessions.SelectedItem = null;
        RenderTasks("");
        RefreshUndo();
        PaintTokens(0, 0, true, 0);
        Prompt.Focus(FocusState.Programmatic);
    }

    // While this chat is working, a new one opens beside it; this one carries on in the background.
    void NewChat(string? folder, bool fresh = false)
    {
        var page = _busy ? BesidePage?.Invoke() : this;
        if (page == null)
        {
            ShowBanner("Four chats are working already. Wait until one is done, or stop one.", InfoBarSeverity.Warning);
            return;
        }
        page.StartChat(folder ?? (page == this ? null : _workspace), fresh);
    }

    void NewChat_Click(object sender, RoutedEventArgs e) => NewChat(NewProjectFolder("new-project"), fresh: true);
    void NewChatHere_Click(object sender, RoutedEventArgs e) => NewChat(null);

    async void NewChatFolder_Click(object sender, RoutedEventArgs e)
    {
        if (await PickFolder() is { } folder)
            NewChat(folder);
    }

    public void OpenChat(string id)
    {
        if (Sessions.Items.OfType<ListViewItem>().FirstOrDefault(i => i.Tag as string == id) is { } item)
            Sessions.SelectedItem = item;
    }

    // Marks the chat this page holds in the list again, without opening anything.
    void ReselectOwn()
    {
        _loadingSessions = true;
        Sessions.SelectedItem = Sessions.Items.OfType<ListViewItem>().FirstOrDefault(i => i.Tag as string == ChatId);
        _loadingSessions = false;
    }

    int _opening;

    async void Sessions_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSessions)
            return;
        if (Sessions.SelectedItem is not ListViewItem item || item.Tag is not string id)
            return;
        if (id == ChatId)
            return;
        // Open in another page (it may be working there): show that one. Busy here: open the chat beside this one.
        if (ShowChat?.Invoke(id) == true)
        {
            ReselectOwn();
            return;
        }
        if (_busy)
        {
            ReselectOwn();
            if (BesidePage?.Invoke() is { } page)
                page.OpenWhenReady(id);
            else
                ShowBanner("Four chats are working already. Wait until one is done, or stop one.", InfoBarSeverity.Warning);
            return;
        }
        try
        {
            // Reading a long chat takes a moment; the window stays alive meanwhile.
            var ticket = ++_opening;
            var (local, messages) = await Task.Run(() => LocalSession.Load(id) is { } found ? (found, found.ForDisplay()) : (null, new List<ChatMessage>()));
            if (ticket != _opening)
                return;     // another chat was clicked, or a new one started
            if (_busy)
            {
                ReselectOwn();
                return;
            }
            if (local == null)
            {
                ShowBanner("That chat could not be opened.", InfoBarSeverity.Warning);
                return;
            }
            _local = local;
            var detail = new SessionDetail { Session = local.Info, Messages = messages };
            if (!string.IsNullOrWhiteSpace(detail.Session.Workspace) && Directory.Exists(detail.Session.Workspace))
            {
                if (!detail.Session.Workspace.Equals(_workspace, StringComparison.OrdinalIgnoreCase))
                {
                    StopPreview();
                    _lastHtml = null;
                }
                Workspace = detail.Session.Workspace;
                ShowWorkspace();
                if (FilesTree.Visibility == Visibility.Visible)
                    FillFiles();
                Settings.Save();
            }
            AutoApprove.IsChecked = detail.Session.AutoApprove;
            SelectModel(detail.Session.Provider, detail.Session.Model, detail.Session.EndpointId);
            _context = detail.Session.ContextLength;
            _costKnown = detail.Session.CostKnown || detail.Session.Provider == "ollama";
            PaintTokens(detail.Session.TotalTokens, detail.Session.CostUsd, _costKnown, detail.Session.LastPrompt);
            RenderHistory(detail.Messages);
            RefreshUndo();
            FindFromSearch(id);
            CarryOn(id);
        }
        catch (Exception ex)
        {
            ShowBanner(ex.Message, InfoBarSeverity.Error);
        }
    }

    // The list of a page that was just made is still being read.
    async void OpenWhenReady(string id)
    {
        for (var i = 0; i < 50 && Sessions.Items.Count == 0; i++)
            await Task.Delay(100);
        OpenChat(id);
    }

    void Models_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_fillingModels)
            return;
        if (SelectedModel is not { IsHeader: false, Model.Length: > 0 } choice)
            return;
        Settings.Provider = choice.Provider;
        Settings.Model = choice.Model;
        Settings.EndpointId = choice.EndpointId;
        if (choice.ContextLength > 0)
            _context = choice.ContextLength;
        Settings.Save();
        PaintWhere();
        if (Blind(choice) && _attachments.Any(IsImage))
            TellFileOnly();
    }

    // ---- The model list: search, filters, sizes ------------------------------------------------------------------

    readonly List<(Microsoft.UI.Xaml.Controls.Primitives.ToggleButton Chip, Func<ModelChoice, bool> Fits, string Group)> _chips = [];

    static readonly (string Name, double From, double To)[] Sizes =
    [
        ("Any size", 0, double.MaxValue),
        ("Small, up to 4B", 0, 4.6),
        ("Medium, 5B to 15B", 4.6, 16),
        ("Large, 16B to 40B", 16, 41),
        ("Very large, over 40B", 41, double.MaxValue),
    ];

    // "8.2B \u00B7 4.9 GB" -> 8.2, "494M" -> 0.494. 0 = the size is not known.
    static double Billions(ModelChoice c)
    {
        var m = System.Text.RegularExpressions.Regex.Match(c.Size, @"^([\d.]+)\s*([BM])");
        return m.Success && double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n)
            ? m.Groups[2].Value == "B" ? n : n / 1000 : 0;
    }

    void BuildModelFilters()
    {
        void Chip(string name, string group, Func<ModelChoice, bool> fits)
        {
            var chip = new Microsoft.UI.Xaml.Controls.Primitives.ToggleButton { Content = name, FontSize = 12.5, CornerRadius = new CornerRadius(15), Height = 30, Padding = new Thickness(12, 0, 12, 0) };
            foreach (var state in new[] { "", "PointerOver", "Pressed" })
            {
                chip.Resources["ToggleButtonBackgroundChecked" + state] = Application.Current.Resources["AccentBrush"];
                chip.Resources["ToggleButtonForegroundChecked" + state] = Application.Current.Resources["TextBrush"];
                chip.Resources["ToggleButtonBorderBrushChecked" + state] = Application.Current.Resources["AccentBrush"];
            }
            chip.Click += (_, _) =>
            {
                // On your PC and Cloud exclude each other.
                if (chip.IsChecked == true && group.Length > 0)
                    foreach (var other in _chips.Where(c => c.Group == group && c.Chip != chip))
                        other.Chip.IsChecked = false;
                FillModelList();
            };
            ModelChips.Children.Add(chip);
            _chips.Add((chip, fits, group));
        }
        Chip("On your PC", "where", c => c.Provider == "ollama");
        Chip("Cloud", "where", c => c.Provider != "ollama" && !c.Near);
        Chip("Good for coding", "", c => c.Tools == true);
        Chip("Sees images", "", c => c.Sees == true);
        Chip("Fast here", "", c => c.Provider != "ollama" || Hardware.Rate(c.FileSize) == Fit.Fast);
        foreach (var size in Sizes)
            ModelSize.Items.Add(size.Name);
        ModelSize.SelectedIndex = 0;
    }

    void ShowChosenModel()
    {
        var c = SelectedModel;
        ModelShown.Content = c is { Model.Length: > 0 } ? ModelsDialog.ModelRowContent(c, brief: true)
            : new TextBlock { Text = "Choose a model", Foreground = (Brush)Application.Current.Resources["MutedBrush"] };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(ModelButton, "Model: " + (c?.Label ?? "none"));
    }

    DateTime _pricesAsked = DateTime.UtcNow;     // asked when the app starts

    void ModelFlyout_Opened(object sender, object e)
    {
        ModelPane.Width = Math.Clamp(_width - 80, 420, 760);
        ModelList.MaxHeight = Math.Clamp(ActualHeight - 300, 160, 520);
        FillModelList();
        ModelSearch.Focus(FocusState.Programmatic);
        // An app that stays open for days shows today's prices too.
        if (Account.SignedIn && !Offline.On && DateTime.UtcNow - _pricesAsked > TimeSpan.FromHours(1))
        {
            _pricesAsked = DateTime.UtcNow;
            _ = Account.Refresh();
        }
    }

    void ModelFilter_Changed(object sender, object e)
    {
        if (ModelSize.SelectedIndex >= 0)
            FillModelList();
    }

    void ModelSearch_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        // Enter takes the first one that is left.
        if (e.Key != VirtualKey.Enter || ModelList.Items.OfType<ListViewItem>().FirstOrDefault(i => i.Tag is ComboBoxItem) is not { Tag: ComboBoxItem first })
            return;
        e.Handled = true;
        ChooseModel(first);
    }

    void ModelList_ItemClick(object sender, ItemClickEventArgs e)
    {
        var row = e.ClickedItem as FrameworkElement;
        if ((row as ListViewItem ?? ModelList.Items.OfType<ListViewItem>().FirstOrDefault(i => i.Content == row))?.Tag is ComboBoxItem item)
            ChooseModel(item);
    }

    void ChooseModel(ComboBoxItem item)
    {
        Models.SelectedItem = item;
        ModelFlyout.Hide();
    }

    void FillModelList()
    {
        ModelList.Items.Clear();
        var on = _chips.Where(c => c.Chip.IsChecked == true).ToList();
        var size = Sizes[Math.Max(0, ModelSize.SelectedIndex)];
        var words = ModelSearch.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int shown = 0, all = 0, unknown = 0;
        ModelChoice? header = null;
        foreach (var item in Models.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is not ModelChoice c)
                continue;
            if (c.IsHeader)
            {
                header = c;
                continue;
            }
            if (c.Model.Length == 0)
                continue;
            all++;
            if (!on.All(f => f.Fits(c)) || !words.All(w => (c.Label + " " + c.Model).Contains(w, StringComparison.OrdinalIgnoreCase)))
                continue;
            if (ModelSize.SelectedIndex > 0)
            {
                var b = Billions(c);
                if (b <= 0)
                {
                    unknown++;
                    continue;
                }
                if (b < size.From || b >= size.To)
                    continue;
            }
            // A heading only appears when something under it is left.
            if (header != null)
            {
                // Not switched off, because that would fade it. It just cannot be clicked.
                var title = new ListViewItem
                {
                    Content = ModelsDialog.Heading(header), IsHitTestVisible = false, IsTabStop = false, Padding = new Thickness(0),
                    Margin = new Thickness(0, ModelList.Items.Count == 0 ? 0 : 14, 0, 4), HorizontalContentAlignment = HorizontalAlignment.Stretch,
                };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(title, header.Label + ", " + header.Terms);
                ModelList.Items.Add(title);
                header = null;
            }
            var chosen = ReferenceEquals(Models.SelectedItem, item);
            var line = Hand.On(new ListViewItem { Content = ModelsDialog.ModelRowContent(c), Tag = item, MinHeight = 42 });
            if (c.Provider == "ollama")
            {
                // Models on this PC can go: the bin at the end of the row, or a right click.
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var bin = Hand.On(new Button { Content = new FontIcon { Glyph = "\uE74D", FontSize = 13 }, Style = (Style)Application.Current.Resources["GhostButton"], Padding = new Thickness(8) });
                ToolTipService.SetToolTip(bin, "Delete from this PC");
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(bin, "Delete " + c.Label + " from this PC");
                bin.Click += (_, _) => _ = DeleteModel(c);
                Grid.SetColumn(bin, 1);
                row.Children.Add((UIElement)line.Content);
                row.Children.Add(bin);
                line.Content = row;
                line.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                var menu = new MenuFlyout();
                var delete = new MenuFlyoutItem { Text = "Delete from this PC" };
                delete.Click += (_, _) => _ = DeleteModel(c);
                menu.Items.Add(delete);
                line.ContextFlyout = menu;
            }
            if (chosen)
                line.Background = (Brush)Application.Current.Resources["LineBrush"];
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(line, Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(item) + (chosen ? " | chosen" : ""));
            ModelList.Items.Add(line);
            shown++;
        }
        ModelCount.Text = shown == all ? all + (all == 1 ? " model" : " models") : shown + " of " + all + " models"
            + (unknown > 0 ? " \u00B7 " + unknown + " left out because their size is not published" : "")
            + (shown == 0 ? ". Switch a filter off to see more." : "");
    }

    // One line under the model list that always says where the work happens.
    void PaintWhere()
    {
        ShowChosenModel();
        var c = SelectedModel;
        if (c is { Provider: "ollama", Model.Length: > 0 })
            KeepLocal();
        GetModelsButton.Visibility = Settings.RunLocal ? Visibility.Visible : Visibility.Collapsed;
        RunLocalButton.Visibility = Settings.RunLocal ? Visibility.Collapsed : Visibility.Visible;
        var loaded = LocalEngine.Loaded;
        var local = c is { Provider: "ollama", Model.Length: > 0 };
        var ready = local && loaded == c!.Label;
        WhereIcon.Glyph = local || c?.Near == true ? "\uE7F4" : "\uE753";     // a screen, or a cloud
        WhereIcon.Foreground = (Brush)Application.Current.Resources[ready ? "OkBrush" : "MutedBrush"];
        WhereText.Text = c == null || c.Model.Length == 0 ? "No model chosen"
            : _loading != null ? "Loading into your PC's memory\u2026"
            : local ? (ready ? "Loaded and running on your PC. The model does not send your chat anywhere."
                : loaded.Length > 0 ? "Runs on your PC. Loading it replaces " + loaded + "." : "Runs on your PC. Press Load, or just send a message.")
            : (!c.Paid ? "" : c.Price.Length > 0 ? c.Price + " " : c.Note + " ") + (c.Paid ? "Alternative Cloud: runs at another company through NoFilterGPT, not on your PC." : c.Ours ? "Runs on NoFilterGPT servers, not on your PC." : c.Provider == "cloudflare" ? "Runs at Cloudflare, not on your PC." : c.Near ? "Runs on your own server, on this PC or your network." : "Runs in the cloud, not on your PC.")
                + (loaded.Length > 0 ? " " + loaded + " is still in your PC's memory." : "");


        // Load when a model on this PC is chosen and not in memory; Unload whenever one is, also while a cloud model is chosen.
        var unload = ready || (!local && loaded.Length > 0);
        LoadButton.Visibility = local || unload || _loading != null ? Visibility.Visible : Visibility.Collapsed;
        LoadButton.IsEnabled = (!_busy && !LocalEngine.InUse) || _loading != null;
        LoadLabel.Text = _loading != null ? "Cancel" : unload ? "Unload" : "Load";
        LoadIcon.Glyph = _loading != null ? "\uE711" : unload ? "\uE7E8" : "\uE768";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(LoadButton, LoadLabel.Text + (_loading != null ? " loading" : " model"));
        ToolTipService.SetToolTip(LoadButton, _loading != null ? "Stop loading" : unload
            ? "Takes " + loaded + " out of memory, so games and other programs can use it" : "Puts the model in memory now, so the first answer comes quickly");
    }

    CancellationTokenSource? _loading;

    async void Load_Click(object sender, RoutedEventArgs e)
    {
        if (_loading != null)
        {
            _loading.Cancel();
            return;
        }
        if (_busy)
            return;
        var c = SelectedModel;
        if (c is not { Provider: "ollama", Model.Length: > 0 } || LocalEngine.Loaded == c.Label)
        {
            await Task.Run(LocalEngine.Stop);
            PaintWhere();
            return;
        }
        _loading = new CancellationTokenSource();
        PaintWhere();
        try
        {
            await LocalEngine.Start(c.Model, c.Label, _ => { }, _loading.Token);
            if (LocalEngine.TakeNote() is { Length: > 0 } note)
                ShowBanner(note, InfoBarSeverity.Warning);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ShowBanner(ex.Message, InfoBarSeverity.Error); }
        _loading.Dispose();
        _loading = null;
        PaintWhere();
    }

    async Task<string?> PickFolder()
    {
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");
        picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
        if (App.Window != null)
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.Window));
        return (await picker.PickSingleFolderAsync())?.Path;
    }

    async void ChangeFolder_Click(object sender, RoutedEventArgs e)
    {
        if (await PickFolder() is not { } folder)
            return;
        if (_busy)
        {
            NewChat(folder);
            return;
        }
        Workspace = folder;
        ShowWorkspace();
        Settings.Save();
        _session = null;
        _local = null;
    }

    // Enter sends, Shift+Enter inserts a newline.
    void Prompt_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (MentionKey(e))
            return;
        if (e.Key != VirtualKey.Enter)
            return;
        var shift = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift) & Windows.UI.Core.CoreVirtualKeyStates.Down) != 0;
        if (shift)
            return; // let the TextBox add the line break
        e.Handled = true;
        _ = Send();
    }

    // ---------- Image attach / paste ----------

    static readonly string[] ImageExts = [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp"];

    // Known not to see pictures. When nobody says, it may try: the agent copes if the model turns the picture down.
    static bool Blind(ModelChoice? c) => c is { IsHeader: false, Model.Length: > 0 } && (c.Sees == false || LocalAgent.TakesNoPictures(c.Model));

    // True when the chosen model cannot see pictures: says so, and the picture is not taken.
    bool RefusePicture()
    {
        if (!Blind(SelectedModel))
            return false;
        ShowBanner(SelectedModel!.Label + " cannot see pictures. To send one, choose a model marked \u201CSees images\u201D.", InfoBarSeverity.Warning,
            "Choose a model", () => { Banner.IsOpen = false; ModelFlyout.ShowAt(ModelButton); });
        return true;
    }

    async void Attach_Click(object sender, RoutedEventArgs e)
    {
        if (RefusePicture())
            return;
        try
        {
            var picker = new FileOpenPicker();
            foreach (var ext in ImageExts)
                picker.FileTypeFilter.Add(ext);
            picker.SuggestedStartLocation = PickerLocationId.PicturesLibrary;
            if (App.Window != null)
                InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.Window));
            var files = await picker.PickMultipleFilesAsync();
            foreach (var file in files)
            {
                if (Guarded(file.Path))
                    continue;
                var buffer = await FileIO.ReadBufferAsync(file);
                SaveAttachment(buffer.ToArray(), file.Name);
            }
        }
        catch (Exception ex)
        {
            ShowBanner("Could not attach the image: " + ex.Message, InfoBarSeverity.Error);
        }
    }

    async void Prompt_Paste(object sender, TextControlPasteEventArgs e)
    {
        try
        {
            var view = Clipboard.GetContent();
            if (view.Contains(StandardDataFormats.Text) && !view.Contains(StandardDataFormats.StorageItems) && ClipText.Read() is { } pasted && IsLong(pasted))
            {
                e.Handled = true;       // before anything is awaited, or the box takes it as well
                AddPasted(pasted);
                return;
            }
            if (view.Contains(StandardDataFormats.StorageItems))
            {
                var items = await view.GetStorageItemsAsync();
                var images = items.OfType<StorageFile>().Where(f => ImageExts.Contains(Path.GetExtension(f.Name).ToLowerInvariant())).ToList();
                if (images.Count > 0)
                {
                    e.Handled = true;
                    if (RefusePicture())
                        return;
                    foreach (var file in images)
                    {
                        if (Guarded(file.Path))
                            continue;
                        var buf = await FileIO.ReadBufferAsync(file);
                        SaveAttachment(buf.ToArray(), file.Name);
                    }
                    return;
                }
            }
            if (view.Contains(StandardDataFormats.Bitmap) && !view.Contains(StandardDataFormats.Text))
            {
                e.Handled = true;
                if (RefusePicture())
                    return;
                var reference = await view.GetBitmapAsync();
                using var stream = await reference.OpenReadAsync();
                var decoder = await BitmapDecoder.CreateAsync(stream);
                using var soft = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
                using var mem = new InMemoryRandomAccessStream();
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, mem);
                encoder.SetSoftwareBitmap(soft);
                await encoder.FlushAsync();
                mem.Seek(0);
                var buffer = new Windows.Storage.Streams.Buffer((uint)mem.Size);
                await mem.ReadAsync(buffer, (uint)mem.Size, InputStreamOptions.None);
                SaveAttachment(buffer.ToArray(), "screenshot.png");
            }
        }
        catch (Exception ex)
        {
            ShowBanner("Could not paste that: " + ex.Message, InfoBarSeverity.Error);
        }
    }

    void SaveAttachment(byte[] bytes, string suggestedName)
    {
        var dir = Path.Combine(Workspace, "attachments");
        Directory.CreateDirectory(dir);
        var ext = Path.GetExtension(suggestedName);
        if (string.IsNullOrEmpty(ext))
            ext = ".png";
        var stem = Path.GetFileNameWithoutExtension(suggestedName);
        if (stem.Length == 0)
            stem = "image";
        var path = Path.Combine(dir, stem + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ext.ToLowerInvariant());
        File.WriteAllBytes(path, bytes);
        _attachments.Add(path);
        RenderAttachments();
    }

    void RenderAttachments()
    {
        if (_draftReady)
            SaveDraft();
        AttachBar.Children.Clear();
        AttachBar.Visibility = _attachments.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        foreach (var path in _attachments.ToList())
        {
            FrameworkElement thumb;
            if (IsImage(path))
            {
                var picture = new Image { Width = 44, Height = 44, Stretch = Stretch.UniformToFill };
                try { picture.Source = new BitmapImage(new Uri(path)) { DecodePixelWidth = 88 }; }
                catch (Exception) { }
                thumb = picture;
            }
            else
            {
                thumb = new FontIcon { Glyph = Directory.Exists(path) ? "\uE8B7" : "\uE8A5", FontSize = 22, Width = 44, Height = 44, Foreground = (Brush)Application.Current.Resources["SoftBrush"] };
            }
            var remove = new Button
            {
                Content = "\u2715",
                Padding = new Thickness(6, 2, 6, 2),
                Style = (Style)Application.Current.Resources["QuietButton"],
            };
            var captured = path;
            remove.Click += (_, _) =>
            {
                _attachments.Remove(captured);
                RenderAttachments();
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            row.Children.Add(new Border { CornerRadius = new CornerRadius(4), Child = thumb });
            row.Children.Add(new TextBlock
            {
                Text = IsPasted(path) ? "Pasted text \u00B7 " + About(path) : Path.GetFileName(path),
                MaxWidth = 220,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)Application.Current.Resources["SoftBrush"],
                FontSize = 12,
            });
            row.Children.Add(remove);
            if (IsPasted(path))
            {
                row.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                row.Tapped += (_, _) => OpenPasted(captured);
                ToolTipService.SetToolTip(row, Glance(path));
            }
            AttachBar.Children.Add(new Border
            {
                Background = (Brush)Application.Current.Resources["CardBrush"],
                BorderBrush = (Brush)Application.Current.Resources["AccentBrush"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6),
                Child = row,
            });
        }
    }

    async void Send_Click(object sender, RoutedEventArgs e) => await Send();

    void Stop_Click(object sender, RoutedEventArgs e) => _run?.Cancel();

    void AddNote(string text)
    {
        var note = (TextBlock)AddBubble(text, user: false, error: false).Child;
        note.Foreground = (Brush)Application.Current.Resources["MutedBrush"];
        note.FontSize = 12.5;
        note.Tag = "thinking";   // never reformatted as markdown
    }

    // The self-check loop. After a run that changed a web page, the app reloads the preview, waits for it to
    // settle, and hands the agent what a person would see: a screenshot and the page's own errors. The agent
    // either answers OK or fixes things, and then it is checked again, up to three rounds.
    async Task SelfCheck(LocalEndpoint endpoint, ModelChoice choice, string request, int steps, CancellationToken cancel)
    {
        for (var round = 1; round <= 3; round++)
        {
            Drain();
            if (!Settings.SelfCheck || cancel.IsCancellationRequested || !_runTouchedSite || _local == null)
                return;
            if (_shotSinceEdit)
                return;     // it took its own screenshot after the last edit; no need to show it the same page again
            _runTouchedSite = false;
            ++_previewTicket;                       // drop any reload still waiting on its debounce
            SetWorking("Checking the page\u2026");
            using var held = await UsePage(cancel);
            UnfoldPreview();
            await AutoPreview("self check");
            var core = await LiveCore();
            if (core == null || _lastHtml == null || _preview == null)
                return;

            // Reload and wait for the page to finish, then a little longer for scripts and models to load.
            var loaded = new TaskCompletionSource();
            void OnDone(Microsoft.Web.WebView2.Core.CoreWebView2 s, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs a) => loaded.TrySetResult();
            core.NavigationCompleted += OnDone;
            try
            {
                Reopen(core);
                await Task.WhenAny(loaded.Task, Task.Delay(8000, cancel));
            }
            finally
            {
                core.NavigationCompleted -= OnDone;
            }
            await Task.Delay(2500, cancel);

            var errors = _pageErrors.ToList();
            var images = new List<ImagePart>();
            if (choice.Ours || choice.Vision)
            {
                // These models read images. Others get the errors only.
                try
                {
                    var picture = await PageCalls.Picture(core, cancel);
                    var dir = Path.Combine(Path.GetTempPath(), "nofiltergpt-checks");
                    Directory.CreateDirectory(dir);
                    var file = Path.Combine(dir, "check.png");
                    await File.WriteAllBytesAsync(file, picture, cancel);
                    images.Add(await EncodeImage(file));
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (TimeoutException)
                {
                    errors.Insert(0, await NoAnswer());
                }
                catch (Exception ex)
                {
                    App.LogCrash("SelfCheck capture", ex);
                }
            }
            held.Dispose();      // the agent may want the page itself now
            var page = Path.GetFileName(_lastHtml);
            foreach (var error in errors.Take(6))
                ProblemLog.Write("page_error", choice.Model, Workspace, page + ": " + error);
            if (errors.Count == 0 && images.Count == 0)
                return;

            var asked = request.Length > 600 ? request[..600] + "\u2026" : request;
            var check = LocalAgent.CheckMarker + " The app loaded " + page + " in the live preview after your changes."
                + (images.Count > 0 ? " The attached screenshot is exactly what it looks like right now." : "")
                + (errors.Count > 0
                    ? "\nThe page reported these errors:\n- " + string.Join("\n- ", errors.Take(8))
                    : "\nThe page reported no errors.")
                + "\nThe user asked for: \"" + asked + "\""
                + "\nIf the page works and shows what was asked for, reply with just: OK"
                + "\nIf anything is wrong (an error above, a blank or black page, something missing, cut off or in the wrong place), fix it now with your tools.";
            AddNote("\U0001F50D Checking the page: " + (images.Count > 0 ? "screenshot, " : "")
                + (errors.Count == 0 ? "no page errors" : errors.Count + " page error" + (errors.Count == 1 ? "" : "s"))
                + (round > 1 ? " (round " + round + ")" : ""));
            _sawTool = false;
            _live = null;
            SetWorking("The agent is looking at its page\u2026");
            await _agent.Run(_local, endpoint, check, images, steps, Settings.AutoApprove, Post, ConfirmCommand, TakeQueued, cancel);
            Drain();
            if (!_sawTool)
                return;     // it answered without changing anything: done
            if (round == 3 && _runTouchedSite)
                ProblemLog.Write("self_check_gave_up", choice.Model, Workspace, page + " still being changed after 3 check rounds.");
        }
    }

    // ---------- layout: the page or file takes the room, the chat sits beside it ----------

    bool _leftPinned;       // the user chose to show or hide the left column; stop doing it automatically

    bool _rightOpen;
    double _width = 1400;

    void ShowRightPane(bool show)
    {
        _rightOpen = show;
        Adapt(_width);
    }

    // The layout follows the window. Wide: chats, conversation and page side by side. Medium: the chats column
    // makes way for the page. Narrow: the page gets most of the room and the conversation becomes a slim side column.
    void Adapt(double width)
    {
        if (width <= 0)
            return;
        _width = width;
        var share = width >= 1500 ? 1.7 : width >= 1050 ? 1.4 : 1.15;
        if (Settings.PreviewShare is > 0.05 and < 0.95)      // dragged by the user
            share = Settings.PreviewShare / (1 - Settings.PreviewShare);
        PreviewColumn.MinWidth = _rightOpen ? LeastPreview : 0;
        _grip.Visibility = _rightOpen ? Visibility.Visible : Visibility.Collapsed;
        PreviewColumn.Width = _rightOpen ? new GridLength(share, GridUnitType.Star) : new GridLength(0);
        ChatColumn.MinWidth = width < 820 ? 240 : 340;
        // In a small window the model's name matters more than the words on the buttons.
        GetModelsLabel.Visibility = PreviewLabel.Visibility = width < 980 ? Visibility.Collapsed : Visibility.Visible;
        StatsColumn.Width = new GridLength(width < 820 ? 0 : 236);
        if (!_leftPinned)
            SetLeft(_rightOpen ? width >= 1700 : width >= 760);
        // With nothing beside it, the conversation stays a readable width instead of stretching edge to edge.
        TranscriptHost.MaxWidth = _rightOpen ? double.PositiveInfinity : 980;
    }

    void SetLeft(bool show)
    {
        LeftColumn.Width = new GridLength(show ? 220 : 0);
        LeftPane.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    void ToggleLeft_Click(object sender, RoutedEventArgs e)
    {
        _leftPinned = true;
        SetLeft(LeftPane.Visibility != Visibility.Visible);
    }

    // ---------- undo ----------

    const string UndoMarker = "[Undo]";

    void RefreshUndo()
    {
        RefreshChanges();
        var cp = _local != null && !_busy ? Checkpoint.Latest(_local.Info.Id) : null;
        UndoButton.IsEnabled = cp != null;
        ToolTipService.SetToolTip(UndoButton, cp == null
            ? "Nothing to undo. Undo puts back the files a run changed."
            : "Undo the file changes of: " + cp.Title + " (" + cp.Count + " file" + (cp.Count == 1 ? "" : "s") + ")");
    }

    // Files that were edited after the agent was done with them. Null = leave everything alone, true = keep those edits.
    async Task<bool?> KeepEdits(List<string> edited)
    {
        if (edited.Count == 0)
            return false;
        var some = string.Join("\n", edited.Take(8).Select(f => "\u2022 " + f)) + (edited.Count > 8 ? "\n\u2022 and " + (edited.Count - 8) + " more" : "");
        var dialog = new ContentDialog
        {
            Title = edited.Count == 1 ? "You edited a file after this run" : "You edited files after this run",
            Content = new TextBlock
            {
                Text = some + "\n\nUndoing " + (edited.Count == 1 ? "it" : "them") + " would also remove your own edits. Keep your edits to undo only the other files.",
                TextWrapping = TextWrapping.Wrap,
            },
            PrimaryButtonText = "Keep my edits",
            SecondaryButtonText = "Undo everything",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };
        return await dialog.ShowAsync() switch { ContentDialogResult.Primary => true, ContentDialogResult.Secondary => false, _ => null };
    }

    async void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _local == null || Checkpoint.Latest(_local.Info.Id) is not { } cp)
            return;
        var chat = _local;
        bool? keep;
        try { keep = await KeepEdits(await Task.Run(cp.EditedSince)); }
        catch (Exception) { return; }       // another window of the app is open
        if (keep is not { } keepEdited || _busy || _local != chat)
            return;
        var files = cp.Restore(keepEdited);
        if (files.All(f => f.EndsWith(Checkpoint.KeptNote)))
        {
            AddNote("\u21A9 Nothing was undone. The files hold your own edits, and those were kept.");
            RefreshUndo();
            return;
        }
        if (files.All(f => f.EndsWith(Checkpoint.StuckNote)))
        {
            AddNote("\u21A9 Nothing was undone yet: another program has " + (files.Count == 1 ? "the file" : "the files") + " open. Close it and press Undo again.");
            RefreshUndo();
            return;
        }
        var summary = "The file changes of the run “" + cp.Title + "” were undone: " + string.Join(", ", files) + ".";
        // The model has to know, or it will keep believing its edits are in place.
        _local.Messages.Add(new System.Text.Json.Nodes.JsonObject { ["role"] = "user", ["content"] = UndoMarker + " " + summary + " The files are back to how they were before that run" + (keepEdited ? ", except those kept with the user's edits: read them again before you change them" : "") + ". Do not redo those changes unless asked." });
        _local.Save();
        AddNote("↩ " + summary);
        RefreshUndo();
        if (_web?.CoreWebView2 != null && _preview != null)
            _web.CoreWebView2.Reload();
        if (FilesTree.Visibility == Visibility.Visible)
            FillFiles();
    }

    // ---------- task checklist ----------

    void RenderTasks(string json)
    {
        TasksList.Children.Clear();
        TasksPanel.Visibility = Visibility.Collapsed;
        if (json.Trim().Length == 0)
            return;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
                return;
            var res = Application.Current.Resources;
            int total = 0, done = 0;
            foreach (var task in doc.RootElement.EnumerateArray())
            {
                if (task.ValueKind != JsonValueKind.Object)
                    continue;
                var text = task.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? "" : "";
                var status = task.TryGetProperty("status", out var st) && st.ValueKind == JsonValueKind.String ? st.GetString() ?? "" : "pending";
                total++;
                if (status == "done")
                    done++;
                if (total > 12)
                    continue;
                TasksList.Children.Add(new TextBlock
                {
                    Text = (status == "done" ? "☑  " : status == "doing" ? "▶  " : "☐  ") + text,
                    FontSize = 13,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    FontWeight = status == "doing" ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
                    Foreground = (Brush)res[status == "done" ? "MutedBrush" : status == "doing" ? "TextBrush" : "SoftBrush"],
                });
            }
            if (total == 0)
                return;
            if (total > 12)
                TasksList.Children.Add(new TextBlock { Text = "… " + (total - 12) + " more", FontSize = 12, Foreground = (Brush)res["MutedBrush"] });
            TasksTitle.Text = "Plan · " + done + " of " + total + " done";
            TasksPanel.Visibility = Visibility.Visible;
        }
        catch (JsonException)
        {
        }
    }

    // ---------- files panel ----------

    sealed class FileNode(string path, bool isDir)
    {
        public string Path { get; } = path;
        public bool IsDir { get; } = isDir;
        public override string ToString() => (IsDir ? "\U0001F4C1 " : "") + System.IO.Path.GetFileName(Path);
    }

    static readonly string[] HiddenDirs = [".git", "node_modules", "bin", "obj", "__pycache__", ".venv", "venv"];

    void ChatsTab_Click(object sender, RoutedEventArgs e) => ShowTab(files: false);

    void FilesTab_Click(object sender, RoutedEventArgs e) => ShowTab(files: true);

    void FilesRefresh_Click(object sender, RoutedEventArgs e) => FillFiles();

    void ShowTab(bool files)
    {
        var res = Application.Current.Resources;
        ChatsTab.Style = (Style)res[files ? "GhostButton" : "TabOn"];
        FilesTab.Style = (Style)res[files ? "TabOn" : "GhostButton"];
        Sessions.Visibility = files ? Visibility.Collapsed : Visibility.Visible;
        SearchArea.Visibility = files ? Visibility.Collapsed : Visibility.Visible;
        FilesTree.Visibility = files ? Visibility.Visible : Visibility.Collapsed;
        FilesRefresh.Visibility = files ? Visibility.Visible : Visibility.Collapsed;
        if (files)
            FillFiles();
    }

    void FillFiles()
    {
        FilesTree.RootNodes.Clear();
        foreach (var node in ChildNodes(Workspace))
            FilesTree.RootNodes.Add(node);
    }

    static List<TreeViewNode> ChildNodes(string dir)
    {
        var nodes = new List<TreeViewNode>();
        try
        {
            foreach (var d in Directory.GetDirectories(dir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                if (HiddenDirs.Contains(System.IO.Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
                    continue;
                nodes.Add(new TreeViewNode { Content = new FileNode(d, true), HasUnrealizedChildren = true });
            }
            foreach (var f in Directory.GetFiles(dir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Take(400))
                nodes.Add(new TreeViewNode { Content = new FileNode(f, false) });
        }
        catch (Exception) { }
        return nodes;
    }

    void FilesTree_Expanding(TreeView sender, TreeViewExpandingEventArgs args)
    {
        if (!args.Node.HasUnrealizedChildren || args.Node.Content is not FileNode { IsDir: true } dir)
            return;
        foreach (var child in ChildNodes(dir.Path))
            args.Node.Children.Add(child);
        args.Node.HasUnrealizedChildren = false;
    }

    string? _shownFile;

    async void FilesTree_ItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is not TreeViewNode { Content: FileNode node } treeNode)
            return;
        if (node.IsDir)
        {
            treeNode.IsExpanded = !treeNode.IsExpanded;
            return;
        }
        var ext = System.IO.Path.GetExtension(node.Path).ToLowerInvariant();
        if (ext is ".html" or ".htm")
        {
            _previewDismissed = false;
            await OpenPage(node.Path);
            return;
        }
        ShowFile(node.Path);
    }

    void ShowFile(string path)
    {
        _shownFile = path;
        _shownChange = null;
        DiffList.Visibility = Visibility.Collapsed;
        DiffList.ItemsSource = null;
        FileScroll.Visibility = Visibility.Visible;
        FileMode.Content = "Show changes";
        FileMode.Visibility = _changes.Any(c => c.Counted && c.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) ? Visibility.Visible : Visibility.Collapsed;
        FilePaneTitle.Text = System.IO.Path.GetRelativePath(Workspace, path);
        FileText.Text = "";
        FileImage.Visibility = Visibility.Collapsed;
        FileText.Visibility = Visibility.Visible;
        try
        {
            var info = new FileInfo(path);
            var ext = info.Extension.ToLowerInvariant();
            if (ImageExts.Contains(ext) || ext == ".svg")
            {
                FileImage.Source = ext == ".svg" ? new SvgImageSource(new Uri(path)) : new BitmapImage(new Uri(path));
                FileImage.Visibility = Visibility.Visible;
                FileText.Visibility = Visibility.Collapsed;
            }
            else if (info.Length > 400_000)
                FileText.Text = "This file is " + (info.Length / 1024) + " KB, too large to show here. Use Show in folder.";
            else
            {
                var bytes = File.ReadAllBytes(path);
                FileText.Text = Array.IndexOf(bytes, (byte)0, 0, Math.Min(bytes.Length, 4000)) >= 0
                    ? "This is a binary file (" + bytes.Length + " bytes)."
                    : System.Text.Encoding.UTF8.GetString(bytes);
            }
        }
        catch (Exception ex)
        {
            FileText.Text = "Could not read the file: " + ex.Message;
        }
        if (_apart == null)
            PreviewPane.Visibility = Visibility.Collapsed;
        FilePane.Visibility = Visibility.Visible;
        Arrange();
    }

    void FileClose_Click(object sender, RoutedEventArgs e)
    {
        FilePane.Visibility = Visibility.Collapsed;
        if (_preview != null || _browser != null)
            PreviewPane.Visibility = Visibility.Visible;
        Arrange();
    }

    void FileReveal_Click(object sender, RoutedEventArgs e)
    {
        if (_shownFile == null)
            return;
        try { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + _shownFile + "\"") { UseShellExecute = false }); }
        catch (Exception) { }
    }

    // ---------- the page_action tool: the agent operates the page in the preview ----------

    // ---- The agent's own browser -------------------------------------------------------------------------------

    AgentBrowser? _browser;

    async Task<(string Text, ImagePart? Picture)> UseBrowser(JsonElement args, bool viaProxy, Func<string, string, Task<bool>> approve, CancellationToken cancel)
    {
        await OnUi(() =>
        {
            if (_browser == null)
            {
                _browser = new AgentBrowser();
                _browser.CloseAsked += CloseBrowser;
                _browser.ApartAsked += MovePreview;
                _browser.ShowApart(_apart != null);
                BrowserHost.Child = _browser;
            }
            if (_apart == null)
                FilePane.Visibility = Visibility.Collapsed;
            UnfoldPreview();
            BrowserHost.Visibility = Visibility.Visible;
            PreviewPane.Visibility = Visibility.Visible;
            Arrange();
            SetWorking("Using the browser\u2026");
        });
        string text;
        byte[]? picture;
        using (await UsePage(cancel))
            (text, picture) = await _browser!.Act(args, viaProxy || Settings.BrowserProxy && Settings.PreferProxy, approve, cancel);
        if (picture == null)
            return (text, null);
        var folder = Path.Combine(Path.GetTempPath(), "nofiltergpt-checks");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "browser-" + Guid.NewGuid().ToString("N")[..8] + ".png");
        await File.WriteAllBytesAsync(file, picture, cancel);
        var done = new TaskCompletionSource<ImagePart>();
        _queue.TryEnqueue(async () =>
        {
            try { done.TrySetResult(await EncodeImage(file)); }
            catch (Exception ex) { done.TrySetException(ex); }
        });
        try { return (text, await done.Task); }
        finally { try { File.Delete(file); } catch (Exception) { } }
    }

    void CloseBrowser()
    {
        _browser?.Shut();
        _browser = null;
        BrowserHost.Child = null;
        BrowserHost.Visibility = Visibility.Collapsed;
        // The site preview is under it; without one the pane goes away.
        if (_preview == null)
        {
            PreviewPane.Visibility = Visibility.Collapsed;
            CloseApart();
            Arrange();
        }
    }

    Task<string> AgentPageAction(JsonElement args, CancellationToken cancel)
    {
        var done = new TaskCompletionSource<string>();
        if (!_queue.TryEnqueue(async () =>
        {
            try
            {
                using var held = await UsePage(cancel);
                try { done.TrySetResult(await DoPageAction(args, cancel)); }
                catch (TimeoutException) { done.TrySetResult("error: " + await NoAnswer()); }
            }
            catch (OperationCanceledException) { done.TrySetCanceled(); }
            catch (Exception ex) { done.TrySetResult("error: " + ex.Message); }
        }))
            done.TrySetResult("error: the window is closed");
        return done.Task;
    }

    static string ArgText(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var v)
            ? (v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ValueKind is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False ? v.ToString() : "")
            : "";

    async Task<string> DoPageAction(JsonElement args, CancellationToken cancel)
    {
        // A page that was just written is shown half a second later. Without this wait a click landed on the old one.
        await Settled(cancel);
        UnfoldPreview();
        if (_web?.CoreWebView2 == null || _preview == null)
        {
            // Nothing is showing: open the newest page first.
            var page = _lastHtml != null && File.Exists(_lastHtml) ? _lastHtml
                : PreviewServer.FindSite(Workspace) is { } site ? System.IO.Path.Combine(site, "index.html") : null;
            if (page == null || !await OpenPage(page))
                return "error: there is no page in the preview. Write an .html file first.";
            await Settled(cancel);
        }
        if (_web?.CoreWebView2 is not { } core)
            return "error: the live preview could not be opened, so the page cannot be used right now. Try once more.";
        var action = ArgText(args, "action").ToLowerInvariant();
        var selector = ArgText(args, "selector");
        var before = _pageErrors.Count;
        string result;
        SetWorking("Using the page: " + action + "…");

        async Task<(double X, double Y, string What)?> Locate()
        {
            if (selector.Length == 0)
            {
                return double.TryParse(ArgText(args, "x"), System.Globalization.CultureInfo.InvariantCulture, out var px)
                    && double.TryParse(ArgText(args, "y"), System.Globalization.CultureInfo.InvariantCulture, out var py) ? (px, py, "the point") : null;
            }
            var js = "(()=>{const e=document.querySelector(" + JsonSerializer.Serialize(selector) + ");if(!e)return null;e.scrollIntoView({block:'center',inline:'center'});const r=e.getBoundingClientRect();return {x:r.x+r.width/2,y:r.y+r.height/2,tag:e.tagName.toLowerCase(),text:(e.innerText||e.value||'').slice(0,40)};})()";
            var raw = await PageCalls.Script(core, js, cancel);
            if (raw is "null" or "" or "undefined")
                return null;
            using var doc = JsonDocument.Parse(raw);
            var r = doc.RootElement;
            return (r.GetProperty("x").GetDouble(), r.GetProperty("y").GetDouble(), "<" + r.GetProperty("tag").GetString() + "> “" + r.GetProperty("text").GetString() + "”");
        }

        async Task Click(double x, double y)
        {
            foreach (var type in new[] { "mouseMoved", "mousePressed", "mouseReleased" })
                await PageCalls.Tool(core, "Input.dispatchMouseEvent", JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    ["type"] = type, ["x"] = x, ["y"] = y, ["button"] = "left", ["buttons"] = type == "mousePressed" ? 1 : 0, ["clickCount"] = type == "mouseMoved" ? 0 : 1,
                }), cancel);
        }

        switch (action)
        {
            case "click":
            {
                var at = await Locate();
                if (at == null)
                    return selector.Length > 0 ? "error: nothing on the page matches the selector " + selector : "error: give a selector, or x and y";
                await Click(at.Value.X, at.Value.Y);
                result = "Clicked " + at.Value.What + " at (" + Math.Round(at.Value.X) + ", " + Math.Round(at.Value.Y) + ").";
                break;
            }
            case "type":
            {
                var text = ArgText(args, "text");
                if (selector.Length > 0)
                {
                    var at = await Locate();
                    if (at == null)
                        return "error: nothing on the page matches the selector " + selector;
                    await Click(at.Value.X, at.Value.Y);
                }
                await PageCalls.Tool(core, "Input.insertText", JsonSerializer.Serialize(new Dictionary<string, string> { ["text"] = text }), cancel);
                result = "Typed “" + (text.Length > 60 ? text[..60] + "…" : text) + "”" + (selector.Length > 0 ? " into " + selector : " into the focused element") + ".";
                break;
            }
            case "press":
            {
                var key = ArgText(args, "key");
                if (key.Length == 0)
                    return "error: key is required, for example ArrowLeft, Space, Enter, a";
                var (name, code, vk, text) = KeyInfo(key);
                var hold = int.TryParse(ArgText(args, "hold_ms"), out var h) ? Math.Clamp(h, 20, 5000) : 60;
                var down = new Dictionary<string, object> { ["type"] = text.Length > 0 ? "keyDown" : "rawKeyDown", ["key"] = name, ["code"] = code, ["windowsVirtualKeyCode"] = vk, ["nativeVirtualKeyCode"] = vk };
                if (text.Length > 0)
                    down["text"] = text;
                await PageCalls.Tool(core, "Input.dispatchKeyEvent", JsonSerializer.Serialize(down), cancel);
                await Task.Delay(hold, cancel);
                await PageCalls.Tool(core, "Input.dispatchKeyEvent", JsonSerializer.Serialize(new Dictionary<string, object> { ["type"] = "keyUp", ["key"] = name, ["code"] = code, ["windowsVirtualKeyCode"] = vk, ["nativeVirtualKeyCode"] = vk }), cancel);
                result = "Pressed " + name + (hold > 100 ? " for " + hold + " ms" : "") + ".";
                break;
            }
            case "eval":
            {
                var script = ArgText(args, "script");
                if (script.Length == 0)
                    return "error: script is required";
                var raw = await PageCalls.Script(core, "(()=>{try{const v=(0,eval)(" + JsonSerializer.Serialize(script) + ");return typeof v==='undefined'?'undefined':(typeof v==='object'?JSON.stringify(v):String(v));}catch(e){return 'threw: '+e;}})()", cancel);
                string value;
                try { value = JsonSerializer.Deserialize<string>(raw) ?? raw; } catch (JsonException) { value = raw; }
                result = "Result: " + (value.Length > 3000 ? value[..3000] + "…" : value);
                break;
            }
            case "wait":
            {
                var script = ArgText(args, "script");
                if (script.Length == 0)
                    return "error: script is required: a JavaScript expression that becomes true when the page is ready";
                var most = double.TryParse(ArgText(args, "seconds"), System.Globalization.CultureInfo.InvariantCulture, out var s) ? Math.Clamp(s, 1, 60) : 30;
                SetWorking("Waiting for the page\u2026");
                var js = "(()=>{try{const v=(0,eval)(" + JsonSerializer.Serialize(script) + ");if(v&&typeof v.then==='function')return 'P';return (v?'1':'0')+(typeof v==='object'?JSON.stringify(v):String(v));}catch(e){return '0threw: '+e;}})()";
                var clock = System.Diagnostics.Stopwatch.StartNew();
                string first = "", now;
                while (true)
                {
                    var raw = await PageCalls.Script(core, js, cancel);
                    try { now = JsonSerializer.Deserialize<string>(raw) ?? "0" + raw; } catch (JsonException) { now = "0" + raw; }
                    if (now == "P")
                        return "error: the script gives a promise. Use an expression that is simply true or false, such as window.loaded === 9";
                    if (first.Length == 0)
                        first = now;
                    if (now.StartsWith('1') || clock.Elapsed.TotalSeconds >= most)
                        break;
                    await Task.Delay(250, cancel);
                }
                var value = now.Length > 1001 ? now[1..1001] + "\u2026" : now[1..];
                result = (now.StartsWith('1') ? "Ready after " + clock.Elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s. Value: " + value
                    : "error: still not true after " + (int)most + " s. Value: " + value + (first == now ? ". It did not change in that time, so waiting longer will hardly help: look for what holds it up" : "")) + ".";
                break;
            }
            case "read":
            {
                var raw = await PageCalls.Script(core, "document.title+'\\n'+(document.body?document.body.innerText:'')", cancel);
                string value;
                try { value = JsonSerializer.Deserialize<string>(raw) ?? ""; } catch (JsonException) { value = raw; }
                result = "Visible text of the page:\n" + (value.Length > 4000 ? value[..4000] + "…" : value);
                break;
            }
            default:
                return "error: action must be click, type, press, eval, wait or read";
        }
        await Task.Delay(450, cancel);
        var fresh = _pageErrors.Skip(before).Take(5).ToList();
        if (fresh.Count > 0)
            result += "\nThe page reported new errors after that:\n- " + string.Join("\n- ", fresh);
        if (action is "click" or "type" or "press")
        {
            _shotSinceEdit = false;
            result += "\nTake a screenshot (screenshot_page with no path) to see what changed.";
        }
        return result;
    }

    static (string Key, string Code, int Vk, string Text) KeyInfo(string key)
    {
        var k = key.Trim();
        switch (k.ToLowerInvariant())
        {
            case "arrowleft" or "left": return ("ArrowLeft", "ArrowLeft", 37, "");
            case "arrowup" or "up": return ("ArrowUp", "ArrowUp", 38, "");
            case "arrowright" or "right": return ("ArrowRight", "ArrowRight", 39, "");
            case "arrowdown" or "down": return ("ArrowDown", "ArrowDown", 40, "");
            case "space" or "spacebar": return (" ", "Space", 32, " ");
            case "enter" or "return": return ("Enter", "Enter", 13, "\r");
            case "escape" or "esc": return ("Escape", "Escape", 27, "");
            case "tab": return ("Tab", "Tab", 9, "");
            case "backspace": return ("Backspace", "Backspace", 8, "");
            case "shift": return ("Shift", "ShiftLeft", 16, "");
            case "control" or "ctrl": return ("Control", "ControlLeft", 17, "");
        }
        if (key == " ")
            return (" ", "Space", 32, " ");
        if (k.Length == 1 && char.IsLetter(k[0]))
            return (k, "Key" + char.ToUpperInvariant(k[0]), char.ToUpperInvariant(k[0]), k);
        if (k.Length == 1 && char.IsDigit(k[0]))
            return (k, "Digit" + k, k[0], k);
        return (k, k, 0, k.Length == 1 ? k : "");
    }

    // ---------- attachments of any kind ----------

    // A protected file goes on no message, whether it was picked, pasted, dropped, named with @ or chosen in the files window.
    bool Guarded(string path)
    {
        if (string.IsNullOrEmpty(path) || !Protected.Anywhere(path))
            return false;
        ShowBanner(Protected.Sorry(path), InfoBarSeverity.Warning);
        return true;
    }

    static bool IsImage(string path) => File.Exists(path) && ImageExts.Contains(Path.GetExtension(path).ToLowerInvariant());

    // The line added to a message so the agent knows which files came with it and where they are.
    string AttachedNote(List<string> paths)
    {
        if (paths.Count == 0)
            return "";
        var names = paths.Select(p => Path.GetRelativePath(Workspace, p).Replace('\\', '/') + (Directory.Exists(p) ? "/" : "")).ToList();
        return "\n\n[Attached in the project folder: " + string.Join(", ", names) + "]";
    }

    // A picture dropped on the window is also a file for the project, a logo for a page for example. That works with every model.
    void TellFileOnly() => ShowBanner(SelectedModel!.Label + " cannot see pictures. It can only use yours as a file, for example on a page.", InfoBarSeverity.Warning);

    void Page_DragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
            return;
        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "Add to the message";
        e.Handled = true;
    }

    // Files and folders dropped on the window are copied into the project so the agent can open them,
    // and listed on the message. Images are also sent as pictures.
    async void Page_Drop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
            return;
        e.Handled = true;
        var deferral = e.GetDeferral();
        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            var workspace = Workspace;
            foreach (var item in items)
            {
                if (Guarded(item.Path))
                    continue;
                if (item is StorageFile file)
                {
                    if (ImageExts.Contains(Path.GetExtension(file.Name).ToLowerInvariant()))
                    {
                        var buffer = await FileIO.ReadBufferAsync(file);
                        SaveAttachment(buffer.ToArray(), file.Name);
                        if (Blind(SelectedModel))
                            TellFileOnly();
                        continue;
                    }
                    var dir = Path.Combine(workspace, "attachments");
                    var target = Unique(Path.Combine(dir, file.Name));
                    var source = file.Path;
                    await Task.Run(() =>
                    {
                        Directory.CreateDirectory(dir);
                        File.Copy(source, target);
                    });
                    _attachments.Add(target);
                }
                else if (item is StorageFolder folder)
                {
                    var target = Unique(Path.Combine(workspace, folder.Name));
                    var source = folder.Path;
                    ShowBanner("Copying the folder " + folder.Name + " into the project…", InfoBarSeverity.Informational);
                    var copied = await Task.Run(() => CopyFolder(source, target));
                    ShowBanner(copied.Skipped > 0
                        ? "Copied " + copied.Files + " files from " + folder.Name + ". " + copied.Skipped + " were left out (over the 3,000-file or 300 MB limit, or in node_modules/.git)."
                        : "Copied " + copied.Files + " files from " + folder.Name + " into the project.", InfoBarSeverity.Success);
                    _attachments.Add(target);
                }
            }
            RenderAttachments();
            if (FilesTree.Visibility == Visibility.Visible)
                FillFiles();
            Prompt.Focus(FocusState.Programmatic);
        }
        catch (Exception ex)
        {
            ShowBanner("Could not add the dropped files: " + ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            deferral.Complete();
        }
    }

    // A mini-tool is built or changed in a chat of its own, in its folder.
    public async void BuildTool(string folder, string message, bool send)
    {
        var page = _busy ? BesidePage?.Invoke() : this;
        if (page == null)
        {
            ShowBanner("Four chats are working already. Wait until one is done, or stop one.", InfoBarSeverity.Warning);
            return;
        }
        page.StartChat(folder);
        page._attachments.Clear();
        page.RenderAttachments();
        page.SetPrompt(message);
        page.Prompt.Select(message.Length, 0);
        if (send)
            await page.Send();
    }

    // Words to try a mini-tool with. What is in the box already stays.
    public void Suggest(string words)
    {
        SetPrompt(Prompt.Text.Trim().Length > 0 ? Prompt.Text.TrimEnd() + "\n" + words : words);
        Prompt.Select(Prompt.Text.Length, 0);
        Prompt.Focus(FocusState.Programmatic);
    }

    public string ProjectFolder => _workspace;

    // ---------- offline mode ----------

    bool _runOnline;
    // The run that is going uses a model on the internet.
    public bool WorksOnline => _busy && _runOnline;
    public void StopWork() => _run?.Cancel();

    // A feature that cannot work without the internet was used while offline mode is on.
    void NeedsInternet(string what) =>
        ShowBanner(Offline.Sorry(what), InfoBarSeverity.Warning, "Go online", () => { Banner.IsOpen = false; Offline.Switch(false); });

    // Offline mode was switched: other models can be used now, and pages must be loaded again under the new rules.
    public async Task OfflineChanged()
    {
        VoiceLook();
        CloseBrowser();
        await ReloadModels();
        if (_web?.CoreWebView2 is { } core && _preview != null)
            core.Reload();
    }

    public void SayOffline()
    {
        if (!Offline.On)
            ShowBanner("You're online again.", InfoBarSeverity.Informational);
        else if (SelectedModel is { Provider: "ollama" } or { Locked: "", IsHeader: false })
            ShowBanner("Offline mode is on. Only models and tools on this PC are used.", InfoBarSeverity.Informational);
        else
            ShowBanner("Offline mode is on, but there is no model on this PC yet. Getting one needs the internet once.", InfoBarSeverity.Warning, "Go online", () => { Banner.IsOpen = false; Offline.Switch(false); });
    }

    // One question for the model that is chosen here, from a mini-tool the user made.
    public async Task<string> AskModel(string text, MiniTools.Picture? picture, CancellationToken cancel)
    {
        var said = "";
        await WithModel(async endpoint => said = await LocalAgent.AskOnce(endpoint, text, picture, cancel), picture != null, cancel);
        return said;
    }

    public bool SeesPictures => !Blind(SelectedModel);
    public string ModelName => SelectedModel is { IsHeader: false, Model.Length: > 0 } choice ? choice.Label : "";

    // The model that is chosen here, for work outside a chat.
    public async Task WithModel(Func<LocalEndpoint, Task> work, bool picture, CancellationToken cancel)
    {
        if (SelectedModel is not { IsHeader: false, Model.Length: > 0 } choice)
            throw new MiniTools.Refused("This tool asks the AI. Choose a model on the Code page first.");
        if (choice.Locked.Length > 0)
            throw new MiniTools.Refused("This tool asks the AI, and " + choice.Label + (choice.Locked == "offline" ? " needs the internet. Offline mode is on." : choice.Locked == "off" ? " is not available right now." : " needs NoFilterGPT Pro.") + " Choose another model on the Code page, for example one on your PC.");
        if (picture && Blind(choice))
            throw new MiniTools.Refused(choice.Label + " cannot see pictures. Choose a model marked \u201CSees images\u201D on the Code page.");
        PictureReader.Model = choice.Label;
        var usesEngine = false;     // only once it is loaded: marked before that, it would wait for itself
        try
        {
            var endpoint = choice.Provider switch
            {
                "openai" => LocalEndpoint.Find(choice.EndpointId, null),
                "ollama" => await LocalEngine.Start(choice.Model, choice.Label, _ => { }, cancel),
                "cloudflare" => LocalEndpoint.Cloudflare(choice.Model, _context, null),
                _ => null,
            };
            if (endpoint == null || (choice.Provider != "ollama" && !Account.MayUse(endpoint.BaseUrl)))
                throw new MiniTools.Refused("The model on the Code page cannot be used right now. Choose another one there.");
            if (usesEngine = choice.Provider == "ollama")
                LocalEngine.Enter();
            await work(endpoint);
        }
        finally
        {
            if (usesEngine)
                LocalEngine.Leave();
        }
    }

    // A result of a mini-tool goes on the message: the file into the project, short text into the box, long text as a file.
    public async Task Bring(string file, string text)
    {
        try
        {
            if (file.Length > 0)
            {
                var dir = Path.Combine(Workspace, "attachments");
                var target = Unique(Path.Combine(dir, Path.GetFileName(file)));
                await Task.Run(() =>
                {
                    Directory.CreateDirectory(dir);
                    File.Copy(file, target);
                });
                _attachments.Add(target);
                RenderAttachments();
                if (IsImage(target) && Blind(SelectedModel))
                    TellFileOnly();
                if (FilesTree.Visibility == Visibility.Visible)
                    FillFiles();
            }
            if (text.Length > 0)
            {
                if (IsLong(text))
                    AddPasted(text);
                else
                    Prompt.Text = Prompt.Text.TrimEnd() is { Length: > 0 } before ? before + "\n\n" + text : text;
            }
            Prompt.Focus(FocusState.Programmatic);
            Prompt.Select(Prompt.Text.Length, 0);
        }
        catch (Exception ex) { ShowBanner("It could not be added to the message: " + ex.Message, InfoBarSeverity.Error); }
    }

    static string Unique(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
            return path;
        var dir = Path.GetDirectoryName(path)!;
        var stem = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (var i = 2; ; i++)
        {
            var candidate = Path.Combine(dir, stem + "-" + i + ext);
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
                return candidate;
        }
    }

    static (int Files, int Skipped) CopyFolder(string source, string target)
    {
        int files = 0, skipped = 0;
        long bytes = 0;
        void Walk(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(from))
            {
                var size = new FileInfo(f).Length;
                if (files >= 3000 || bytes + size > 300_000_000)
                {
                    skipped++;
                    continue;
                }
                File.Copy(f, Path.Combine(to, Path.GetFileName(f)), overwrite: true);
                files++;
                bytes += size;
            }
            foreach (var d in Directory.GetDirectories(from))
            {
                var name = Path.GetFileName(d);
                if (name is "node_modules" or ".git" or "bin" or "obj" or "__pycache__" or ".venv")
                {
                    skipped++;
                    continue;
                }
                Walk(d, Path.Combine(to, name));
            }
        }
        Walk(source, target);
        return (files, skipped);
    }

    // ---------- edit and resend ----------

    static bool IsAppMessage(string text) =>
        text.StartsWith(LocalAgent.CheckMarker, StringComparison.Ordinal) || text.StartsWith(LocalAgent.ShotMarker, StringComparison.Ordinal)
        || text.StartsWith(LocalAgent.SummaryMarker, StringComparison.Ordinal) || text.StartsWith(UndoMarker, StringComparison.Ordinal);

    // Goes back to just before one of the user's messages: the chat is cut there, the files the later runs
    // changed are put back, and the message returns to the input box to be changed and sent again.
    async void EditFrom(int ordinal)
    {
        if (_busy)
        {
            ShowBanner("A run is going. Press Stop first, then edit the message.", InfoBarSeverity.Warning);
            return;
        }
        if (_local == null)
        {
            ShowBanner("This chat lives in the old helper and cannot be rewound. Send any message in it first; it then moves over and can be edited from there on.", InfoBarSeverity.Warning);
            return;
        }
        static bool Mine(System.Text.Json.Nodes.JsonNode? m) =>
            m?["role"]?.GetValue<string>() == "user" && !IsAppMessage(LocalSession.TextOf(m["content"]));
        var earlier = _local.Archived.Count(Mine);
        if (ordinal < earlier)
        {
            ShowBanner("That message is in the part of the chat that was summarised, so the chat cannot be rewound that far.", InfoBarSeverity.Warning);
            return;
        }
        var index = -1;
        var seen = earlier;
        for (var i = 0; i < _local.Messages.Count; i++)
        {
            if (!Mine(_local.Messages[i]))
                continue;
            if (seen++ == ordinal)
            {
                index = i;
                break;
            }
        }
        if (index < 0)
            return;
        var message = _local.Messages[index]!;
        var text = StripEnv(LocalSession.TextOf(message["content"]));
        var cut = text.IndexOf("\n\n[Attached", StringComparison.Ordinal);
        var again = cut >= 0 ? AttachedIn(text[cut..]) : [];
        if (cut >= 0)
            text = text[..cut];
        var snapshot = message["x_cp"]?.GetValue<string>() ?? "";
        var chat = _local;
        bool? keep;
        try { keep = await KeepEdits(snapshot.Length > 0 ? await Task.Run(() => Checkpoint.EditedSince(chat.Info.Id, snapshot)) : []); }
        catch (Exception) { return; }
        if (keep is not { } keepEdited || _busy || _local != chat)
            return;
        var files = snapshot.Length > 0 ? Checkpoint.RestoreFrom(_local.Info.Id, snapshot, keepEdited) : [];
        while (_local.Messages.Count > index)
            _local.Messages.RemoveAt(_local.Messages.Count - 1);
        _local.Save();
        RenderHistory(_local.ForDisplay());
        _attachments.Clear();
        _attachments.AddRange(again.Where(p => File.Exists(p) || Directory.Exists(p)));      // its pictures and pasted text come back with it
        RenderAttachments();
        Prompt.Text = text;
        Prompt.SelectionStart = text.Length;
        Prompt.Focus(FocusState.Programmatic);
        RefreshUndo();
        if (_web?.CoreWebView2 != null && _preview != null)
            _web.CoreWebView2.Reload();
        if (FilesTree.Visibility == Visibility.Visible)
            FillFiles();
        ShowBanner(files.Count > 0
            ? "Back to before that message. " + files.Count + " file" + (files.Count == 1 ? "" : "s") + " put back: " + string.Join(", ", files.Take(6)) + (files.Count > 6 ? "…" : "") + ". Change the message and press Enter."
            : snapshot.Length > 0
                ? "Back to before that message. No files had been changed since. Change the message and press Enter."
                : "Back to before that message. It was sent while a run was going, so file changes were not rolled back. Change the message and press Enter.",
            InfoBarSeverity.Success);
    }

    // The screenshot_page tool. Called from the agent's thread; the work happens on the window's thread.
    Task<LocalAgent.ShotResult> AgentScreenshot(string path, int waitSeconds, CancellationToken cancel)
    {
        var done = new TaskCompletionSource<LocalAgent.ShotResult>();
        if (!_queue.TryEnqueue(async () =>
        {
            try { done.TrySetResult(await CapturePage(path, waitSeconds, cancel)); }
            catch (OperationCanceledException) { done.TrySetCanceled(); }
            catch (Exception ex) { done.TrySetResult(new LocalAgent.ShotResult(null, [], "", "the screenshot failed: " + ex.Message)); }
        }))
            done.TrySetResult(new LocalAgent.ShotResult(null, [], "", "the window is closed"));
        return done.Task;
    }

    async Task<LocalAgent.ShotResult> CapturePage(string path, int waitSeconds, CancellationToken cancel)
    {
        // Which page: the one asked for, else the one in the preview, else the newest site in the project.
        string? file = null;
        path = path.Trim().Trim('"');
        if (path.Length > 0)
        {
            if (path.StartsWith("http", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(path, UriKind.Absolute, out var uri))
                path = Uri.UnescapeDataString(uri.AbsolutePath).TrimStart('/');   // the model passed the preview URL
            file = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(Workspace, path));
            if (Directory.Exists(file))
                file = Path.Combine(file, "index.html");
            if (!file.StartsWith(Workspace, StringComparison.OrdinalIgnoreCase))
                return new LocalAgent.ShotResult(null, [], "", path + " is outside the project folder");
            if (!File.Exists(file))
                return new LocalAgent.ShotResult(null, [], "", "there is no file " + path + " in the project. Screenshots are of .html pages you have written.");
        }
        else if (_lastHtml != null && File.Exists(_lastHtml) && _lastHtml.StartsWith(Workspace, StringComparison.OrdinalIgnoreCase))
            file = _lastHtml;
        else if (PreviewServer.FindSite(Workspace) is { } site)
            file = Path.Combine(site, "index.html");
        if (file == null)
            return new LocalAgent.ShotResult(null, [], "", "there is no .html page in the project yet");

        using var held = await UsePage(cancel);
        ++_previewTicket;
        _previewDismissed = false;
        SetWorking("Taking a screenshot of " + Path.GetFileName(file) + "\u2026");
        if (!await OpenPage(file) || _web?.CoreWebView2 is not { } core)
            return new LocalAgent.ShotResult(null, [], "", "the live preview could not be opened");
        var loaded = new TaskCompletionSource();
        void OnDone(Microsoft.Web.WebView2.Core.CoreWebView2 s, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs a) => loaded.TrySetResult();
        core.NavigationCompleted += OnDone;
        try { await Task.WhenAny(loaded.Task, Task.Delay(8000, cancel)); }
        finally { core.NavigationCompleted -= OnDone; }
        await Task.Delay(waitSeconds * 1000, cancel);
        _shownStamp = file + "|" + File.GetLastWriteTimeUtc(file).Ticks;   // already showing this version: no second reload

        var page = Path.GetRelativePath(Workspace, file).Replace('\\', '/');
        var errors = _pageErrors.ToList();
        ImagePart? image;
        try
        {
            var picture = await PageCalls.Picture(core, cancel);
            var dir = Path.Combine(Path.GetTempPath(), "nofiltergpt-checks");
            Directory.CreateDirectory(dir);
            var shotFile = Path.Combine(dir, "shot.png");
            await File.WriteAllBytesAsync(shotFile, picture, cancel);
            image = await EncodeImage(shotFile);
        }
        catch (TimeoutException)
        {
            return new LocalAgent.ShotResult(null, [], page, await NoAnswer()
                + (errors.Count > 0 ? "\nBefore that it reported these errors:\n- " + string.Join("\n- ", errors.Take(10)) : ""));
        }
        return new LocalAgent.ShotResult(image, errors, page, "");
    }

    void ShowUpdateReady()
    {
        ShowBanner("Version " + Updater.ReadyVersion + " is downloaded. It installs by itself when you close the app."
            + (Updater.Notes.Length > 0 ? " New: " + Updater.Notes : ""),
            InfoBarSeverity.Warning, "Restart and update", RestartForUpdate);
    }

    public void RestartForUpdate()
    {
        if (_busy || AnyWorking?.Invoke() == true)
        {
            ShowBanner("A chat is still working. The update installs when you close the app.", InfoBarSeverity.Informational);
            return;
        }
        SaveDraft();
        StopPreview();
        LocalEngine.Stop();
        if (Updater.Install(relaunch: true))
            Application.Current.Exit();
        else
            ShowBanner("Could not start the installer. See update.log in the problem log folder.", InfoBarSeverity.Error);
    }

    // The project folder (the one holding scripts\update.ps1), found by walking up from where the app runs.
    static string? FindProjectRoot()
    {
        var dir = AppContext.BaseDirectory;
        for (var i = 0; i < 5 && !string.IsNullOrEmpty(dir); i++)
        {
            if (File.Exists(Path.Combine(dir, "scripts", "update.ps1")))
                return dir;
            dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar)) ?? "";
        }
        return null;
    }

    void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(ProblemLog.Folder);
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { ProblemLog.Folder }, UseShellExecute = false });
        }
        catch (Exception ex)
        {
            ShowBanner("Could not open the log folder: " + ex.Message, InfoBarSeverity.Error);
        }
    }

    // Rebuilds the app from the source next to it and starts the new build. A console window shows the progress.
    void Update_Click(object sender, RoutedEventArgs e)
    {
        var root = FindProjectRoot();
        if (root == null)
        {
            ShowBanner("The source folder (with scripts\\update.ps1) is not next to this app.", InfoBarSeverity.Warning);
            return;
        }
        if (_busy)
        {
            ShowBanner("A run is still going. Press Stop first, then update.", InfoBarSeverity.Warning);
            return;
        }
        try
        {
            var psi = new ProcessStartInfo("powershell.exe") { UseShellExecute = true, WorkingDirectory = root };
            foreach (var a in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(root, "scripts", "update.ps1"), "-AppPid", Environment.ProcessId.ToString() })
                psi.ArgumentList.Add(a);
            Process.Start(psi);
            App.Window?.Close();
        }
        catch (Exception ex)
        {
            ShowBanner("Could not start the update: " + ex.Message, InfoBarSeverity.Error);
        }
    }

    // ---- Surviving a crash -------------------------------------------------------------------------------------
    // Chats are saved step by step already. These two small files cover the rest: what was typed but not sent
    // (draft.json), and which chat was in the middle of a run, with its queue (run-state.json). The second one is
    // removed when a run ends, so finding it at start-up means the app closed while it was working.

    Microsoft.UI.Dispatching.DispatcherQueueTimer? _draftTimer;
    bool _draftReady;
    string _runTitle = "";

    static string DraftFile => Path.Combine(UiSettings.DirectoryPath, "draft.json");
    string _runStateFile = "";
    static IEnumerable<string> RunStateFiles() =>
        Directory.Exists(UiSettings.DirectoryPath) ? Directory.EnumerateFiles(UiSettings.DirectoryPath, "run-state*.json").ToList() : [];

    sealed class Draft
    {
        public string Text { get; set; } = "";
        public List<string> Files { get; set; } = [];
    }

    sealed class RunState
    {
        public string Session { get; set; } = "";
        public string Title { get; set; } = "";
        public List<Draft> Queue { get; set; } = [];
        public bool Told { get; set; }      // said at an earlier start already; its queued messages still wait for the chat to be opened
    }

    // Chats that were working when the app closed, until they are opened again. Shared by all pages of the window.
    static readonly Dictionary<string, RunState> Interrupted = [];
    static string StateFile(string session) => Path.Combine(UiSettings.DirectoryPath, "run-state-" + session + ".json");

    static void WriteSmall(string path, object value)
    {
        Directory.CreateDirectory(UiSettings.DirectoryPath);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value));
        File.Move(tmp, path, overwrite: true);
    }

    public void SaveDraft()
    {
        try
        {
            if (Prompt.Text.Trim().Length == 0 && _attachments.Count == 0)
                File.Delete(DraftFile);
            else
                WriteSmall(DraftFile, new Draft { Text = Prompt.Text, Files = _attachments.ToList() });
        }
        catch (Exception) { }
    }

    void RestoreDraft()
    {
        try
        {
            if (File.Exists(DraftFile) && Prompt.Text.Length == 0
                && JsonSerializer.Deserialize<Draft>(File.ReadAllText(DraftFile)) is { } draft)
            {
                Prompt.Text = draft.Text;
                Prompt.SelectionStart = draft.Text.Length;
                _attachments.AddRange(draft.Files.Where(f => (File.Exists(f) || Directory.Exists(f)) && !_attachments.Contains(f)));
                RenderAttachments();
            }
        }
        catch (Exception) { }
        _draftReady = true;
    }

    void SaveRunState()
    {
        try
        {
            if (_local == null)
                return;
            _runStateFile = StateFile(_local.Info.Id);
            WriteSmall(_runStateFile, new RunState
            {
                Session = _local.Info.Id,
                Title = _runTitle,
                Queue = _queued.ToArray().Select(q => new Draft { Text = q.Typed, Files = q.Paths }).ToList(),
            });
        }
        catch (Exception) { }
    }

    void ClearRunState()
    {
        try { if (_runStateFile.Length > 0) File.Delete(_runStateFile); }
        catch (Exception) { }
    }

    string _alsoWorking = "";

    // At start-up: if the app closed in the middle of a run, open that chat again, put the queued messages back
    // in the box, and offer to carry on. Up to four chats can have been working: the last one opens, and every other
    // one gets its queued messages back when it is opened, however many starts later that is.
    void OfferResume()
    {
        var states = new List<RunState>();
        foreach (var file in RunStateFiles().OrderByDescending(File.GetLastWriteTimeUtc))
        {
            RunState? one = null;
            try { one = JsonSerializer.Deserialize<RunState>(File.ReadAllText(file)); }
            catch (Exception) { }
            var there = one is { Session.Length: > 0 } && _allSessions.Any(s => s.Id == one.Session);
            if (there && Interrupted.TryAdd(one!.Session, one) && !one.Told)
                states.Add(one);
            try
            {
                if (!there || one!.Queue.Count == 0)
                    File.Delete(file);
                else if (!one.Told)
                {
                    one.Told = true;
                    WriteSmall(StateFile(one.Session), one);
                }
            }
            catch (Exception) { }
        }
        var state = states.FirstOrDefault();
        if (state == null)
            return;
        _alsoWorking = states.Count == 1 ? "" : " It was also working on: " + string.Join(", ", states.Skip(1).Select(x => "\u201C" + x.Title + "\u201D")) + ". Open "
            + (states.Count == 2 ? "that chat" : "those chats") + " to carry on there" + (states.Skip(1).Any(s => s.Queue.Count > 0) ? "; the messages you had queued are kept." : ".");
        if (Sessions.Items.OfType<ListViewItem>().FirstOrDefault(i => i.Tag as string == state.Session) is { } item)
            Sessions.SelectedItem = item;      // loads the chat as far as it got, and then calls CarryOn
        else
            OpenChat(state.Session);
    }

    // The chat that was just opened was cut off when the app closed: give back what was queued, and offer to go on.
    void CarryOn(string session)
    {
        if (!Interrupted.Remove(session, out var state))
            return;
        if (state.Queue.Count > 0)
        {
            var typed = string.Join("\n\n", state.Queue.Select(q => q.Text).Where(t => t.Length > 0));
            Prompt.Text = typed + (Prompt.Text.Length > 0 && typed.Length > 0 ? "\n\n" : "") + Prompt.Text;
            _attachments.AddRange(state.Queue.SelectMany(q => q.Files).Where(f => (File.Exists(f) || Directory.Exists(f)) && !_attachments.Contains(f)));
            RenderAttachments();
            SaveDraft();
        }
        try { File.Delete(StateFile(session)); } catch (Exception) { }      // only now: they are in the box, and kept as the draft
        ProblemLog.Write("interrupted_run", Settings.Model, Workspace, "The app closed while a run was going: " + state.Title);
        var queuedNote = (state.Queue.Count > 0 ? " Your queued messages are back in the box." : "") + _alsoWorking;
        _alsoWorking = "";
        ShowBanner("The app closed while it was working on \u201C" + state.Title + "\u201D. Everything up to that point is saved." + queuedNote,
            InfoBarSeverity.Warning, "Continue", () =>
            {
                Banner.IsOpen = false;
                if (!_busy && _local?.Info.Id == state.Session)
                    _ = Send("The app closed in the middle of your last run. Check what is already done in the workspace, then carry on from where you stopped.");
            });
    }

    LocalAgent.Queued? TakeQueued() => _queued.TryDequeue(out var item) ? new LocalAgent.Queued(item.Text, item.Images) : null;

    void RenderQueue()
    {
        var items = _queued.ToArray();
        if (_busy)
            SaveRunState();     // the queue survives a crash too
        QueueBar.Children.Clear();
        QueueBar.Visibility = items.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        foreach (var item in items)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            row.Children.Add(new TextBlock { Text = "Queued", FontSize = 11, Foreground = (Brush)Application.Current.Resources["AccentBrush"], VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock
            {
                Text = (item.Paths.Count > 0 ? "\U0001F4CE" + item.Paths.Count + "  " : "") + item.Typed.Replace('\n', ' '),
                MaxWidth = 700,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = (Brush)Application.Current.Resources["SoftBrush"],
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
            });
            QueueBar.Children.Add(new Border
            {
                Background = (Brush)Application.Current.Resources["CardBrush"],
                BorderBrush = (Brush)Application.Current.Resources["LineBrush"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 4, 10, 4),
                Child = row,
            });
        }
        if (items.Length > 0)
        {
            var clear = new Button { Content = "Clear queue", Style = (Style)Application.Current.Resources["QuietButton"], Padding = new Thickness(8, 2, 8, 2), HorizontalAlignment = HorizontalAlignment.Left };
            clear.Click += (_, _) =>
            {
                while (_queued.TryDequeue(out _)) { }
                RenderQueue();
            };
            QueueBar.Children.Add(clear);
        }
    }

    void SetBusy(bool busy)
    {
        var changed = _busy != busy;
        _busy = busy;
        if (!busy)
            ShowWriting("");
        if (changed)
            _queue.TryEnqueue(() => StateChanged?.Invoke(this));
        PaintWhere();
        RefreshUndo();
        SendLabel.Text = busy ? "Queue" : "Send";
        StopButton.IsEnabled = busy;
    }

    // Reads an attachment for the engine. Big screenshots are scaled down so the request stays small and fast.
    static async Task<ImagePart> EncodeImage(string path)
    {
        var bytes = await File.ReadAllBytesAsync(path);
        var ext = Path.GetExtension(path).ToLowerInvariant();
        var mime = ext switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".bmp" => "image/bmp",
            _ => "image/png",
        };
        if (bytes.Length > 900_000 || ext == ".bmp")
        {
            try
            {
                using var input = new InMemoryRandomAccessStream();
                await input.WriteAsync(bytes.AsBuffer());
                input.Seek(0);
                var decoder = await BitmapDecoder.CreateAsync(input);
                var longest = Math.Max(decoder.PixelWidth, decoder.PixelHeight);
                var scale = longest > 1600 ? 1600.0 / longest : 1.0;
                var transform = new BitmapTransform
                {
                    ScaledWidth = (uint)Math.Max(1, Math.Round(decoder.PixelWidth * scale)),
                    ScaledHeight = (uint)Math.Max(1, Math.Round(decoder.PixelHeight * scale)),
                    InterpolationMode = BitmapInterpolationMode.Fant,
                };
                using var soft = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, transform,
                    ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
                using var output = new InMemoryRandomAccessStream();
                var props = new BitmapPropertySet { ["ImageQuality"] = new BitmapTypedValue(0.85f, Windows.Foundation.PropertyType.Single) };
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, output, props);
                encoder.SetSoftwareBitmap(soft);
                await encoder.FlushAsync();
                output.Seek(0);
                var buffer = new Windows.Storage.Streams.Buffer((uint)output.Size);
                await output.ReadAsync(buffer, (uint)output.Size, InputStreamOptions.None);
                bytes = buffer.ToArray();
                mime = "image/jpeg";
            }
            catch (Exception)
            {
                // Could not re-encode: send the original bytes.
            }
        }
        return new ImagePart { Mime = mime, Data = Convert.ToBase64String(bytes) };
    }

    async Task Send(string? forced = null)
    {
        if (_busy)
        {
            // Typing while it works queues the message. The agent picks it up at its next step.
            var queued = Prompt.Text.Trim();
            var paths = _attachments.ToList();
            if (queued.Length == 0 && paths.Count == 0)
                return;
            if (queued.Length == 0 && paths.All(IsImage) && RefusePicture())
                return;
            if (queued.Length == 0)
                queued = paths.Any(IsPasted) && !paths.Any(IsImage) ? "Look at the text I pasted." : "Look at the attached image.";
            // The attached images are read now and travel with the queued message.
            Prompt.Text = "";
            _attachments.Clear();
            RenderAttachments();
            var pictures = new List<ImagePart>();
            foreach (var path in paths.Where(IsImage))
            {
                try { pictures.Add(await EncodeImage(path)); }
                catch (Exception ex) { ShowBanner("Could not read " + Path.GetFileName(path) + ": " + ex.Message, InfoBarSeverity.Warning); }
            }
            var full = queued + AttachedNote(paths) + PastedFor(paths);
            _queued.Enqueue(new QueuedItem(queued, full, paths, pictures));
            RenderQueue();
            return;
        }
        // "forced" is the app's own message (carry on after a crash): what is typed in the box stays there.
        var text = forced ?? Prompt.Text.Trim();
        if (text.Length == 0 && _attachments.Count == 0)
            return;
        if (SelectedModel is { IsHeader: false, Model.Length: > 0, Locked: "subscribe" })
        {
            // They may have subscribed a moment ago: ask before saying no.
            await Account.Refresh();
            if (Account.Pro)
            {
                _accountSeen = AccountKind();
                await ReloadModels();
            }
            if (_busy)
                return;     // pressed twice
        }
        if (SelectedModel is { IsHeader: false, Model.Length: > 0 } ready && ready.Locked.Length > 0)
        {
            ExplainLock(ready.Locked);
            return;
        }
        // Only a picture, and a model that cannot see it: there is nothing to answer.
        if (text.Length == 0 && _attachments.All(IsImage) && RefusePicture())
            return;
        if (_lockShown)
            Banner.IsOpen = _lockShown = false;
        if (SelectedModel is { IsHeader: false, Model.Length: > 0 })
            SettleProject(text.Length > 0 ? text : "image");
        var attached = forced != null ? new List<string>() : _attachments.ToList();
        // "@index.html change the menu": the files the message names go along like attached ones.
        if (forced == null)
            foreach (var named in MentionedFiles(text, Workspace))
                if (!attached.Contains(named, StringComparer.OrdinalIgnoreCase))
                    attached.Add(named);
        MentionClose();
        if (text.Length == 0 && attached.Count == 0)
            return;
        if (text.Length == 0)
            text = attached.Any(IsPasted) && !attached.Any(IsImage) ? "Look at the text I pasted." : "Look at the attached image.";
        var choice = SelectedModel;
        if (choice == null || choice.IsHeader || choice.Model.Length == 0)
        {
            ShowBanner("Choose a model first, in the list at the top.", InfoBarSeverity.Warning);
            return;
        }
        var workspace = Workspace;
        try { Directory.CreateDirectory(workspace); }
        catch (Exception ex)
        {
            ShowBanner(ex.Message, InfoBarSeverity.Error);
            return;
        }
        var steps = int.TryParse(Steps.Text, out var n) && n > 0 ? n : 0;   // 0 = no limit
        Settings.MaxSteps = steps;
        Settings.AutoApprove = AutoApprove.IsChecked == true;
        Settings.PreferProxy = PreferProxy.IsChecked == true;
        Settings.AgentBrowser = BrowserBox.IsChecked == true;
        Settings.BrowserProxy = BrowserProxyBox.IsChecked == true;
        Settings.SelfCheck = SelfCheckBox.IsChecked == true;
        Settings.OwnProxy = OwnProxyBox.Text.Trim();
        Settings.Fallback = FallbackBox.IsChecked == true;
        ProxyPool.Instance.OwnProxy = Settings.OwnProxy;
        if (Settings.PreferProxy && !Offline.On)
            ProxyPool.Instance.EnsureFilling();
        Settings.Provider = choice.Provider;
        Settings.Model = choice.Model;
        Settings.EndpointId = choice.EndpointId;
        Workspace = workspace;
        Settings.Save();

        if (forced == null)
            Prompt.Text = "";
        var images = new List<ImagePart>();
        if (attached.Count > 0)
        {
            // The pixels go to the engine (its vision model describes them for the coding model).
            // The path is included too, so the agent can also use the file itself, e.g. put it on a page.
            foreach (var path in attached.Where(IsImage))
            {
                try { images.Add(await EncodeImage(path)); }
                catch (Exception ex) { ShowBanner("Could not read " + Path.GetFileName(path) + ": " + ex.Message, InfoBarSeverity.Warning); }
            }
            text += AttachedNote(attached);
            _attachments.Clear();
            RenderAttachments();
        }
        _runTouchedSite = false;
        _previewDismissed = false;
        _runHint = null;
        _htmlBefore = PreviewServer.HtmlFiles(workspace);
        AddBubble(text, user: true, error: false);
        SetBusy(true);
        _live = null;
        _stick = true;
        StartPump();
        _run?.Cancel();
        _run = new CancellationTokenSource();
        var cancel = _run.Token;
        var outgoing = text + PastedFor(attached);
        if (_pageErrors.Count > 0 && _preview != null && _lastHtml != null)
        {
            // The model cannot see the browser. Hand it what the page actually reported instead of letting it guess.
            outgoing += ErrMarker + " reports for " + Path.GetFileName(_lastHtml) + " right now:\n- "
                + string.Join("\n- ", _pageErrors.Take(8)) + "]";
        }
        var usesEngine = false;
        _runProblem = "";
        _runOnline = false;
        try
        {
            // Everything except Workers AI runs on the app's own agent loop: saved endpoints directly,
            // models on this PC through the engine inside the app.
            var endpoint = choice.Provider switch
            {
                "openai" => LocalEndpoint.Find(choice.EndpointId, null),
                "ollama" => await LocalEngine.Start(choice.Model, choice.Label, text => _queue.TryEnqueue(() => { StepText.Text = text; SetWorking(text); }), cancel),
                "cloudflare" => LocalEndpoint.Cloudflare(choice.Model, _context, null),
                _ => null,
            };
            if (choice.Provider == "ollama")
            {
                LocalEngine.Enter();
                usesEngine = true;
            }
            if (choice.Provider == "ollama" && LocalEngine.TakeNote() is { Length: > 0 } note)
                ShowBanner(note, InfoBarSeverity.Warning);
            if (endpoint == null)
            {
                AddBubble("This model is not set up: its address or key is missing. Open Settings and check it.", user: false, error: true);
                return;
            }
            // The list only offers what the account may use; this is for a plan that changed meanwhile.
            if (choice.Provider != "ollama" && !Account.MayUse(endpoint.BaseUrl))
            {
                ShowBanner("This cloud model cannot be used with your account. Choose one of ours, or one on your PC.", InfoBarSeverity.Warning);
                return;
            }
            _runOnline = choice.Provider != "ollama" && (choice.Ours || !Account.IsNear(endpoint.BaseUrl));
            {
                var fresh = _local == null || !string.Equals(_local.Info.Workspace, workspace, StringComparison.OrdinalIgnoreCase);
                if (fresh)
                    _local = LocalSession.Create(ShortTitle(text), workspace);
                _local!.Info.PreferProxy = Settings.PreferProxy;
                _agent.Screenshot = AgentScreenshot;
                _agent.PageAction = AgentPageAction;
                _agent.ShrinkPicture = async png =>
                {
                    var file = Path.Combine(Path.GetTempPath(), "nofiltergpt-checks", "window-" + Guid.NewGuid().ToString("N") + ".png");
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    try
                    {
                        await File.WriteAllBytesAsync(file, png);
                        return await EncodeImage(file);
                    }
                    finally { File.Delete(file); }
                };
                _agent.Browser = Settings.AgentBrowser ? UseBrowser : null;
                _agent.MiniToolIds = [.. Settings.AgentTools];
                // If this model dies mid-run, our other model picks the work up. Not for the medical one: who asks it wants its answer.
                var spare = Settings.Fallback && choice.Ours
                    ? Models.Items.OfType<ComboBoxItem>().Select(i => i.Tag as ModelChoice).FirstOrDefault(c => c is { Ours: true, IsHeader: false, JsonTools: false, Locked: "", Paid: false } && c.EndpointId != choice.EndpointId)
                    : null;
                _agent.Fallback = spare == null ? null : LocalEndpoint.Find(spare.EndpointId, null);
                _agent.Checkpoint = Checkpoint.Begin(_local.Info.Id, workspace, ShortTitle(text));
                _agent.CanSeeImages = (choice.Ours || choice.Vision) && !Blind(choice);
                _agent.SendPictures = !Blind(choice);
                LocalAgent.AllowProxy = Settings.PreferProxy;
                _runTitle = text.Length > 80 ? text[..80] : text;
                SaveRunState();
                await Task.Run(_local.Save);      // so the chat is in the list, with its ring, from the first moment
                StateChanged?.Invoke(this);
                _ = ReloadSessionsQuietly();
                StepText.Text = "Waiting for the model\u2026";
                SetWorking("Waiting for the model\u2026");
                await _agent.Run(_local, endpoint, outgoing, images, steps, Settings.AutoApprove, Post, ConfirmCommand, TakeQueued, cancel);
                await SelfCheck(endpoint, choice, text, steps, cancel);
                return;
            }
        }
        catch (LocalAgent.AccountStop ex)
        {
            _runProblem = ex.Message;
            if (ex.Code == "DAILY_LIMIT" && Account.Packs.Count > 0)
                _queue.TryEnqueue(() => _ = MoreTokens(ranOut: true));      // once this run has wound up
            else if (ex.Code == "NO_BALANCE")
                ShowBanner(ex.Message, InfoBarSeverity.Warning, "Add credits", () => { Banner.IsOpen = false; AddCredits?.Invoke(); });
            else
                ExplainLock(ex.Code switch { "signed_out" => "signin", "SUBSCRIPTION_REQUIRED" => "subscribe", "DAILY_LIMIT" when !Account.Pro => "subscribe", _ => "" }, ex.Message);
        }
        catch (OperationCanceledException)
        {
            ShowBanner("Stopped.", InfoBarSeverity.Informational);
        }
        catch (Exception ex)
        {
            _runProblem = ex.Message;
            AddBubble(ex.Message, user: false, error: true);
        }
        finally
        {
            if (usesEngine)
                LocalEngine.Leave();
            if (choice.Ours && Account.SignedIn)
                _ = Account.RefreshSoon();
            ClearRunState();
            StopPump();
            if (_live != null)
                Polish(_live);
            _live = null;
            ScrollEnd();
            StepText.Text = "";
            SetWorking(null);
            foreach (var card in _cards.Values.Where(c => c.IsRunning))
                card.Finish("", true, false);
            SetBusy(false);
            _ = ReloadSessionsQuietly();
            await AutoPreview("run finished");
            if (IsHitTestVisible)
                Prompt.Focus(FocusState.Programmatic);
            var goesOn = false;
            if (!_queued.IsEmpty)
            {
                // Still queued when the run ended (it stopped, failed, or runs on the old engine).
                var rest = new List<string>();
                while (_queued.TryDequeue(out var q))
                {
                    rest.Add(q.Typed);
                    // The images come back as attachments, so they go out again with the text.
                    _attachments.AddRange(q.Paths.Where(p => File.Exists(p) || Directory.Exists(p)));
                }
                RenderQueue();
                RenderAttachments();
                var stopped = _run?.IsCancellationRequested == true;
                goesOn = !stopped;
                Prompt.Text = string.Join("\n\n", rest) + (Prompt.Text.Length > 0 ? "\n\n" + Prompt.Text : "");
                if (!stopped)
                    _ = Send();   // carry on with what was queued; after Stop it waits in the box for you
            }
            if (!goesOn && !cancel.IsCancellationRequested)
                Tell?.Invoke(this, _runProblem.Length == 0 ? "Finished." : "Stopped: " + (_runProblem.Length > 160 ? _runProblem[..160] + "\u2026" : _runProblem));
        }
    }

    TextBlock? ApplyEvent(SseEvent ev, TextBlock? live)
    {
        switch (ev.Type)
        {
            case "step":
                StepText.Text = ev.MaxSteps > 0 ? "Step " + ev.Step + " of " + ev.MaxSteps : "Step " + ev.Step;
                SetWorking("Thinking\u2026");
                break;
            case "queued_user":
                // A queued message has just been handed to the model: it moves from the queue into the transcript.
                if (live != null)
                    Polish(live);
                live = null;
                AddBubble(StripEnv(ev.Text), user: true, error: false);
                RenderQueue();
                break;
            case "status":
                if (live == null)
                    SetWorking(ev.Text);
                break;
            case "writing":
                ShowWriting(ev.Text, ev.Step);
                SetWorking("Writing " + Path.GetFileName(ev.Text) + "\u2026");
                break;
            case "again":
                ShowWriting("");
                // The connection broke half way. What came of that answer goes; a whole one follows.
                if (BubbleOf(live) is { } half)
                    Transcript.Children.Remove(half);
                live = null;
                SetWorking(ev.Text);
                break;
            case "delta":
            case "thinking":
                if (ev.Text.Length == 0)
                    break;
                // Thinking and the answer are separate blocks: grey italics for thought, normal text for the reply.
                if (live != null && (live.Tag as string) != ev.Type)
                {
                    Polish(live);
                    live = null;
                }
                if (live == null)
                {
                    var bubble = AddBubble("", user: false, error: false);
                    live = (TextBlock)bubble.Child;
                    live.Tag = ev.Type;
                    if (ev.Type == "thinking")
                    {
                        live.Foreground = (Brush)Application.Current.Resources["MutedBrush"];
                        live.FontStyle = Windows.UI.Text.FontStyle.Italic;
                        live.FontSize = 13;
                    }
                }
                live.Text += ev.Text;
                CutLive(live);
                SetWorking(null);
                ScrollEnd();
                break;
            case "assistant":
                if (live == null && ev.Message != null && ev.Message.Content.Length > 0)
                    live = (TextBlock)AddBubble(ev.Message.Content, user: false, error: false).Child;
                if (live != null)
                    Polish(live);
                live = null;
                ScrollEnd();
                break;
            case "tool_start":
                if (live != null && (live.Tag as string) != "thinking")
                {
                    Polish(live);
                    live = null;
                }
                _sawTool = true;
                if (IsSiteFile(ev))
                {
                    _runTouchedSite = true;
                    _shotSinceEdit = false;
                }
                else if (ev.Name is "screenshot_page" or "screenshot")
                    _shotSinceEdit = true;
                if (HtmlPathOf(ev) is { } hp)
                    _runHint = hp;
                if (ev.Name == "update_tasks")
                    break;      // shown as the checklist above the input box, not as a row
                AddCard(ev.ToolId, ev.Name, JsonOpts.Pretty(ev.Args), "", false, running: true, thinking: live);
                live = null;
                SetWorking("Running " + ev.Name + "…");
                break;
            case "tasks":
                RenderTasks(ev.Text);
                break;
            case "note":
                AddNote("\u26A0 " + ev.Text);
                break;
            case "compacted":
                AddNote("\U0001F5DC The earlier part of this chat was summarised to free up room for the model. Nothing was lost from the screen.");
                break;
            case "tool_output":
                if (_cards.ContainsKey(ev.ToolId))
                    FindCard(ev.ToolId)?.AppendOutput(ev.Text, false);
                break;
            case "tool_end":
                if (ev.Name == "update_tasks")
                    break;
                var ok = ev.Ok || (ev.Error.Length == 0 && !ev.Output.StartsWith("error", StringComparison.OrdinalIgnoreCase));
                var ended = FindCard(ev.ToolId);
                if (ev.Diff.Length > 0)
                    ended?.SetDiff(ev.Diff);
                ended?.Finish(ev.Output.Length > 0 ? ev.Output : ev.Error, ok, ToolCard.ShouldOpen(ev.Output));
                SetWorking("Thinking\u2026");
                ShowWriting("");
                if (ev.Name is not ("read_file" or "list_files" or "grep" or "web_search"))
                    RefreshChanges();
                if (ev.Name is "write_file" or "edit_file" or "create_file" or "run_command" or "apply_patch" or "replace_in_file")
                    _ = AfterToolPreview();
                break;
            case "usage":
                if (ev.ContextLength > 0)
                    _context = ev.ContextLength;
                _costKnown = ev.CostKnown;
                PaintTokens(ev.SessionTotal, ev.CostUsd, ev.CostKnown, ev.Prompt);
                break;
            case "approval_required":
                SetWorking("Waiting for your approval\u2026");
                _ = AskApproval(ev);
                break;
            case "done":
                SetWorking(null);
                AddBubble("\u2713 " + (ev.Summary.Length > 0 ? ev.Summary : "Done."), user: false, error: false);
                break;
            case "error":
                _runProblem = ev.Error;
                SetWorking(null);
                AddBubble(ev.Error, user: false, error: true);
                break;
            case "run_end":
                SetWorking(null);
                break;
            case "vision":
                var seen = (TextBlock)AddBubble("\U0001F441 What the vision model saw: " + ev.Text, user: false, error: false).Child;
                seen.Foreground = (Brush)Application.Current.Resources["MutedBrush"];
                seen.FontSize = 13;
                SetWorking("Thinking\u2026");
                break;
        }
        return live;
    }

    ToolCard? FindCard(string id)
    {
        if (id.Length > 0 && _cards.TryGetValue(id, out var card))
            return card;
        return _lastCard;
    }

    string? HtmlPathOf(SseEvent ev)
    {
        if (ev.Name is not ("write_file" or "edit_file" or "create_file" or "replace_in_file"))
            return null;
        if (ev.Args.ValueKind != JsonValueKind.Object)
            return null;
        foreach (var key in new[] { "path", "file", "file_path", "filename" })
        {
            if (!ev.Args.TryGetProperty(key, out var p) || p.ValueKind != JsonValueKind.String)
                continue;
            var raw = p.GetString() ?? "";
            var ext = Path.GetExtension(raw);
            if (!ext.Equals(".html", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".htm", StringComparison.OrdinalIgnoreCase))
                return null;
            try { return Path.GetFullPath(Path.IsPathRooted(raw) ? raw : Path.Combine(Workspace, raw)); }
            catch (Exception) { return null; }
        }
        return null;
    }

    static bool IsSiteFile(SseEvent ev)
    {
        if (ev.Name is not ("write_file" or "edit_file" or "create_file"))
            return false;
        if (ev.Args.ValueKind != JsonValueKind.Object || !ev.Args.TryGetProperty("path", out var p) || p.ValueKind != JsonValueKind.String)
            return false;
        var ext = Path.GetExtension(p.GetString() ?? "").ToLowerInvariant();
        return ext is ".html" or ".htm" or ".js" or ".mjs" or ".css";
    }

    void SetWorking(string? text)
    {
        if (text == null)
        {
            Working.Visibility = Visibility.Collapsed;
            WorkingDots.Child = null;        // nothing is drawn while nobody sees it
            return;
        }
        WorkingText.Text = text;
        Working.Visibility = Visibility.Visible;
        WorkingDots.Child ??= Motion.Make("working", 26, loop: true, still: 0.2);
        ScrollEnd();
    }

    // ---------- Live preview ----------

    async void Preview_Click(object sender, RoutedEventArgs e)
    {
        _apart?.Activate();
        _previewDismissed = false;
        var page = _lastHtml != null && File.Exists(_lastHtml) ? _lastHtml : null;
        if (page == null)
        {
            var site = PreviewServer.FindSite(Workspace);
            if (site != null)
                page = Path.Combine(site, "index.html");
        }
        if (page == null)
        {
            ShowBanner("No .html page in " + Workspace + " yet. Ask the agent to build a site, then press Preview site.", InfoBarSeverity.Warning);
            return;
        }
        await OpenPage(page);
    }

    // The page the agent wrote or edited most recently during this run (new files count too).
    (string Path, DateTime Time)? ChangedHtml(Dictionary<string, DateTime> now)
    {
        string? best = null;
        var bestTime = DateTime.MinValue;
        foreach (var kv in now)
        {
            if (_htmlBefore.TryGetValue(kv.Key, out var before) && kv.Value <= before)
                continue;
            if (kv.Value >= bestTime)
            {
                best = kv.Key;
                bestTime = kv.Value;
            }
        }
        if (_runHint != null && File.Exists(_runHint))
        {
            var t = File.GetLastWriteTimeUtc(_runHint);
            if (best == null || t >= bestTime)
            {
                best = _runHint;
                bestTime = t;
            }
        }
        return best == null ? null : (best, bestTime);
    }

    // Several edits in a row cause one preview reload, not one each.
    Task AfterToolPreview() => _coming = ShowWritten();

    async Task ShowWritten()
    {
        var ticket = ++_previewTicket;
        await Task.Delay(500);
        if (ticket != _previewTicket)
            return;
        await AutoPreview("page written");
    }

    // Opens the preview on the page just written, or reloads it when it is already showing that page.
    // Runs after every file-writing tool and again when the run ends, however it ends.
    async Task AutoPreview(string why)
    {
        await _previewGate.WaitAsync();
        try
        {
            var folder = Workspace;
            var changed = ChangedHtml(await Task.Run(() => PreviewServer.HtmlFiles(folder)));
            if (changed is { } hit)
            {
                var stamp = hit.Path + "|" + hit.Time.Ticks;
                if (stamp == _shownStamp && _preview != null)
                {
                    if (why == "run finished")
                        ShowPreviewBanner(hit.Path);
                    return;
                }
                if (stamp == _shownStamp && _preview == null)
                {
                    // The user stopped the preview for this exact version; just signal.
                    ShowPreviewBanner(hit.Path);
                    return;
                }
                if (await OpenPage(hit.Path))
                    _shownStamp = stamp;
                ShowPreviewBanner(hit.Path);
                return;
            }
            if (_preview != null)
            {
                // Only css/js changed: refresh what is showing.
                if (_runTouchedSite && await LiveCore() is { } showing)
                    Reopen(showing);
                return;
            }
            if (_previewDismissed)
                return;
            // Nothing is showing yet. Open the site as soon as the agent touches it, and at the end of every run
            // when the workspace has a page, so "open it" never has to be typed.
            if (_runTouchedSite || why == "run finished")
            {
                string? page = null;
                if (_lastHtml != null && File.Exists(_lastHtml)
                    && _lastHtml.StartsWith(Workspace, StringComparison.OrdinalIgnoreCase))
                    page = _lastHtml;
                else if (PreviewServer.FindSite(Workspace) is { } site)
                    page = Path.Combine(site, "index.html");
                if (page != null && await OpenPage(page) && _runTouchedSite)
                    ShowPreviewBanner(page);
            }
        }
        catch (Exception ex)
        {
            App.LogCrash("AutoPreview", ex);
        }
        finally
        {
            _previewGate.Release();
        }
    }

    void ShowPreviewBanner(string page)
    {
        var name = Path.GetFileName(page);
        ShowBanner("Preview ready: " + name, InfoBarSeverity.Success, "Show " + name, () => _ = OpenPage(page));
    }

    public async Task<bool> OpenPage(string file)
    {
        file = Path.GetFullPath(file);
        if (!File.Exists(file))
        {
            ShowBanner(file + " does not exist.", InfoBarSeverity.Warning);
            return false;
        }
        try
        {
            if (_preview == null || !_preview.Contains(file))
            {
                _preview?.Dispose();
                _preview = PreviewServer.Start(Path.GetDirectoryName(file)!);
            }
        }
        catch (Exception ex)
        {
            ShowBanner("Preview server failed: " + ex.Message, InfoBarSeverity.Error);
            return false;
        }
        _lastHtml = file;
        _siteDir = _preview.Root;
        var url = _preview.UrlFor(file);
        _currentUrl = url;
        PreviewUrl.Text = url + "   " + file;
        ToolTipService.SetToolTip(PreviewUrl, url + "\n" + file);
        if (_apart == null)
            FilePane.Visibility = Visibility.Collapsed;
        UnfoldPreview();
        BrowserHost.Visibility = Visibility.Collapsed;      // the page that was just asked for comes first
        PreviewPane.Visibility = Visibility.Visible;
        Arrange();
        PreviewLabel.Text = "Reload preview";
        try
        {
            var core = await LiveCore() ?? await PageCore();
            Loads();
            if (string.Equals(core.Source, url, StringComparison.OrdinalIgnoreCase))
                core.Reload();
            else
                core.Navigate(url);
        }
        catch (Exception ex)
        {
            _web = null;
            Loaded();
            PreviewHost.Child = new TextBlock
            {
                Text = "The embedded preview (WebView2) is not available: " + ex.Message + "\nOpened " + url + " in your browser instead.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(12),
                Foreground = (Brush)Application.Current.Resources["MutedBrush"],
                IsTextSelectionEnabled = true,
            };
            OpenInBrowser(url);
        }
        return true;
    }

    // Listens to the page in the preview: uncaught exceptions, console.error and failed requests (404 scripts, bad imports).
    async Task WatchPage(Microsoft.Web.WebView2.Core.CoreWebView2 core)
    {
        try
        {
            core.NavigationStarting += (_, e) =>
            {
                if (Offline.On && Uri.TryCreate(e.Uri, UriKind.Absolute, out var to) && Offline.Blocks(to))
                {
                    e.Cancel = true;
                    NeedsInternet(to.Host);
                    return;
                }
                _pageLoad ??= new();
                _loadId = e.NavigationId;
                _pageErrors.Clear();
                PaintPageErrors();
            };
            // One that was replaced by a newer one ends too; that does not count.
            core.NavigationCompleted += (_, e) =>
            {
                if (e.NavigationId == _loadId)
                    Loaded();
            };
            // The receiver objects and their handlers are kept in fields for as long as the preview lives.
            // They used to be temporaries: once the garbage collector took them, the browser's next console
            // message called into memory that was gone, and the whole app died.
            _webKeep.Add(core);
            foreach (var (name, kind) in new[] { ("Log.entryAdded", "log"), ("Runtime.exceptionThrown", "exception"), ("Runtime.consoleAPICalled", "console") })
            {
                var receiver = core.GetDevToolsProtocolEventReceiver(name);
                Windows.Foundation.TypedEventHandler<Microsoft.Web.WebView2.Core.CoreWebView2, Microsoft.Web.WebView2.Core.CoreWebView2DevToolsProtocolEventReceivedEventArgs> handler =
                    (_, e) => OnPageEvent(kind, e.ParameterObjectAsJson);
                receiver.DevToolsProtocolEventReceived += handler;
                _pageWatchers.Add((receiver, handler));
            }
            await core.CallDevToolsProtocolMethodAsync("Log.enable", "{}");
            await core.CallDevToolsProtocolMethodAsync("Runtime.enable", "{}");
        }
        catch (Exception ex)
        {
            App.LogCrash("WatchPage", ex);
        }
    }

    void OnPageEvent(string kind, string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string? line = null;
            if (kind == "log" && root.TryGetProperty("entry", out var entry))
            {
                if (Str(entry, "level") != "error")
                    return;
                line = Str(entry, "text");
                var url = Str(entry, "url");
                if (url.Length > 0 && !line.Contains(url, StringComparison.Ordinal))
                    line += " (" + url + ")";
            }
            else if (kind == "exception" && root.TryGetProperty("exceptionDetails", out var details))
            {
                line = details.TryGetProperty("exception", out var exn) ? Str(exn, "description") : "";
                if (line.Length == 0)
                    line = Str(details, "text");
                line = string.Join(" ", line.Split('\n').Take(2).Select(l => l.Trim()));
                var url = Str(details, "url");
                if (url.Length > 0 && details.TryGetProperty("lineNumber", out var ln) && ln.ValueKind == JsonValueKind.Number
                    && !line.Contains(url, StringComparison.Ordinal))
                    line += " (" + url + ":" + (ln.GetInt32() + 1) + ")";
            }
            else if (kind == "console" && Str(root, "type") == "error" && root.TryGetProperty("args", out var args))
            {
                var parts = new List<string>();
                foreach (var arg in args.EnumerateArray())
                {
                    var text = arg.TryGetProperty("value", out var v) ? (v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ToString()) : Str(arg, "description");
                    if (text.Length > 0)
                        parts.Add(text.Split('\n')[0]);
                }
                line = "console.error: " + string.Join(" ", parts);
            }
            if (string.IsNullOrWhiteSpace(line))
                return;
            if (_preview != null)
                line = line.Replace(_preview.Url, "/", StringComparison.OrdinalIgnoreCase);
            if (line.Contains("favicon.ico", StringComparison.OrdinalIgnoreCase))
                return;
            // Our own offline rule (PreviewServer.OnlyNear), which this browser engine does not know: not the page's mistake.
            if (line.Contains("Content-Security-Policy directive 'webrtc'", StringComparison.Ordinal))
                return;
            if (line.Length > 300)
                line = line[..300] + "\u2026";
            if (_pageErrors.Count >= 20 || _pageErrors.Contains(line))
                return;
            _pageErrors.Add(line);
            PaintPageErrors();
        }
        catch (Exception)
        {
            // A malformed devtools payload is not worth interrupting the preview for.
        }
    }

    static string Str(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    void PaintPageErrors()
    {
        if (_pageErrors.Count == 0)
        {
            PageErrorBar.Visibility = Visibility.Collapsed;
            return;
        }
        var more = _pageErrors.Count > 2 ? "\n+" + (_pageErrors.Count - 2) + " more" : "";
        PageErrorText.Text = (_pageErrors.Count == 1 ? "1 page error: " : _pageErrors.Count + " page errors: ")
            + string.Join("\n", _pageErrors.Take(2)) + more;
        PageErrorBar.Visibility = Visibility.Visible;
    }

    async void FixErrors_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _pageErrors.Count == 0)
            return;
        if (Prompt.Text.Trim().Length == 0)
            Prompt.Text = "The page in the preview has errors. Fix them.";
        await Send();
    }

    async void PreviewReload_Click(object sender, RoutedEventArgs e)
    {
        if (_currentUrl != null && await LiveCore() is { } core)
            core.Navigate(_currentUrl);
        else if (_lastHtml != null)
            await OpenPage(_lastHtml);
    }

    void PreviewBrowser_Click(object sender, RoutedEventArgs e)
    {
        if (_currentUrl != null)
            OpenInBrowser(_currentUrl);
    }

    void PreviewStop_Click(object sender, RoutedEventArgs e)
    {
        _previewDismissed = true;
        StopPreview();
    }

    // Takes a picture of the page in the preview and attaches it to the next message, so the agent can check its own work.
    async void PreviewShot_Click(object sender, RoutedEventArgs e)
    {
        if (_web?.CoreWebView2 == null)
        {
            ShowBanner("Open the preview first, then take the screenshot.", InfoBarSeverity.Warning);
            return;
        }
        try
        {
            SaveAttachment(await PageCalls.Picture(_web.CoreWebView2, CancellationToken.None), "preview.png");
            if (Prompt.Text.Trim().Length == 0)
                Prompt.Text = "Here is a screenshot of the page as it renders now. Check it against what I asked for and fix anything that looks wrong.";
            Prompt.Focus(FocusState.Programmatic);
            Prompt.SelectionStart = Prompt.Text.Length;
        }
        catch (TimeoutException)
        {
            await NoAnswer();
        }
        catch (Exception ex)
        {
            ShowBanner("Could not capture the preview: " + ex.Message, InfoBarSeverity.Error);
        }
    }

    public void StopPreview()
    {
        _preview?.Dispose();
        _preview = null;
        _currentUrl = null;
        try
        {
            DropWeb();
            _pageErrors.Clear();
            PageErrorBar.Visibility = Visibility.Collapsed;
            if (_browser != null)
            {
                BrowserHost.Visibility = Visibility.Visible;
                return;
            }
            PreviewPane.Visibility = Visibility.Collapsed;
            CloseApart();
            Arrange();
            PreviewLabel.Text = "Preview site";
        }
        catch (Exception)
        {
            // The window may already be closing.
        }
    }

    static void OpenInBrowser(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception) { }
    }

    // Something the user should know when they are in another program: the title is this chat's.
    public event Action<AgentPage, string>? Tell;
    string _runProblem = "";

    // Asks before a risky command. Safe to call from any thread.
    async Task<bool> ConfirmCommand(string command, string reason)
    {
        var ev = new SseEvent { Command = command, Reason = reason };
        var done = new TaskCompletionSource<bool>();
        if (!_queue.TryEnqueue(async () =>
        {
            try
            {
                SetWorking("Waiting for your approval\u2026");
                var body = new StackPanel { Spacing = 8 };
                body.Children.Add(new TextBlock { Text = ev.Reason, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["SoftBrush"] });
                body.Children.Add(new TextBlock
                {
                    Text = ev.Command,
                    FontFamily = (FontFamily)Application.Current.Resources["MonoFont"],
                    TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = true,
                });
                var ask = command.StartsWith(AgentTools.Asks, StringComparison.Ordinal) ? "Let Code use this mini-tool?" : "";
                Tell?.Invoke(this, ask.Length > 0 ? "Needs your OK to use a mini-tool." : "Needs your OK to run a command.");
                var dialog = new ContentDialog
                {
                    Title = ask.Length > 0 ? ask : IsHitTestVisible ? "Approve command" : "Approve command in \u201C" + (ChatTitle.Length > 40 ? ChatTitle[..40] + "\u2026" : ChatTitle) + "\u201D",
                    Content = body,
                    PrimaryButtonText = "Allow",
                    CloseButtonText = "Deny",
                    DefaultButton = ContentDialogButton.Close,
                    XamlRoot = XamlRoot,
                };
                // Windows shows one such window at a time. With another one open (a second chat asking, or Get models), wait for it.
                while (_run is { IsCancellationRequested: false })
                {
                    try
                    {
                        done.TrySetResult(await dialog.ShowAsync() == ContentDialogResult.Primary);
                        return;
                    }
                    catch (System.Runtime.InteropServices.COMException)
                    {
                        await Task.Delay(700);
                    }
                }
                done.TrySetResult(false);
            }
            catch (Exception)
            {
                done.TrySetResult(false);
            }
        }))
            return false;
        return await done.Task;
    }

    async Task AskApproval(SseEvent ev)
    {
        var allow = false;
        var done = new TaskCompletionSource<bool>();
        _queue.TryEnqueue(async () =>
        {
            try
            {
                var body = new StackPanel { Spacing = 8 };
                body.Children.Add(new TextBlock { Text = ev.Reason, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["SoftBrush"] });
                body.Children.Add(new TextBlock
                {
                    Text = ev.Command,
                    FontFamily = (FontFamily)Application.Current.Resources["MonoFont"],
                    TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = true,
                });
                var dialog = new ContentDialog
                {
                    Title = "Approve command",
                    Content = body,
                    PrimaryButtonText = "Allow",
                    CloseButtonText = "Deny",
                    DefaultButton = ContentDialogButton.Close,
                    XamlRoot = XamlRoot,
                };
                var result = await dialog.ShowAsync();
                done.SetResult(result == ContentDialogResult.Primary);
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        });
        try { allow = await done.Task; }
        catch { allow = false; }
    }

    static bool IsStreamPiece(string type) => type is "delta" or "thinking" or "tool_output" or "status";

    // Callable from any thread. Text pieces wait for the next tick (about 16 a second); anything else is applied right away, in order.
    Task Post(SseEvent ev)
    {
        _events.Enqueue(ev);
        if (!IsStreamPiece(ev.Type) && Interlocked.Exchange(ref _drainQueued, 1) == 0)
            _queue.TryEnqueue(Drain);
        return Task.CompletedTask;
    }

    void StartPump()
    {
        if (_pump == null)
        {
            _pump = _queue.CreateTimer();
            _pump.Interval = TimeSpan.FromMilliseconds(60);
            _pump.Tick += (_, _) => DrainInPace();
        }
        _notBefore = 0;
        _pump.Start();
    }

    void StopPump()
    {
        _pump?.Stop();
        Drain();
    }

    void Drain()
    {
        Interlocked.Exchange(ref _drainQueued, 0);
        if (_events.IsEmpty)
            return;
        SseEvent? held = null;   // consecutive pieces of the same stream are joined into one update
        var applied = 0;
        while (applied < 400 && _events.TryDequeue(out var ev))
        {
            applied++;
            if (held != null && held.Type == ev.Type && held.ToolId == ev.ToolId && ev.Type != "status")
            {
                held.Text += ev.Text;
                continue;
            }
            if (held != null)
                Apply(held);
            held = IsStreamPiece(ev.Type) ? ev : null;
            if (held == null)
                Apply(ev);
        }
        if (held != null)
            Apply(held);
    }

    void Apply(SseEvent ev)
    {
        try { _live = ApplyEvent(ev, _live); }
        catch (Exception ex) { App.LogCrash("ApplyEvent " + ev.Type, ex); }
    }

    Task OnUi(Action action)
    {
        var done = new TaskCompletionSource();
        if (!_queue.TryEnqueue(() =>
        {
            try { action(); done.SetResult(); }
            catch (Exception ex) { done.SetException(ex); }
        }))
            done.SetException(new InvalidOperationException("The window is closed."));
        return done.Task;
    }

    // One menu for all the user's messages; it looks up which one it was opened on.
    sealed record Said(int Ordinal, string Text);
    MenuFlyout? _saidMenu;

    MenuFlyout SaidMenu()
    {
        if (_saidMenu != null)
            return _saidMenu;
        var menu = new MenuFlyout();
        Said? said = null;
        menu.Opening += (_, _) => said = (menu.Target as TextBlock)?.Tag as Said;
        var edit = new MenuFlyoutItem { Text = "Edit and resend from here" };
        edit.Click += (_, _) => { if (said != null) EditFrom(said.Ordinal); };
        var copy = new MenuFlyoutItem { Text = "Copy" };
        copy.Click += (_, _) =>
        {
            if (said == null)
                return;
            var data = new DataPackage();
            data.SetText(said.Text);
            Clipboard.SetContent(data);
        };
        menu.Items.Add(edit);
        menu.Items.Add(copy);
        return _saidMenu = menu;
    }

    // ordinal = which of the user's messages this is; -1 = the next one.
    Border AddBubble(string text, bool user, bool error, int ordinal = -1)
    {
        if (user)
            text = NiceNote(text);
        var res = Application.Current.Resources;
        var block = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            Foreground = (Brush)res[user ? "SoftBrush" : "TextBrush"],
            LineHeight = 21,
        };
        Border border;
        if (user)
        {
            block.Tag = new Said(ordinal < 0 ? _userBubbles++ : ordinal, text);
            block.ContextFlyout = SaidMenu();
            ToolTipService.SetToolTip(block, "Right-click to edit and resend from this message");
            border = new Border
            {
                Background = (Brush)res["CardBrush"],
                BorderBrush = (Brush)res["AccentBrush"],
                BorderThickness = new Thickness(3, 0, 0, 0),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 12, 0, 4),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Child = block,
            };
        }
        else if (error)
        {
            border = new Border
            {
                Background = (Brush)res["ErrorBrush"],
                BorderBrush = (Brush)res["AccentBrush"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 4, 0, 4),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Child = block,
            };
        }
        else
        {
            // Assistant narration flows inline like a terminal transcript, no card.
            border = new Border
            {
                Padding = new Thickness(6, 4, 6, 4),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Child = block,
            };
        }
        Place(border);
        ScrollEnd();
        return border;
    }

    // Consecutive tool calls share one collapsible line. The model's thinking just before a call goes inside with it.
    void AddCard(string id, string name, string args, string output, bool open, bool running = false, TextBlock? thinking = null)
    {
        var card = new ToolCard();
        card.Set(name, args, output, open, running);
        var count = Transcript.Children.Count;
        var note = thinking != null && (thinking.Tag as string) == "thinking" ? BubbleOf(thinking) : null;
        var last = count > 0 ? Transcript.Children[count - 1] : null;
        if (note != null && ReferenceEquals(last, note))
            last = count > 1 ? Transcript.Children[count - 2] : null;
        if (last is not ToolGroup group)
        {
            group = new ToolGroup();
            Transcript.Children.Add(group);
        }
        if (note != null)
        {
            Transcript.Children.Remove(note);
            if (thinking!.Text.Trim().Length > 0 || note.Child is StackPanel)
                group.AddNote(note);
        }
        group.Add(card);
        if (id.Length > 0)
            _cards[id] = card;
        _lastCard = card;
        ScrollEnd();
    }

    double _contextShare;

    void ContextBar_SizeChanged(object sender, SizeChangedEventArgs e) => ContextFill.Width = e.NewSize.Width * _contextShare;

    void PaintTokens(int total, double cost, bool known, int prompt)
    {
        var price = known ? (cost <= 0 ? (SelectedModel?.Provider == "ollama" ? "free" : "") : "~$" + cost.ToString(cost < 0.01 ? "0.0000" : "0.00")) : "price unknown";
        TokenText.Text = total <= 0 ? "" : FormatCount(total) + " tokens used" + (price.Length > 0 ? " \u00B7 " + price : "");
        ToolTipService.SetToolTip(TokenText, "What the model read and wrote in this chat. Text it still knows from the step before isn't counted again.");
        _contextShare = _context > 0 ? Math.Min(1.0, (double)prompt / _context) : 0;
        ContextFill.Width = ContextBar.ActualWidth * _contextShare;
        var pct = _context > 0 ? (int)Math.Round(100.0 * prompt / _context) : 0;
        ContextText.Text = _context > 0 ? "Chat memory " + pct + "% full" : "Chat memory";
        ToolTipService.SetToolTip(ContextBar, "How much of this chat the model can still keep in mind"
            + (_context > 0 ? ": " + FormatCount(prompt) + " of " + FormatCount(_context) + " tokens" : "") + ". When it fills up, older parts are summed up.");
    }

    static string FormatCount(int n)
    {
        if (n >= 1_000_000) return (n / 1_000_000d).ToString("0.00") + "M";
        if (n >= 1000) return (n / 1000d).ToString("0.0") + "k";
        return n.ToString();
    }

    // Many callers ask for this in one batch; it runs once, after layout, and only while the reader is at the bottom.
    void ScrollEnd()
    {
        if (_scrollPending || !_stick)
            return;
        _scrollPending = true;
        _queue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            _scrollPending = false;
            if (!_stick)        // meanwhile somebody went to a place further up
                return;
            _endAt = TranscriptScroll.ScrollableHeight;
            TranscriptScroll.ChangeView(null, _endAt, null, true);
        });
    }
}
