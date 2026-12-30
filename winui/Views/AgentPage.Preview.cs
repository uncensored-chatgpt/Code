using System.IO;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Services;
using Windows.Graphics;

namespace NoFilterGPT.Code.Views;

// The edge between the chat and the preview: drag it, or use the arrow keys. A double-click goes back to the automatic width.
public sealed partial class Splitter : UserControl
{
    readonly Border _line = new() { Width = 3, CornerRadius = new CornerRadius(1.5), Height = 44, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    double _from;
    bool _dragging;

    public event Action? Started;
    public event Action<double>? Moved;     // how far from where it was taken, to the right
    public event Action? Done;
    public event Action? Reset;

    public Splitter()
    {
        Content = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Children = { _line } };
        IsTabStop = true;
        UseSystemFocusVisuals = true;
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
        AutomationProperties.SetName(this, "Resize the preview");
        ToolTipService.SetToolTip(this, "Drag to resize. Double-click for the automatic width.");
        Paint(false);
        PointerEntered += (_, _) => Paint(true);
        PointerExited += (_, _) => Paint(_dragging);
        PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || !CapturePointer(e.Pointer))      // captured: the page under the mouse does not get it
                return;
            _dragging = true;
            _from = At(e);
            Started?.Invoke();
            e.Handled = true;
        };
        PointerMoved += (_, e) => { if (_dragging) Moved?.Invoke(At(e) - _from); };
        PointerReleased += (_, e) => ReleasePointerCapture(e.Pointer);
        PointerCaptureLost += (_, _) =>
        {
            if (!_dragging)
                return;
            _dragging = false;
            Paint(false);
            Done?.Invoke();
        };
        DoubleTapped += (_, _) => Reset?.Invoke();
        KeyDown += (_, e) =>
        {
            if (e.Key is not (Windows.System.VirtualKey.Left or Windows.System.VirtualKey.Right))
                return;
            e.Handled = true;
            Started?.Invoke();
            Moved?.Invoke(e.Key == Windows.System.VirtualKey.Left ? -24 : 24);
            Done?.Invoke();
        };
    }

    double At(PointerRoutedEventArgs e) => e.GetCurrentPoint((UIElement)Parent).Position.X;     // of the parent, which stays put

    void Paint(bool on) => _line.Background = (Brush)Application.Current.Resources[on ? "AccentBrush" : "LineBrush"];
}

// Where the preview is: beside the chat, as wide as it was dragged, or in a window of its own.
public sealed partial class AgentPage
{
    const double LeastPreview = 280;
    readonly Splitter _grip = new() { Width = 10, Margin = new Thickness(-10, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
    double _gripWidth;
    Window? _apart;

    void SetUpPreview()
    {
        Grid.SetColumn(_grip, 2);
        Canvas.SetZIndex(_grip, 5);
        Middle.Children.Add(_grip);
        _grip.Started += () => _gripWidth = PreviewColumn.ActualWidth;
        _grip.Moved += by => SizePreview(_gripWidth - by);
        _grip.Done += Settings.Save;
        _grip.Reset += () =>
        {
            Settings.PreviewShare = 0;
            Settings.Save();
            Adapt(_width);
        };
        PreviewPane.SizeChanged += (_, e) => ShowAgentLabel.Visibility = e.NewSize.Width < 440 ? Visibility.Collapsed : Visibility.Visible;
    }

    void SizePreview(double width)
    {
        var room = ChatColumn.ActualWidth + PreviewColumn.ActualWidth;
        var most = room - ChatColumn.MinWidth;
        if (most <= LeastPreview)
            return;
        Settings.PreviewShare = Math.Clamp(width, LeastPreview, most) / room;
        Adapt(_width);
    }

    // The right side is open when there is something to show in it.
    void Arrange() => ShowRightPane(FilePane.Visibility == Visibility.Visible || _apart == null && PreviewPane.Visibility == Visibility.Visible);

    void PreviewApart_Click(object sender, RoutedEventArgs e) => MovePreview();

    // The agent holds this while it looks at or operates a page, so the page is not taken away in the middle.
    readonly SemaphoreSlim _pageUse = new(1, 1);
    bool _relocating;

    sealed class PageHold(SemaphoreSlim gate) : IDisposable
    {
        int _given;
        public void Dispose() { if (Interlocked.Exchange(ref _given, 1) == 0) gate.Release(); }
    }

    async Task<IDisposable> UsePage(CancellationToken cancel)
    {
        await _pageUse.WaitAsync(cancel);
        return new PageHold(_pageUse);
    }

    // A browser view belongs to the window it was made in: moved to another one it goes white, and the keyboard stays behind.
    // So each page is opened again in the new place, at the same address and the same height.
    public async void MovePreview()
    {
        if (_relocating)
            return;
        _relocating = true;
        ApartButton.IsEnabled = false;
        var mine = await _pageUse.WaitAsync(8000);      // the agent may be waiting for an answer from the user: then not for ever
        try
        {
            string? address = null, scroll = null;
            if (_web != null)
            {
                address = _web.CoreWebView2?.Source is { Length: > 0 } s && s != "about:blank" ? s : _currentUrl;
                try { if (_web.CoreWebView2 is { } c) scroll = await c.ExecuteScriptAsync("scrollX+','+scrollY").AsTask().WaitAsync(TimeSpan.FromSeconds(1)); }
                catch (Exception) { }
                DropWeb();
            }
            var unpack = _browser?.Pack();
            if (_apart != null)
                Dock();
            else
                Detach();
            if (address != null && _preview != null)
            {
                var core = await PageCore();
                if (scroll is { Length: > 2 } && scroll != "\"0,0\"")
                {
                    void Back(Microsoft.Web.WebView2.Core.CoreWebView2 c, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs e)
                    {
                        core.NavigationCompleted -= Back;
                        _ = core.ExecuteScriptAsync("scrollTo(" + scroll.Trim('"') + ")");
                    }
                    core.NavigationCompleted += Back;
                }
                if (core.Source is "" or "about:blank")
                {
                    Loads();
                    core.Navigate(address);
                }
            }
            if (unpack != null)
                await unpack();
        }
        catch (Exception ex)
        {
            App.LogCrash("MovePreview", ex);
            ShowBanner("The page could not be shown there: " + ex.Message + " Press Reload.", InfoBarSeverity.Warning);
        }
        finally
        {
            if (mine)
                _pageUse.Release();
            _relocating = false;
            ApartButton.IsEnabled = true;
        }
    }

    Task<Microsoft.Web.WebView2.Core.CoreWebView2>? _making;

    // The browser view of the preview, made when it is first needed. Whoever asks while it is being made waits for the same one.
    Task<Microsoft.Web.WebView2.Core.CoreWebView2> PageCore()
    {
        async Task<Microsoft.Web.WebView2.Core.CoreWebView2> Make()
        {
            var web = new WebView2();
            _web = web;
            PreviewHost.Child = web;
            await AgentBrowser.InPlace(web);
            await web.EnsureCoreWebView2Async();
            await WatchPage(web.CoreWebView2);
            return web.CoreWebView2;
        }
        if (_web == null)
            _making = null;
        return _making ??= Make();
    }

    // The page in the preview, if there is one. A frozen page cannot even be reloaded, so it makes room for a new one first.
    async Task<Microsoft.Web.WebView2.Core.CoreWebView2?> LiveCore()
    {
        if (_web?.CoreWebView2 is not { } core)
            return null;
        if (await PageCalls.Answers(core))
            return core;
        if (_web?.CoreWebView2 == core)
            DropWeb();
        return await PageCore();
    }

    // ---- waiting for the page: an action must not hit a page that is about to be replaced ----

    Task _coming = Task.CompletedTask;      // a page was just written; this ends when the preview was told to show it
    TaskCompletionSource? _pageLoad;         // open while the page in the preview loads
    ulong _loadId;                          // 0 = it was told to, but has not begun

    // Call right before telling the page to load. It only reports the beginning a moment later.
    void Loads()
    {
        _loadId = 0;
        _pageLoad ??= new();
    }

    void Loaded()
    {
        _pageLoad?.TrySetResult();
        _pageLoad = null;
    }

    async Task Settled(CancellationToken cancel)
    {
        await Task.WhenAny(_coming, Task.Delay(8000, cancel));
        cancel.ThrowIfCancellationRequested();
        if (_pageLoad is not { } loading)
            return;
        await Task.WhenAny(loading.Task, Task.Delay(8000, cancel));
        cancel.ThrowIfCancellationRequested();
        if (_pageLoad == loading && !loading.Task.IsCompleted)
            _pageLoad = null;        // something on it never arrives: the next action need not wait for that again
    }

    void Reopen(Microsoft.Web.WebView2.Core.CoreWebView2 core)
    {
        Loads();
        if (core.Source is "" or "about:blank" && _currentUrl != null)
            core.Navigate(_currentUrl);
        else
            core.Reload();
    }

    // The page did not answer in time. Frozen: it is closed, which also gives the computer its power back. Returns what to tell the agent.
    async Task<string> NoAnswer()
    {
        if (_web?.CoreWebView2 is { } core && await PageCalls.Answers(core))
        {
            ShowBanner("The page is too busy to take a picture of it or use it.", InfoBarSeverity.Warning);
            return "the page is running, but it was too busy to answer within 20 seconds. It probably does or draws far too much at once. Make it lighter, then try again.";
        }
        DropWeb();
        PreviewHost.Child = new TextBlock
        {
            Text = "This page stopped responding, so it was closed. Press Reload to open it again.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(16),
            Foreground = (Brush)Application.Current.Resources["MutedBrush"],
        };
        return "the page froze and did not answer for 20 seconds, so the app closed it. The usual reasons are an endless loop, far too much work in one go, or an open alert(), confirm() or prompt() box. Find the reason in the code and fix it before you look at the page again.";
    }

    void DropWeb()
    {
        if (_web == null)
            return;
        // Detach the listeners before the browser goes away, so nothing can call back into a closed preview.
        foreach (var (receiver, handler) in _pageWatchers)
        {
            try { receiver.DevToolsProtocolEventReceived -= handler; } catch (Exception) { }
        }
        _pageWatchers.Clear();
        _webKeep.Clear();
        try { _web.Close(); } catch (Exception) { }
        PreviewHost.Child = null;
        _web = null;
        _making = null;
        Loaded();
    }

    void Detach()
    {
        try
        {
            var scale = XamlRoot?.RasterizationScale ?? 1;
            var size = new SizeInt32((int)(Math.Max(PreviewPane.ActualWidth, 700) * scale), (int)((Math.Max(PreviewPane.ActualHeight, 460) + 40) * scale));
            var bar = new Grid { Height = 40, Padding = new Thickness(14, 0, 150, 0) };
            bar.Children.Add(new TextBlock { Text = "Live preview", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            var root = new Grid { Background = (Brush)Application.Current.Resources["ChromeBrush"], RequestedTheme = ElementTheme.Dark };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());
            root.Children.Add(bar);
            var window = new Window { Title = "Live preview \u00B7 NoFilterGPT Code", Content = root, ExtendsContentIntoTitleBar = true };
            window.SetTitleBar(bar);
            MainWindow.StyleCaptionButtons(window.AppWindow);
            var icon = Path.Combine(AppContext.BaseDirectory, "Assets", "favicon.ico");
            if (File.Exists(icon))
                window.AppWindow.SetIcon(icon);
            // The X puts the preview back first. Only then is the window really closed.
            window.AppWindow.Closing += (_, e) =>
            {
                if (_apart != window)
                    return;
                e.Cancel = true;
                _queue.TryEnqueue(MovePreview);
            };
            Middle.Children.Remove(PreviewPane);
            Grid.SetColumn(PreviewPane, 0);
            Grid.SetRow(PreviewPane, 1);
            root.Children.Add(PreviewPane);
            _apart = window;
            PaintApart();
            Arrange();
            if (Services.OneCopy.TestCopy)
                MainWindow.KeepAway(window, new RectInt32(-8000, 1400, size.Width, size.Height));
            else
            {
                window.AppWindow.MoveAndResize(PlaceFor(size));
                window.Activate();
            }
        }
        catch (Exception ex)
        {
            App.LogCrash("Preview window", ex);
            Dock();
            ShowBanner("Could not open the preview in its own window: " + ex.Message, InfoBarSeverity.Error);
        }
    }

    void Dock()
    {
        var window = _apart;
        _apart = null;
        if (window != null)
        {
            try
            {
                if (window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored } && !Services.OneCopy.TestCopy)
                {
                    var (at, size) = (window.AppWindow.Position, window.AppWindow.Size);
                    Settings.PreviewWindow = at.X + "," + at.Y + "," + size.Width + "," + size.Height;
                    Settings.Save();
                }
            }
            catch (Exception) { }
            (window.Content as Grid)?.Children.Remove(PreviewPane);
        }
        if (PreviewPane.Parent == null)
        {
            Grid.SetRow(PreviewPane, 0);
            Grid.SetColumn(PreviewPane, 2);
            Middle.Children.Add(PreviewPane);
        }
        if (PreviewPane.Visibility == Visibility.Visible)
            FilePane.Visibility = Visibility.Collapsed;
        PaintApart();
        Arrange();
        try { window?.Close(); } catch (Exception) { }
    }

    // The app is closing: without this the second window would keep it running.
    public void CloseApart()
    {
        if (_apart != null)
            Dock();
    }

    // Where that window was last time, if that is still on a screen; else over the middle of the app.
    RectInt32 PlaceFor(SizeInt32 size)
    {
        var n = Settings.PreviewWindow.Split(',');
        if (n.Length == 4 && int.TryParse(n[0], out var x) && int.TryParse(n[1], out var y) && int.TryParse(n[2], out var w) && int.TryParse(n[3], out var h) && w >= 300 && h >= 200)
        {
            var was = new RectInt32(x, y, w, h);
            if (DisplayArea.GetFromRect(was, DisplayAreaFallback.None) is { } screen)
                return Inside(was, screen.WorkArea);
        }
        var main = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(XamlRoot.ContentIslandEnvironment.AppWindowId);
        var area = DisplayArea.GetFromWindowId(main.Id, DisplayAreaFallback.Nearest).WorkArea;
        return Inside(new RectInt32(main.Position.X + (main.Size.Width - size.Width) / 2, main.Position.Y + (main.Size.Height - size.Height) / 2, size.Width, size.Height), area);
    }

    static RectInt32 Inside(RectInt32 r, RectInt32 area)
    {
        int w = Math.Min(r.Width, area.Width), h = Math.Min(r.Height, area.Height);
        return new RectInt32(Math.Clamp(r.X, area.X, area.X + area.Width - w), Math.Clamp(r.Y, area.Y, area.Y + area.Height - h), w, h);
    }

    // Its own window has a title and an X, and that X puts the preview back. The same again below them would only confuse.
    void PaintApart()
    {
        var docked = _apart == null ? Visibility.Visible : Visibility.Collapsed;
        PreviewName.Visibility = ApartButton.Visibility = ClosePreviewButton.Visibility = docked;
        _browser?.ShowApart(_apart != null);
    }

    // A page in a minimised window is not drawn, and a picture of it would never come.
    void UnfoldPreview()
    {
        if (_apart?.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } folded)
            folded.Restore(false);
    }

    // For pictures in test copies.
    public void TestShare(double share)
    {
        UpdateLayout();
        SizePreview(share * (ChatColumn.ActualWidth + PreviewColumn.ActualWidth));
        Settings.Save();
    }
}
