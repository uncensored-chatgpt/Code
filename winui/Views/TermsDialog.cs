using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

// The terms of use (owner, 2027-01-01): everyone agrees to them once, before anything in the app starts or goes online.
public static class TermsDialog
{
    // The date on nofiltercode.com/terms. Only an important change gets a new one here too: then the app asks everybody again.
    const string Current = "2027-01-01";
    const string Page = "https://nofiltercode.com/terms/";

    static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    // False = they chose to close the app.
    public static async Task<bool> Agreed(FrameworkElement root, UiSettings settings)
    {
        if (settings.TermsAgreed.StartsWith(Current, StringComparison.Ordinal))
            return true;
        if (!root.IsLoaded)
        {
            var loaded = new TaskCompletionSource();
            root.Loaded += (_, _) => loaded.TrySetResult();
            await loaded.Task;
        }

        var body = new StackPanel { Spacing = 12, Width = 440 };
        body.Children.Add(Text("NoFilterGPT Code is an AI agent. It can run commands, and change or delete files on this computer."));
        foreach (var line in new[]
        {
            "You\u2019re responsible for what you do with it, and for what it makes.",
            "Don\u2019t use it to break the law, hurt people, attack computers, steal data or fake real people. Never for anything sexual about someone under 18.",
            "AI makes mistakes. Check its work and keep backups.",
            "You use it at your own risk. As far as the law allows, we\u2019re not liable for how you use it, or for any loss or damage.",
        })
        {
            var row = new Grid { ColumnSpacing = 10 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(new TextBlock { Text = "\u2022", Foreground = Res("AccentBrush") });
            var words = Text(line);
            Grid.SetColumn(words, 1);
            row.Children.Add(words);
            body.Children.Add(row);
        }
        var full = new HyperlinkButton { Content = "Read the full terms of use", Padding = new Thickness(0) };
        full.Click += (_, _) => Browse(Page);
        body.Children.Add(full);
        var sure = new CheckBox { Content = new TextBlock { Text = "I\u2019m 18 or older, and I agree to the terms of use", TextWrapping = TextWrapping.Wrap } };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(sure, "I\u2019m 18 or older, and I agree to the terms of use");
        body.Children.Add(sure);

        var dialog = new ContentDialog
        {
            Title = "Please read this first", Content = body, PrimaryButtonText = "Agree and continue", SecondaryButtonText = "Close the app",
            DefaultButton = ContentDialogButton.Primary, IsPrimaryButtonEnabled = false, XamlRoot = root.XamlRoot,
        };
        sure.Checked += (_, _) => dialog.IsPrimaryButtonEnabled = true;
        sure.Unchecked += (_, _) => dialog.IsPrimaryButtonEnabled = false;
        // Esc is no answer: it stays until they pick one of the two.
        dialog.Closing += (_, e) => e.Cancel = e.Result == ContentDialogResult.None;
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || sure.IsChecked != true)
            return false;
        settings.TermsAgreed = Current + ", agreed " + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm") + " UTC";
        try { settings.Save(); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }      // it asks again next time
        return true;
    }

    static void Browse(string url)
    {
        if (OneCopy.TestCopy)
            System.IO.File.WriteAllText(System.IO.Path.Combine(UiSettings.DirectoryPath, "opened-url.txt"), url);
        else
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
    }

    static TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Res("SoftBrush") };
}
