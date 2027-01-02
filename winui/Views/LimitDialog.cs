using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

// Shown when the day's tokens are gone, and from the account menu: what happened, when they come back, and how to get more.
// Paying happens on the website. While this is open it asks the server now and then, and closes by itself once there is more.
public static class LimitDialog
{
    static bool _open;

    static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    public static string Amount(long n) => n >= 1_000_000 ? (n / 1_000_000.0).ToString("0.#") + " million" : n >= 1000 ? (n / 1000.0).ToString("0.#") + "k" : n.ToString();

    // The server's day starts at midnight UTC; people want to know what that is on their clock.
    static string WhenBack
    {
        get
        {
            var back = DateTime.SpecifyKind(DateTime.UtcNow.Date.AddDays(1), DateTimeKind.Utc).ToLocalTime();
            return (back.Date == DateTime.Now.Date ? "today at " : "tomorrow at ") + back.ToString("t");
        }
    }

    const long ExtraLow = 1_000_000;

    // What to say before the tokens are gone: at 80% and 95% of the day's, and when bought ones run low. Null = nothing new to say.
    // Nobody is bothered about the day's tokens while there are bought ones behind them.
    public static string? Warning(UiSettings settings)
    {
        if (Account.Extra >= ExtraLow && settings.ExtraWarned)
        {
            settings.ExtraWarned = false;
            settings.Save();
        }
        if (!Account.SignedIn || !Account.Limited)
            return null;
        if (Account.UsedShare >= 1)
        {
            if (Account.Extra is <= 0 or >= ExtraLow || settings.ExtraWarned)
                return null;
            settings.ExtraWarned = true;
            settings.Save();
            return "Your extra tokens are almost used up: " + Amount(Account.Extra) + " left. Your daily tokens come back " + WhenBack + ".";
        }
        var level = Account.UsedShare >= 0.95 ? 95 : Account.UsedShare >= 0.8 ? 80 : 0;
        if (level == 0 || Account.Extra > 0)
            return null;
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd") + "|";
        if (settings.UsageWarned.StartsWith(today, StringComparison.Ordinal) && int.TryParse(settings.UsageWarned[today.Length..], out var told) && told >= level)
            return null;
        settings.UsageWarned = today + level;
        settings.Save();
        return "You have used " + Account.UsedPercent + "% of today's " + (Account.Pro ? "" : "free ") + "tokens. They come back " + WhenBack + ".";
    }

    static void Browse(string url)
    {
        if (OneCopy.TestCopy)
            File.WriteAllText(Path.Combine(UiSettings.DirectoryPath, "opened-url.txt"), url);
        else
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
    }

    // True when there are more tokens now. Null when another one is open already.
    public static async Task<bool?> Show(XamlRoot root, bool ranOut)
    {
        if (_open)
            return null;
        _open = true;
        try
        {
            var body = new StackPanel { Spacing = 12, Width = 420 };
            if (ranOut)
                body.Children.Add(Controls.Motion.Make("empty", 96, loop: false));
            body.Children.Add(Text(ranOut
                ? "Your daily tokens come back " + WhenBack + ". To carry on now, get more tokens" + (Account.Pro ? "." : " or subscribe.") + " Models on your PC are always free."
                : "Extra tokens are used only after your daily ones run out. You have used " + Account.UsedPercent + "% today"
                    + (Account.Extra > 0 ? " and have " + Amount(Account.Extra) + " extra left." : "."), "SoftBrush"));

            var waiting = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Visibility = Visibility.Collapsed };
            waiting.Children.Add(Controls.Motion.Make("waiting", 44, loop: true, still: 0));
            waiting.Children.Add(Text("Finish in your browser, as " + Account.Email + ". This closes by itself.", "MutedBrush"));

            void Go(string url)
            {
                Browse(url);
                waiting.Visibility = Visibility.Visible;
            }
            if (!Account.Pro)
                body.Children.Add(Row("Subscribe", "Far more tokens every day, and all our models", "See plans", true, () => { Go(Account.PlansUrl); Account.AwaitPro(); }));
            foreach (var pack in Account.Packs)
                body.Children.Add(Row(Amount(pack.Tokens) + " tokens", "Once, lasts a year", "$" + (pack.Cents / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                    Account.Pro && pack == Account.Packs[0], () => Go(Account.TokensUrl)));
            body.Children.Add(waiting);

            var dialog = new ContentDialog
            {
                Title = !ranOut ? "Get more tokens" : Account.Pro ? "You've used today's tokens" : "You've used today's free tokens",
                Content = body,
                CloseButtonText = "Not now",
                XamlRoot = root,
            };
            long extra = Account.Extra, limit = Account.Limit;
            var more = false;
            using var stop = new CancellationTokenSource();
            async Task Watch()
            {
                try
                {
                    while (!stop.IsCancellationRequested)
                    {
                        await Task.Delay(5000, stop.Token);
                        await Account.Refresh(stop.Token);
                        if (Account.Extra > extra || Account.Limit > limit || (limit > 0 && Account.SignedIn && !Account.Limited))
                        {
                            more = true;
                            dialog.Hide();
                            return;
                        }
                    }
                }
                catch (OperationCanceledException) { }
            }
            var watch = Watch();
            await dialog.ShowAsync();
            stop.Cancel();
            await watch;
            return more;
        }
        finally { _open = false; }
    }

    // What Pro gives, and one button to get it. It waits here while they pay in the browser and closes by itself once the plan is there.
    public static async Task ShowPro(XamlRoot root)
    {
        if (_open)
            return;
        _open = true;
        var got = () => { };
        try
        {
            var body = new StackPanel { Spacing = 12, Width = 420 };
            foreach (var line in new[] { "Uncensored cloud models, no strong computer needed", "Everything in Pro on nofiltergpt.com", "Daily fair-use limit, cancel anytime" })
            {
                var row = new Grid { ColumnSpacing = 10 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.Children.Add(new FontIcon { Glyph = "\uE73E", FontSize = 14, Foreground = Res("AccentBrush"), VerticalAlignment = VerticalAlignment.Center });
                var words = Text(line, "TextBrush");
                Grid.SetColumn(words, 1);
                row.Children.Add(words);
                body.Children.Add(row);
            }
            var waiting = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Visibility = Visibility.Collapsed };
            waiting.Children.Add(Controls.Motion.Make("waiting", 44, loop: true, still: 0));
            waiting.Children.Add(new TextBlock { Text = "Finish in your browser, as " + Account.Email + ". Pro turns on here by itself, no restart needed.", TextWrapping = TextWrapping.Wrap,
                Foreground = Res("MutedBrush"), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 360 });
            body.Children.Add(waiting);
            var dialog = new ContentDialog { Title = "Get NoFilterGPT Pro", Content = body, PrimaryButtonText = "Get Pro", CloseButtonText = "Not now", DefaultButton = ContentDialogButton.Primary, XamlRoot = root };
            dialog.PrimaryButtonClick += (_, e) =>
            {
                e.Cancel = true;        // stays open while they pay
                Browse(Account.PlansUrl);
                Account.AwaitPro();
                waiting.Visibility = Visibility.Visible;
                dialog.PrimaryButtonText = "Open it again";
                dialog.CloseButtonText = "Close";
            };
            var ui = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            got = () => ui.TryEnqueue(() => dialog.Hide());      // the news comes on another thread
            Account.GotPro += got;
            await dialog.ShowAsync();
        }
        finally
        {
            Account.GotPro -= got;
            _open = false;
        }
    }

    static TextBlock Text(string text, string brush) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Res(brush), VerticalAlignment = VerticalAlignment.Center };

    static Border Row(string title, string about, string button, bool first, Action click)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(new TextBlock { Text = title, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        words.Children.Add(new TextBlock { Text = about, FontSize = 12.5, Foreground = Res("MutedBrush"), TextWrapping = TextWrapping.Wrap });
        var go = new Button { Content = button, MinWidth = 96, VerticalAlignment = VerticalAlignment.Center, Style = (Style)Application.Current.Resources[first ? "PrimaryButton" : "QuietButton"] };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(go, title + ", " + button);
        go.Click += (_, _) => click();
        Grid.SetColumn(go, 1);
        grid.Children.Add(words);
        grid.Children.Add(go);
        return new Border { Child = grid, Background = Res("FieldBrush"), BorderBrush = Res("LineBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 12, 10) };
    }
}
