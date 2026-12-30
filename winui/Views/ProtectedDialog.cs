using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

// "Protected files": what the agent never opens or changes (Services/Protected). The usual secret files always are;
// the project can add its own, kept in .nofiltergpt-protected in the project folder.
public static class ProtectedDialog
{
    static Brush Res(string key) => (Brush)Application.Current.Resources[key];
    static Style Look(string key) => (Style)Application.Current.Resources[key];

    public static async Task Show(XamlRoot over, string workspace)
    {
        var rows = new StackPanel { Spacing = 8 };
        var boxes = new List<TextBox>();
        var made = 0;
        void Add(string rule, bool focus)
        {
            made++;
            var box = new TextBox { Text = rule, PlaceholderText = "config.php, *.secret or private/", MaxLength = 200, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(box, "Protected " + made);
            var bin = Hand.On(new Button
            {
                Content = new FontIcon { Glyph = "\uE74D", FontSize = 14 }, Style = Look("GhostButton"), VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(8),
            });
            AutomationProperties.SetName(bin, "Remove protected " + made);
            ToolTipService.SetToolTip(bin, "Remove");
            var row = new Grid { ColumnSpacing = 6 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(box);
            Grid.SetColumn(bin, 1);
            row.Children.Add(bin);
            boxes.Add(box);
            rows.Children.Add(row);
            bin.Click += (_, _) => { boxes.Remove(box); rows.Children.Remove(row); };
            if (focus)
                box.Loaded += (_, _) => box.Focus(FocusState.Programmatic);
        }
        foreach (var rule in Protected.Own(workspace))
            Add(rule, false);

        var add = Hand.On(new Button { Style = Look("QuietButton"), HorizontalAlignment = HorizontalAlignment.Left });
        var addFace = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        addFace.Children.Add(new FontIcon { Glyph = "\uE710", FontSize = 12 });
        addFace.Children.Add(new TextBlock { Text = "Add a file or pattern" });
        add.Content = addFace;
        AutomationProperties.SetName(add, "Add a file or pattern");
        add.Click += (_, _) => Add("", true);

        var always = new Border
        {
            Background = Res("FieldBrush"), BorderBrush = Res("LineBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10, 12, 10),
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new TextBlock { Text = "Always protected", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = Res("TextBrush") },
                    new TextBlock
                    {
                        Text = string.Join("   ", Protected.Always.Where(r => r != Protected.ListFile)), TextWrapping = TextWrapping.Wrap, FontSize = 12,
                        FontFamily = (FontFamily)Application.Current.Resources["MonoFont"], Foreground = Res("MutedBrush"),
                    },
                },
            },
        };
        var problem = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Res("ErrorBrush"), Visibility = Visibility.Collapsed };
        var body = new StackPanel
        {
            Spacing = 12, Width = 480,
            Children =
            {
                new TextBlock
                {
                    Text = "The agent never opens, changes or searches these files. If a command it wants to run names one, it asks you first. "
                        + "Programs it runs can still use them, so your app keeps working.",
                    TextWrapping = TextWrapping.Wrap, Foreground = Res("SoftBrush"),
                },
                always,
                new TextBlock { Text = "Also protected in this project", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = Res("TextBrush") },
                new ScrollViewer { Content = rows, MaxHeight = 240, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 12, 0) },
                add,
                new TextBlock { Text = "A file name, a pattern with * (like *.secret), or a folder ending in / (like private/).", FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Res("MutedBrush") },
                problem,
            },
        };
        var dialog = new ContentDialog
        {
            Title = "Protected files", Content = body, PrimaryButtonText = "Save", CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = over,
        };
        dialog.PrimaryButtonClick += (_, args) =>
        {
            try { Protected.SaveOwn(workspace, boxes.Select(b => b.Text)); }
            catch (Exception ex)
            {
                args.Cancel = true;
                problem.Text = "Couldn't save: " + ex.Message;
                problem.Visibility = Visibility.Visible;
            }
        };
        try { await dialog.ShowAsync(); }
        catch (Exception) { }       // another window of the app is open already
    }
}
