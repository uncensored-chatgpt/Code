using System.IO;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

// Shows how many proxies are ready, and lists the user's own. The shared ones are only counted, never listed. Testing happens by itself the whole time the app is open, so there is nothing to press.
public sealed partial class ProxiesPage : UserControl
{
    static readonly TimeSpan Ready = TimeSpan.FromMinutes(15);
    readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _repaint;
    bool _adding;
    string _painted = "";

    public ProxiesPage()
    {
        InitializeComponent();
        _repaint = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _repaint.Interval = TimeSpan.FromSeconds(2);
        _repaint.Tick += (_, _) => Paint();
        Unloaded += (_, _) => _repaint.Stop();
    }

    static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    public void Load()
    {
        ProxyPool.Instance.EnsureFilling();
        _painted = "";
        Paint();
        _repaint.Start();
    }

    static readonly Dictionary<string, Microsoft.UI.Xaml.Media.Imaging.BitmapImage> Flags = [];

    static bool IsCode(string c) => c.Length == 2 && char.IsAsciiLetter(c[0]) && char.IsAsciiLetter(c[1]);

    // Windows has no flag characters, so the flags are small pictures, each fetched once.
    static Microsoft.UI.Xaml.Media.Imaging.BitmapImage? Flag(string country)
    {
        if (!IsCode(country) || Offline.On)
            return null;
        var code = country.ToLowerInvariant();
        if (!Flags.TryGetValue(code, out var image))
            Flags[code] = image = new(new Uri("https://flagcdn.com/40x30/" + code + ".png"));
        return image;
    }

    static string CountryName(string country)
    {
        if (!IsCode(country))
            return "—";
        try { return new System.Globalization.RegionInfo(country).EnglishName; }
        catch (ArgumentException) { return country; }
    }

    static string Ago(DateTime when)
    {
        if (when == default)
            return "failed last test";
        var m = (DateTime.UtcNow - when).TotalMinutes;
        return m < 1 ? "just now" : (int)m + " min ago";
    }

    void Paint()
    {
        var pool = ProxyPool.Instance;
        var rows = pool.Rows(200);
        var ready = rows.Where(r => r.LastOk > DateTime.UtcNow - Ready).ToList();
        LiveCount.Text = ready.Count.ToString();
        MineCount.Text = rows.Count(r => r.Mine).ToString();
        CountryCount.Text = ready.Select(r => r.Country).Where(c => c.Length > 0).Distinct().Count().ToString();
        var speeds = ready.Select(r => r.LatencyMs).Order().ToList();
        SpeedText.Text = speeds.Count > 0 ? (speeds[speeds.Count / 2] / 1000.0).ToString("0.0") + " s" : "—";
        var on = App.Window?.Settings.PreferProxy != false;
        StateText.Text = (pool.Checking ? "Testing in the background" : ready.Count > 0 ? "Tested and ready" : "Looking for working proxies")
            + (pool.LastCheck != default ? " · last check " + Ago(pool.LastCheck) : "")
            + (on ? " · the agent uses one when a page needs it" : " · switched off under the gear on the Code page")
            + (!pool.Checking && pool.LastError.Length > 0 && ready.Count == 0 ? " · " + pool.LastError : "");
        rows = rows.Where(r => r.Mine).ToList();
        MineTable.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SharedNote.Visibility = rows.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        // The list is only redrawn when it changed, so it does not jump while someone reads it.
        var now = string.Join("|", rows.Select(r => r.Url + r.LatencyMs + Ago(r.LastOk) + r.Kind));
        if (now == _painted && Rows.Children.Count > 0)
            return;
        _painted = now;
        Rows.Children.Clear();
        foreach (var row in rows)
            Rows.Children.Add(Line(row));
    }

    Border Line(ProxyPool.Item r)
    {
        var grid = new Grid { Padding = new Thickness(10, 5, 10, 5), MinHeight = 36 };
        double[] widths = [2, 0.7, 1.9, 1, 0.8, 1.1];
        foreach (var w in widths)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        void Cell(int column, string text, Brush brush)
        {
            var t = new TextBlock { Text = text, Foreground = brush, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            Grid.SetColumn(t, column);
            grid.Children.Add(t);
        }
        var works = r.LastOk > DateTime.UtcNow - Ready;
        var name = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        name.Children.Add(new TextBlock { Text = r.Host + ":" + r.Port, Foreground = Res(works ? "TextBrush" : "MutedBrush"), VerticalAlignment = VerticalAlignment.Center });
        if (r.Mine)
            name.Children.Add(new TextBlock { Text = "yours", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Res("AccentBrush"), VerticalAlignment = VerticalAlignment.Center });
        grid.Children.Add(name);
        Cell(1, r.Protocol.ToUpperInvariant(), Res("SoftBrush"));
        var where = new Grid { ColumnSpacing = 8, Margin = new Thickness(0, 0, 8, 0) };
        where.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        where.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (Flag(r.Country) is { } flag)
            where.Children.Add(new Image { Source = flag, Width = 20, Height = 15, VerticalAlignment = VerticalAlignment.Center });
        var place = new TextBlock
        {
            Text = CountryName(r.Country) + (r.Isp.Length > 0 ? " · " + r.Isp : ""),
            Foreground = Res("SoftBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(place, 1);
        where.Children.Add(place);
        Grid.SetColumn(where, 2);
        grid.Children.Add(where);
        Cell(3, r.Kind.Length > 0 ? r.Kind : "—", r.Kind is "residential" or "mobile" ? Res("OkBrush") : Res("SoftBrush"));
        Cell(4, works ? (r.LatencyMs / 1000.0).ToString("0.0") + " s" : "—", Res("SoftBrush"));
        Cell(5, Ago(r.LastOk), Res(works ? "MutedBrush" : "AccentBrush"));
        if (r.Mine)
        {
            var remove = new Button
            {
                Content = new FontIcon { Glyph = "", FontSize = 12 },
                Style = (Style)Application.Current.Resources["QuietButton"],
                BorderThickness = new Thickness(0),
                Padding = new Thickness(6),
            };
            ToolTipService.SetToolTip(remove, "Remove this proxy");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(remove, "Remove " + r.Host);
            remove.Click += (_, _) =>
            {
                ProxyPool.Instance.Remove(r.Url);
                Paint();
            };
            Grid.SetColumn(remove, 6);
            grid.Children.Add(remove);
        }
        return new Border { BorderBrush = Res("LineBrush"), BorderThickness = new Thickness(0, 0, 0, 1), Child = grid };
    }

    void Add_Click(object sender, RoutedEventArgs e)
    {
        var open = AddPanel.Visibility == Visibility.Collapsed;
        AddPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        AddButton.Content = open ? "Close" : "Add your own";
        if (open)
            AddBox.Focus(FocusState.Programmatic);
    }

    async void AddFile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker();
            foreach (var type in new[] { ".txt", ".csv", ".list" })
                picker.FileTypeFilter.Add(type);
            if (App.Window != null)
                WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.Window));
            if (await picker.PickSingleFileAsync() is { } file)
                AddBox.Text = await File.ReadAllTextAsync(file.Path);
        }
        catch (Exception ex)
        {
            AddText.Text = "Could not read that file: " + ex.Message;
        }
    }

    async void AddGo_Click(object sender, RoutedEventArgs e)
    {
        var text = AddBox.Text.Replace('\r', '\n');
        if (_adding || text.Trim().Length == 0)
            return;
        _adding = true;
        AddGo.IsEnabled = false;
        AddText.Text = "Testing…";
        try
        {
            var queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            var (added, failed, unreadable) = await ProxyPool.Instance.Add(text, (done, all) => queue.TryEnqueue(() =>
            {
                if (_adding)
                    AddText.Text = "Tested " + done + " of " + all + "…";
            }), CancellationToken.None);
            _adding = false;
            AddText.Text = added + " added"
                + (failed.Count > 0 ? ", " + failed.Count + " did not work" : "")
                + (unreadable.Count > 0 ? ", " + unreadable.Count + " not recognised as a proxy" : "") + "."
                + (failed.Count + unreadable.Count > 0 ? " Those are still in the box." : "");
            AddBox.Text = string.Join("\n", failed.Concat(unreadable));
            Paint();
        }
        catch (Exception ex)
        {
            AddText.Text = ex.Message;
        }
        _adding = false;
        AddGo.IsEnabled = true;
    }
}
