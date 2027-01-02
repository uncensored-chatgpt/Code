using System.IO;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using NoFilterGPT.Code.Services;
using NoFilterGPT.Code.Views;
using Windows.Graphics;

namespace NoFilterGPT.Code;

public sealed partial class MainWindow : Window
{
    public UiSettings Settings { get; }

    AgentPage _agent;      // the chat in front
    readonly ChatPage _chat;
    readonly ProxiesPage _proxies;
    readonly MiniToolsPage _tools;

    public MainWindow()
    {
        Settings = UiSettings.Load();
        Offline.Start(Settings);        // before anything goes online
        ProxyPool.Instance.OwnProxy = Settings.OwnProxy;
        _ = Task.Run(AgentBrowser.CleanUp);
        InitializeComponent();
        _agent = AddPage();
        _chat = new ChatPage();
        NavChat.Visibility = ChatPage.Available ? Visibility.Visible : Visibility.Collapsed;
        _proxies = new ProxiesPage();
        _tools = new MiniToolsPage(Settings);
        _tools.SignIn += () => Go("account");
        _tools.Balance += PaintCredits;
        _tools.InChat += words =>
        {
            Nav.SelectedItem = NavCode;
            ShowCode();
            _agent.Suggest(words);
        };
        MyTools.Use(Settings);
        ToolRunner.Ui = DispatcherQueue;
        AgentTools.RanOut += (id, name) => DispatcherQueue.TryEnqueue(() => _agent.Announce(name + " is used up for today.", "Top up", () => _tools.TopUp(id, Content.XamlRoot)));
        ToolRunner.Ask = (text, picture, cancel) => ToolRunner.OnUi(() => _agent.AskModel(text, picture, cancel));
        _tools.Build += (folder, message, send) =>
        {
            Nav.SelectedItem = NavCode;
            ShowCode();
            _agent.BuildTool(folder, message, send);
        };
        _tools.UseInCode += (file, text) =>
        {
            Nav.SelectedItem = NavCode;
            ShowCode();
            _ = _agent.Bring(file, text);
        };
        _chat.UnreadChanged += n =>
        {
            ChatBadge.Value = Math.Min(n, 99);
            ChatBadge.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
        };
        _chat.UseInAgent += text =>
        {
            Nav.SelectedItem = NavCode;
            ShowCode();
            _chat.Left();
            _agent.SetPrompt(text);
        };
        Offline.Changed += () => DispatcherQueue.TryEnqueue(OfflineChanged);
        PaintOffline();
        Activated += (_, e) =>
        {
            _inFront = e.WindowActivationState != WindowActivationState.Deactivated;
            if (!_inFront)
                return;
            Notify.Clear();
            if (_started)
                Account.LookAgain();
            if (_proNews)
                TellPro();
        };
        Account.GotPro += () => DispatcherQueue.TryEnqueue(() =>
        {
            _tools.Load();
            _proNews = true;
            if (_inFront || OneCopy.TestCopy)
                TellPro();      // else when they are back from the browser
        });
        PaintAccount();
        PaintCredits(null);
        Account.Changed += () => DispatcherQueue.TryEnqueue(PaintAccount);
        ShowCode();
        Nav.SelectedItem = NavCode;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        StyleCaptionButtons(AppWindow);
        SizeToScreen();
        var ico = Path.Combine(AppContext.BaseDirectory, "Assets", "favicon.ico");
        if (File.Exists(ico))
            AppWindow.SetIcon(ico);
        var logo = Path.Combine(AppContext.BaseDirectory, "Assets", "logo.png");
        if (File.Exists(logo))
            Logo.Source = new BitmapImage(new Uri(logo));
        Closed += (_, _) =>
        {
            if (_started)
                _agent.SaveDraft();     // before that, last time's draft has not been read yet
            foreach (var page in Pages)
            {
                page.CloseApart();
                page.StopPreview();
            }
            _chat.Stop();
            LocalEngine.Stop();
            ToolRunner.StopAll();
            // A downloaded update goes in now, so the next start is already the new version.
            if (Updater.ReadyVersion != null)
                Updater.Install(relaunch: false);
        };
        _ = Boot();
    }

    bool _started;

    async Task Boot()
    {
        try { AppConfig.EnsurePath(); }
        catch (Exception) { }
        if (!await TermsDialog.Agreed(Root, Settings))
        {
            Close();
            Application.Current.Exit();
            return;
        }
        // Proxies are found and tested from the moment the app opens, so they are ready when a fetch needs one.
        ProxyPool.Instance.Start();
        await _agent.OnReady();
        _started = true;
        Updater.Start();
        OpenCount.Start();
        _ = Account.Refresh();
        _tools.Load();
        _chat.Start(Settings);
        // Optional launch arguments: --workspace <folder> and --send "<message>".
        var args = Environment.GetCommandLineArgs();
        var changed = "";
        for (var i = 1; i < args.Length - 1; i++)
            if (args[i] == "--workspace")
                _agent.UseWorkspace(args[i + 1]);
            else if (args[i] == "--page" && OneCopy.TestCopy)
                Go(args[i + 1]);
            else if (args[i] == "--chat" && OneCopy.TestCopy)
            {
                _agent.OpenChat(args[i + 1]);
                await _agent.Opened(args[i + 1]);
            }
            else if (args[i] == "--lag" && OneCopy.TestCopy)
                _ = _agent.TestLag(args[i + 1]);
            else if (args[i] == "--findlag" && OneCopy.TestCopy)
                _ = _agent.TestFind(args[i + 1]);
            else if (args[i] == "--seen" && OneCopy.TestCopy)
                _ = _agent.TestSeen(args[i + 1]);
            else if (args[i] == "--find" && OneCopy.TestCopy)
                _agent.OpenFind(args[i + 1]);
            else if (args[i] == "--preview" && OneCopy.TestCopy)
                await _agent.OpenPage(args[i + 1]);
            else if (args[i] == "--wait" && OneCopy.TestCopy && int.TryParse(args[i + 1], out var ms))
                await Task.Delay(ms);
            else if (args[i] == "--share" && OneCopy.TestCopy)
                _agent.TestShare(double.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture));
            else if (args[i] == "--change" && OneCopy.TestCopy)
                changed = args[i + 1];
            else if (args[i] == "--paste" && OneCopy.TestCopy)
                _agent.PasteFile(args[i + 1]);
            else if (args[i] is "--delete" or "--use-then-delete" && OneCopy.TestCopy)
                _agent.AskDelete(args[i + 1], afterUse: args[i] == "--use-then-delete");
            else if (args[i] == "--step" && OneCopy.TestCopy && int.TryParse(args[i + 1], out var by))
                _agent.StepFind(by);
            else if (args[i] == "--pick" && OneCopy.TestCopy)
                _agent.PickFound(args[i + 1]);
            else if (args[i] == "--tool" && OneCopy.TestCopy)
            {
                Go("mini-tools");
                await _tools.Test(args[i + 1]);
            }
            else if (args[i] == "--search" && OneCopy.TestCopy)
                _agent.SearchAll(args[i + 1]);
        // --change opens the changes of one file once the first run is over.
        if (changed.Length > 0)
            _ = _agent.TestChange(changed);
        // The first --send starts a new chat; any further ones are typed in while it runs, so they queue.
        var first = true;
        for (var i = 1; i < args.Length - 1; i++)
        {
            if (args[i] != "--send")
                continue;
            if (first)
                _ = _agent.SendNow(args[i + 1]);
            else
                _agent.TypeAndSend(args[i + 1]);
            first = false;
            await Task.Delay(2500);
        }
    }

    const int StyleIndex = -20, NoActivate = 0x08000000, ToolWindow = 0x00000080;
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern nint GetStyle(IntPtr window, int index);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern nint SetStyle(IntPtr window, int index, nint value);

    // For automatic tests: off the screen, not in the taskbar, and it can never take the keyboard from what you are doing.
    public void ShowForTest()
    {
        // NOFILTERGPT_SIZE=1300x900 for pictures of other window sizes.
        var size = (Environment.GetEnvironmentVariable("NOFILTERGPT_SIZE") ?? "").Split('x');
        KeepAway(this, size.Length == 2 && int.TryParse(size[0], out var w) && int.TryParse(size[1], out var h)
            ? new RectInt32(-8000, 0, w, h) : new RectInt32(-8000, 0, 2100, 1300));
    }

    public static void KeepAway(Window made, RectInt32 place)
    {
        var window = WinRT.Interop.WindowNative.GetWindowHandle(made);
        SetStyle(window, StyleIndex, GetStyle(window, StyleIndex) | NoActivate | ToolWindow);
        try { made.AppWindow.IsShownInSwitchers = false; }
        catch (Exception) { }       // tests run on a desktop of their own, without a taskbar to leave it out of
        made.AppWindow.MoveAndResize(place);
        made.AppWindow.Show(false);
    }

    // In front, not minimized, and on a screen that exists (a second screen may have been unplugged).
    public async Task ComeForward()
    {
        if (OneCopy.TestCopy)
            return;
        try
        {
            var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
            var at = AppWindow.Position;
            var size = AppWindow.Size;
            var seen = Math.Min(at.X + size.Width, area.X + area.Width) - Math.Max(at.X, area.X) > 200 && at.Y >= area.Y - 20 && at.Y < area.Y + area.Height - 80;
            if (!seen && (AppWindow.Presenter as OverlappedPresenter)?.State != OverlappedPresenterState.Minimized)
                SizeToScreen();
            AppWindow.Show();
            await OneCopy.Raise(WinRT.Interop.WindowNative.GetWindowHandle(this));
        }
        catch (Exception ex) { App.LogCrash("ComeForward", ex); }
    }

    // Asked by another start of the app, from another thread.
    public Task<bool> ShowAgain()
    {
        var done = new TaskCompletionSource<bool>();
        if (!DispatcherQueue.TryEnqueue(async () =>
        {
            await ComeForward();
            done.TrySetResult(true);
        }))
            done.TrySetResult(false);
        return done.Task;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr hwnd);

    // AppWindow sizes are physical pixels. A fixed 1280x840 came out tiny on a scaled display and cut the composer off.
    void SizeToScreen()
    {
        try
        {
            var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
            if (scale < 1)
                scale = 1;
            var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
            var width = (int)Math.Min(area.Width * 0.94, 1440 * scale);
            var height = (int)Math.Min(area.Height * 0.94, 920 * scale);
            AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
        }
        catch (Exception)
        {
            AppWindow.Resize(new SizeInt32(1600, 1000));
        }
    }

    public static void StyleCaptionButtons(Microsoft.UI.Windowing.AppWindow window)
    {
        var bar = window.TitleBar;
        bar.ButtonBackgroundColor = Windows.UI.Color.FromArgb(0, 0, 0, 0);
        bar.ButtonInactiveBackgroundColor = Windows.UI.Color.FromArgb(0, 0, 0, 0);
        bar.ButtonForegroundColor = Windows.UI.Color.FromArgb(255, 212, 212, 216);
        bar.ButtonInactiveForegroundColor = Windows.UI.Color.FromArgb(255, 156, 163, 175);
        bar.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(255, 255, 56, 96);
        bar.ButtonHoverForegroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
        bar.ButtonPressedBackgroundColor = Windows.UI.Color.FromArgb(255, 255, 87, 114);
        bar.ButtonPressedForegroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
    }

    void Nav_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.IsSettingsInvoked)
        {
            _ = ShowSettings();
            return;
        }
        Go((args.InvokedItemContainer as NavigationViewItem)?.Tag as string);
    }

    void Go(string? tag)
    {
        if (tag is "motions" or "topup" or "signedin" or "foldermenu" && OneCopy.TestCopy)
        {
            if (tag == "motions")
                _agent.ShowMotions();
            else if (tag == "foldermenu")
                _agent.ShowFolderMenu();
            else if (tag == "topup")
                _agent.Celebrate("topup", "10 million extra tokens", "Thank you! They are ready to use.");
            else
                _agent.Celebrate("done", "You're signed in", "All models in your subscription are ready.");
            return;
        }
        if (tag is "settings" or "update" && OneCopy.TestCopy)
        {
            _ = ShowSettings(check: tag == "update");
            return;
        }
        if (tag == "apart" && OneCopy.TestCopy)
        {
            _agent.MovePreview();
            return;
        }
        if (tag == "emoji" && OneCopy.TestCopy)
        {
            _chat.ShowEmoji();
            return;
        }
        if (tag is "models" or "local" && OneCopy.TestCopy)
        {
            if (tag == "models")
                _agent.OpenModelList();
            else
                _agent.ChooseLocal();
            return;
        }
        if (tag == "limit" && OneCopy.TestCopy)
        {
            _ = _agent.MoreTokens(ranOut: true);
            return;
        }
        if (tag == "online")
        {
            _ = SetOffline(false);
            return;
        }
        if (tag == "offline" && OneCopy.TestCopy)
        {
            _ = SetOffline(true);
            return;
        }
        if (tag == "credits")
        {
            _tools.AddCredits(Content.XamlRoot);
            return;
        }
        if (tag == "account")
        {
            // Signing in reports on the Code page.
            if (!Account.SignedIn)
            {
                Nav.SelectedItem = NavCode;
                ShowCode();
                _chat.Left();
            }
            _ = _agent.AccountMenu(NavAccount);
            return;
        }
        ShowPage(tag);
    }

    string _page = "";

    void ShowPage(string? tag)
    {
        _page = tag ?? "";
        if (tag is "chat" or "proxies" or "mini-tools")
        {
            Host.Content = Offline.On && tag != "mini-tools" ? NeedsInternet(tag == "chat" ? "Community" : "Proxies")
                : tag switch { "chat" => _chat, "proxies" => _proxies, _ => (UIElement)_tools };
            HostBack.Visibility = Visibility.Visible;
        }
        else
            ShowCode();
        if (tag == "proxies" && !Offline.On)
            _proxies.Load();
        if (tag == "mini-tools")
            _tools.Load();
        if (tag == "chat" && !Offline.On)
            _chat.Shown();
        else
            _chat.Left();
    }

    // ------------------------------------------------------------------ offline mode

    static UIElement NeedsInternet(string what)
    {
        var res = Application.Current.Resources;
        TextBlock Line(string text, double size, string brush, bool bold = false) => new()
        {
            Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)res[brush], FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
        };
        var online = new Button { Content = "Go online", Style = (Style)res["PrimaryButton"], HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        online.Click += (_, _) => Offline.Switch(false);
        return new StackPanel
        {
            Spacing = 8, MaxWidth = 420, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                new FontIcon { Glyph = "\uE709", FontSize = 36, Foreground = (Microsoft.UI.Xaml.Media.Brush)res["AccentBrush"], Margin = new Thickness(0, 0, 0, 6) },
                Line(what + " needs the internet", 20, "TextBrush", bold: true),
                Line("Offline mode is on, so only models and tools on this PC are used.", 14, "SoftBrush"),
                online,
            },
        };
    }

    // In the left bar: that the mode is on, and what does not work meanwhile.
    void PaintOffline()
    {
        var on = Offline.On;
        NavOffline.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        ToolTipService.SetToolTip(NavOffline, "Only models and tools on this PC are used. Press to go online.");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(NavOffline, "Offline mode is on. Press to go online");
        foreach (var (item, name, note) in new[] { (NavChat, "Community", "Needs internet"), (NavProxies, "Proxies", "Needs internet"), (NavTools, "Mini-tools", "Most need internet") })
        {
            item.Content = !on ? name : new StackPanel
            {
                Padding = new Thickness(0, 8, 0, 8),
                Children =
                {
                    new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = note, FontSize = 12, Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["MutedBrush"], TextTrimming = TextTrimming.CharacterEllipsis },
                },
            };
            item.Opacity = on ? 0.6 : 1;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(item, on ? name + ", " + note.ToLowerInvariant() : name);
            ToolTipService.SetToolTip(item, on ? note : null);
        }
        NavCredits.IsEnabled = !on;
    }

    // From the switch in Settings, the item in the left bar, or a "Go online" button.
    async Task SetOffline(bool on)
    {
        if (on == Offline.On)
            return;
        if (on && Pages.Where(p => p.WorksOnline).ToList() is { Count: > 0 } working)
        {
            var ask = new ContentDialog
            {
                Title = "Code is using a cloud model right now",
                Content = new TextBlock { Text = "Offline mode stops " + (working.Count == 1 ? "\u201C" + working[0].ChatTitle + "\u201D" : working.Count + " chats that are working") + ". What is done so far stays.", TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = "Stop and go offline", CloseButtonText = "Stay online", DefaultButton = ContentDialogButton.Close, XamlRoot = Root.XamlRoot,
            };
            if (await ask.ShowAsync() != ContentDialogResult.Primary)
                return;
            foreach (var page in working)
                page.StopWork();
            for (var i = 0; i < 50 && working.Any(p => p.Busy); i++)
                await Task.Delay(100);
        }
        Offline.Switch(on);
    }

    // The cloud model that was chosen comes back with the internet.
    async void OfflineChanged()
    {
        if (Offline.On)
            Settings.OnlineModel = _agent.SelectedModel is { Provider: not "ollama", Model.Length: > 0 } m ? m.Provider + "|" + m.EndpointId + "|" + m.Model : "";
        else if (Settings.OnlineModel.Split('|', 3) is [var provider, var endpoint, var model])
            (Settings.Provider, Settings.EndpointId, Settings.Model, Settings.OnlineModel) = (provider, endpoint, model, "");
        Settings.Save();
        PaintOffline();
        if (HostBack.Visibility == Visibility.Visible)
            ShowPage(_page);
        else
            _tools.Load();
        foreach (var page in Pages.ToList())
            await page.OfflineChanged();
        _agent.SayOffline();
        if (Offline.On)
            return;
        _ = Account.Refresh();
        ProxyPool.Instance.EnsureFilling();
    }

    // Something a chat has to say while the user may be in another program.
    void Tell(AgentPage from, string what)
    {
        var title = from.ChatTitle.Length > 80 ? from.ChatTitle[..80] + "\u2026" : from.ChatTitle;
        Notify.Show(from.ChatId, title, what, WinRT.Interop.WindowNative.GetWindowHandle(this), () => DispatcherQueue.TryEnqueue(async () =>
        {
            await ComeForward();
            Nav.SelectedItem = NavCode;
            ShowCode();
            _chat.Left();
            if (Pages.Contains(from))
                Front(from);
            else
                _agent.OpenChat(from.ChatId);       // it was finished and has left the window since
        }));
    }

    // Add credits is in the left bar on every page, with what is there now.
    int? _credits;
    void PaintCredits(int? cents)
    {
        _credits = Account.SignedIn ? cents : null;
        NavCredits.Visibility = Account.SignedIn ? Visibility.Visible : Visibility.Collapsed;
        CreditsHave.Text = _credits is { } have ? "Balance " + MiniTools.Money(have) : "";
        CreditsHave.Visibility = _credits == null ? Visibility.Collapsed : Visibility.Visible;
        var name = "Add credits" + (_credits == null ? "" : ", " + CreditsHave.Text);
        ToolTipService.SetToolTip(NavCredits, name);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(NavCredits, name);
    }

    bool _inFront, _proNews;

    void TellPro()
    {
        _proNews = false;
        _agent.WelcomePro();
    }

    void PaintAccount()
    {
        PaintCredits(_credits);
        AccountTitle.Text = !Account.SignedIn ? "Sign in" : Account.Pro ? "Pro plan" : "Free plan";
        AccountUse.Text = !Account.SignedIn ? "For cloud models" : !Account.Pro && Account.Models.Length == 0 ? "Get Pro" : !Account.Limited ? "No daily limit"
            : Account.UsedPercent >= 100 && Account.Extra > 0 ? LimitDialog.Amount(Account.Extra) + " extra left" : Account.UsedPercent + "% used today";
        AccountUse.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[AccountUse.Text == "Get Pro" || Account.SignedIn && Account.Limited && Account.UsedPercent >= 80 && Account.Extra <= 0 ? "AccentBrush" : "MutedBrush"];
        ToolTipService.SetToolTip(NavAccount, Account.SignedIn ? Account.Email : "Use your NoFilterGPT account");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(NavAccount, AccountTitle.Text + ", " + AccountUse.Text);
    }

    // ------------------------------------------------------------------ one page per open chat

    const int MostWorking = 4;
    IEnumerable<AgentPage> Pages => Chats.Children.OfType<AgentPage>();

    AgentPage AddPage()
    {
        var page = new AgentPage(Settings);
        page.BesidePage = () =>
        {
            if (Pages.Count(p => p.Busy) >= MostWorking)
                return null;
            var fresh = AddPage();
            _ = fresh.Prepare();
            Front(fresh);
            return fresh;
        };
        page.ShowChat = id =>
        {
            if (Pages.FirstOrDefault(p => p != page && p.ChatId == id) is not { } other)
                return false;
            Front(other);
            return true;
        };
        page.InFront = () => page == _agent && HostBack.Visibility == Visibility.Collapsed;
        page.IsWorking = id => Pages.Any(p => p.Busy && p.ChatId == id);
        page.AnyWorking = () => Pages.Any(p => p.Busy);
        page.Tell += Tell;
        page.SignedIn += () => _ = ComeForward();
        page.SigningIn += () =>
        {
            Nav.SelectedItem = NavCode;
            ShowCode();
            _chat.Left();
        };
        page.AddCredits += () =>
        {
            _tools.AddCredits(Content.XamlRoot);
        };
        page.StateChanged += from =>
        {
            foreach (var p in Pages.Where(p => p != from).ToList())
                _ = p.RefreshList();
            if (!from.Busy && MyTools.Has(from.ProjectFolder))
            {
                // Code worked on a mini-tool: say where it is now.
                ToolRunner.Restart(from.ProjectFolder);
                var tool = MyTools.Read(from.ProjectFolder);
                if (tool.Problem.Length == 0 && !MyTools.Untouched(tool))
                    _agent.Announce("\u201C" + tool.Name + "\u201D is under Mini-tools.", "Open it", () =>
                    {
                        Nav.SelectedItem = NavTools;
                        ShowPage("mini-tools");
                        _tools.OpenMine(tool.Folder);
                    });
                return;
            }
            if (!from.Busy && from.SelectedModel is { Paid: true })
                _tools.Load();      // the answer was paid from the balance shown on the left
            if (from != _agent && !from.Busy)
            {
                var title = from.ChatTitle.Length > 60 ? from.ChatTitle[..60] + "\u2026" : from.ChatTitle;
                _agent.Announce("\u201C" + title + "\u201D is done.", "Open", () => { if (Pages.Contains(from)) Front(from); });
            }
        };
        Chats.Children.Add(page);
        return page;
    }

    void ShowCode()
    {
        _page = "";
        HostBack.Visibility = Visibility.Collapsed;
        Host.Content = null;
    }

    // Puts one chat in front. The one that was there stays only if it is working; an idle one is on disk and opens again from the list.
    void Front(AgentPage page)
    {
        var before = _agent;
        _agent = page;
        foreach (var p in Pages)
        {
            var front = p == page;
            Canvas.SetZIndex(p, front ? 1 : 0);
            p.IsHitTestVisible = front;
            p.IsEnabled = front;
        }
        if (before != page && !before.Busy && Chats.Children.Contains(before))
        {
            page.TakeDraft(before.Retire());
            Chats.Children.Remove(before);
        }
        _ = page.RefreshList();
    }

    async Task AskReset()
    {
        TextBlock Say(string text, string brush = "SoftBrush") => new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[brush] };
        var chats = new CheckBox { Content = "Also delete all my chats" };
        var body = new StackPanel { Spacing = 10, Width = 400 };
        body.Children.Add(Say("This removes your settings, your sign-in here, your Community name, models and proxies you connected with their keys, and what the app's browser remembers."));
        body.Children.Add(Say("Your project files, models you downloaded and mini-tools you made stay. So do your subscription and credits: just sign in again."));
        body.Children.Add(chats);
        body.Children.Add(Say((Pages.Any(p => p.Busy) ? "Code is still working. The reset stops it. " : "") + "This cannot be undone.", "MutedBrush"));
        var ask = new ContentDialog
        {
            Title = "Reset NoFilterGPT Code?", Content = body, PrimaryButtonText = "Reset and restart", CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close, XamlRoot = Root.XamlRoot,
        };
        if (await ask.ShowAsync() != ContentDialogResult.Primary)
            return;
        await StartOver.Begin(chats.IsChecked == true);
        Close();
        Application.Current.Exit();
    }

    async Task ShowSettings(bool check = false)
    {
        try
        {
            var cfg = AppConfig.Public();
            var dialog = new SettingsDialog(cfg) { XamlRoot = Root.XamlRoot };
            if (check)
                _ = dialog.CheckUpdates();
            var result = await dialog.ShowAsync();
            if (dialog.RestartAsked)
            {
                _agent.RestartForUpdate();
                return;
            }
            if (dialog.ResetAsked)
            {
                await AskReset();
                return;
            }
            if (dialog.SignInAsked)
            {
                _ = _agent.SignIn();
                return;
            }
            if (dialog.FeedbackAsked)
            {
                await FeedbackDialog.Show(Content.XamlRoot);
                return;
            }
            if (result != ContentDialogResult.Primary)
                return;
            AppConfig.Save(dialog.ToJson());
            await SetOffline(dialog.OfflineWanted);
            await _agent.ReloadModels();
        }
        catch (Exception ex)
        {
            var error = new ContentDialog
            {
                Title = "Settings",
                Content = ex.Message,
                CloseButtonText = "Close",
                XamlRoot = Root.XamlRoot,
            };
            await error.ShowAsync();
        }
    }
}
