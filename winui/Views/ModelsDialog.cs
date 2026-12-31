using System.Globalization;
using System.IO;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Services;
using Windows.UI;

namespace NoFilterGPT.Code.Views;

// "Get models": find a model on Hugging Face that this PC can run, download it, use it for free.
public static class ModelsDialog
{
    static readonly Color Green = Color.FromArgb(255, 74, 222, 128);
    static readonly Color Amber = Color.FromArgb(255, 251, 191, 36);
    static readonly Color Blue = Color.FromArgb(255, 96, 165, 250);
    static readonly Color Purple = Color.FromArgb(255, 192, 132, 252);
    static readonly Color Gray = Color.FromArgb(255, 156, 163, 175);
    static readonly Color Pink = Color.FromArgb(255, 255, 110, 140);
    static readonly Color Red = Color.FromArgb(255, 248, 113, 113);

    static Brush Res(string key) => (Brush)Application.Current.Resources[key];
    static Style ButtonStyle(string key) => (Style)Application.Current.Resources[key];

    // The same badges for the main model list.
    public static List<Border> BadgesFor(Models.ModelChoice c, bool brief = false)
    {
        var made = new List<Border> { c.Provider == "ollama" ? Badge("On your PC", Green) : c.Paid ? Badge("Alternative Cloud", Amber) : c.Ours ? Badge("NoFilterGPT cloud", Pink) : c.Near ? Badge("Your own server", Green) : Badge("Cloud", Pink) };
        if (c.FileSize > 0)
            made.Add(Hardware.Rate(c.FileSize) switch { Fit.Fast => Badge("Fast", Green), Fit.Slow => Badge("Slow", Amber), _ => Badge("Too big", Red) });
        if (c.Size.Length > 0)
            made.Add(Badge(c.Size, Gray));
        if (c.Locked.Length > 0)
            made.Insert(0, Badge(c.Locked == "offline" ? "Needs internet" : c.Locked == "off" ? "Not available now" : c.Locked == "subscribe" ? "\U0001F512 Pro" : "\U0001F512 Sign in", Amber));
        if (!brief && c.Sees is { } sees)
            made.Add(sees ? Badge("Sees images", Blue) : Badge("Text only", Gray));
        if (!brief && c.Tools is { } tools)
            made.Add(tools ? Badge("Coding tools", Purple) : Badge("No coding tools", Gray));
        return made;
    }

    // "hf.co/owner/Some-Model-GGUF:Q4_K_M" reads better as "Some-Model Q4_K_M".
    static string LocalLabel(string name)
    {
        if (!name.StartsWith("hf.co/", StringComparison.OrdinalIgnoreCase))
            return name;
        var rest = name[(name.LastIndexOf('/') + 1)..];
        return rest.Replace("-GGUF:", " ", StringComparison.OrdinalIgnoreCase).Replace(":", " ");
    }

    // The models on this PC, with what each one can do.
    public static async Task<List<Models.ModelChoice>> LocalModels() =>
        (await LocalEngine.List()).Select(m => new Models.ModelChoice
        {
            Label = LocalLabel(m.Id),
            Provider = "ollama",    // the name saved chats and settings have always used for "a model on this PC"
            Model = m.Id,
            ContextLength = LocalEngine.ContextFor(m),
            Vision = m.Vision,
            Sees = m.Vision,
            Tools = m.Info.Tools,
            Size = (m.Info.WeightsText + " · " + HuggingFace.Gb(m.Size)).Trim(' ', '·'),
            FileSize = m.Size,
        }).ToList();

    public static string Deleted(string name, ModelTrash.Plan plan) => !plan.BinFits ? name + " was deleted."
        : name + " is in the Recycle Bin. Empty the bin to free " + HuggingFace.Gb(plan.Bytes) + ".";

    // Asks, then deletes. True when it is gone.
    public static async Task<bool> Delete(XamlRoot root, Models.ModelChoice choice, Action<string> tell, bool asked = false)
    {
        var (model, plan) = await LocalEngine.PlanDelete(choice.Model);
        var about = plan.BinFits
            ? "It moves to the Recycle Bin, so you can still restore it there. Its " + HuggingFace.Gb(plan.Bytes) + " are free again once you empty the bin."
            : "It is too big for the Recycle Bin (" + HuggingFace.Gb(plan.Bytes) + "), so it would be deleted for good. You would have to download it again.";
        var dialog = new ContentDialog
        {
            Title = "Delete " + choice.Label + "?",
            Content = new TextBlock { Text = about + (model.FromOllama ? " It also disappears from Ollama." : "") + " Your chats stay.", TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = plan.BinFits ? "Move to Recycle Bin" : "Delete for good",
            CloseButtonText = "Cancel",
            DefaultButton = plan.BinFits ? ContentDialogButton.Primary : ContentDialogButton.Close,
            XamlRoot = root,
        };
        if (!asked && await dialog.ShowAsync() != ContentDialogResult.Primary)
            return false;
        await LocalEngine.Delete(model, plan, !plan.BinFits, WinRT.Interop.WindowNative.GetWindowHandle(App.Window));
        tell(Deleted(choice.Label, plan));
        return true;
    }

    // The model's name, then its badges: speed here, size, images, coding tools.
    public static UIElement ModelRowContent(Models.ModelChoice choice, bool brief = false)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        row.Children.Add(new TextBlock { Text = choice.Label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        foreach (var badge in BadgesFor(choice, brief))
            row.Children.Add(badge);
        if (!brief && choice.Note.Length > 0)
            return new StackPanel
            {
                Spacing = 2, Margin = new Thickness(0, 7, 0, 7), VerticalAlignment = VerticalAlignment.Center,
                Children = { row, new TextBlock { Text = choice.Note, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["MutedBrush"] } },
            };
        return row;
    }

    // The line above a group of models: whose they are and how they are paid. Only the icon and the terms are in colour.
    public static Border Heading(Models.ModelChoice group)
    {
        var (c, icon) = group.Look switch
        {
            "ours" => (Color.FromArgb(255, 255, 56, 96), "ours"),
            "paid" => (Amber, "paid"),
            "pc" => (Green, "pc"),
            _ => (Color.FromArgb(255, 96, 165, 250), "own"),
        };
        var row = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto }, new() { Width = new GridLength(1, GridUnitType.Star) } } };
        row.Children.Add(OwnIcons.Make(icon, 20));
        row.Children.Add(new TextBlock { Text = group.Label, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Res("TextBrush"), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Text = group.Terms, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(c), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 1, 0, 0), TextWrapping = TextWrapping.Wrap });
        for (var i = 0; i < row.Children.Count; i++)
            Grid.SetColumn((FrameworkElement)row.Children[i], i);
        // The same room as when it had a coloured band and a bar on the left (3 wide), so nothing moves.
        return new Border { Padding = new Thickness(15, 9, 12, 10), Child = row };
    }

    static Border Badge(string text, Color c) => new()
    {
        Background = new SolidColorBrush(Color.FromArgb(38, c.R, c.G, c.B)),
        BorderBrush = new SolidColorBrush(Color.FromArgb(110, c.R, c.G, c.B)),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(9),
        Padding = new Thickness(8, 1, 8, 2),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(c) },
    };

    static Border FitBadge(Fit fit) => fit switch
    {
        Fit.Fast => Badge("Fast", Green),
        Fit.Slow => Badge("Slow", Amber),
        _ => Badge("Too big", Red),
    };

    static Border Card(UIElement child) => new()
    {
        Background = new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)),
        BorderBrush = Res("LineBrush"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(14, 12, 14, 12),
        Child = child,
    };

    // Returns the id of the last model downloaded, or null.
    public static async Task<string?> Show(XamlRoot root)
    {
        string? downloaded = null;
        CancellationTokenSource? pull = null;
        var found = new List<HfModel>();
        var files = new List<HfFile>();
        var repo = "";
        HfFile? projector = null;

        // ----- this PC
        var pc = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        pc.Children.Add(new TextBlock { Text = "This PC", Foreground = Res("MutedBrush"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
        pc.Children.Add(Badge(HuggingFace.Gb(Hardware.Ram) + " memory", Gray));
        pc.Children.Add(Badge(Hardware.Vram > 0 ? ShortGpu(Hardware.GpuName) + " · " + HuggingFace.Gb(Hardware.Vram) : "No graphics card", Gray));
        var disk = FreeDisk();
        if (disk > 0)
            pc.Children.Add(Badge(HuggingFace.Gb(disk) + " free disk", Gray));
        var limits = new TextBlock
        {
            Text = Hardware.FastUpTo > 0
                ? "Fast up to about " + HuggingFace.Gb(Hardware.FastUpTo) + " · works, slower, up to about " + HuggingFace.Gb(Hardware.SlowUpTo)
                : "Works up to about " + HuggingFace.Gb(Hardware.SlowUpTo) + " (no graphics card, so not fast)",
            Foreground = Res("MutedBrush"),
            FontSize = 12.5,
        };

        // ----- search and filters
        var search = new TextBox { PlaceholderText = "Search Hugging Face: qwen coder, llama, gemma, abliterated…" };
        var searchButton = new Button { Content = "Search", Style = ButtonStyle("PrimaryButton") };
        var searchRow = new Grid { ColumnSpacing = 8 };
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        searchRow.Children.Add(search);
        Grid.SetColumn(searchButton, 1);
        searchRow.Children.Add(searchButton);

        var list = HfList.Best;
        var picks = new List<HfPick>();
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var bestTab = new Button { Content = "Best for this PC", Style = ButtonStyle("PrimaryButton") };
        var popularTab = new Button { Content = "Popular", Style = ButtonStyle("QuietButton") };
        var uncensoredTab = new Button { Content = "Uncensored", Style = ButtonStyle("QuietButton") };
        var codingTab = new Button { Content = "Coding", Style = ButtonStyle("QuietButton") };
        ToolTipService.SetToolTip(uncensoredTab, "Abliterated, uncensored and heretic models: the newest popular ones");
        tabs.Children.Add(bestTab);
        tabs.Children.Add(popularTab);
        tabs.Children.Add(uncensoredTab);
        tabs.Children.Add(codingTab);

        CheckBox Filter(string text) => new() { Content = text, Foreground = Res("SoftBrush"), MinWidth = 0, FontSize = 13 };
        var fastOnly = Filter("Fast only");
        var visionOnly = Filter("Sees images");
        var toolsOnly = Filter("Has coding tools");
        var showAll = Filter("Show ones that won't work");
        var filters = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18 };
        filters.Children.Add(fastOnly);
        filters.Children.Add(visionOnly);
        filters.Children.Add(toolsOnly);
        filters.Children.Add(showAll);

        var count = new TextBlock { Foreground = Res("MutedBrush"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
        var results = new ListView { Height = 210, SelectionMode = ListViewSelectionMode.Single };

        var legend = new TextBlock { Foreground = Res("SoftBrush"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap,
            Text = "The score says how well a model fits this PC. 10 = fast, as big as fits, coding tools, new, well liked." };

        // ----- the chosen model
        var chosenName = new TextBlock { FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var versions = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = "Size" };
        var download = new Button { Content = "Download", Style = ButtonStyle("PrimaryButton"), IsEnabled = false };
        var stop = new Button { Content = "Stop", Style = ButtonStyle("QuietButton"), Visibility = Visibility.Collapsed };
        var pickRow = new Grid { ColumnSpacing = 8 };
        pickRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pickRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pickRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pickRow.Children.Add(versions);
        Grid.SetColumn(download, 1);
        pickRow.Children.Add(download);
        Grid.SetColumn(stop, 2);
        pickRow.Children.Add(stop);
        var bar = new ProgressBar { Minimum = 0, Maximum = 100, Visibility = Visibility.Collapsed };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Res("SoftBrush"), FontSize = 12.5 };
        var chosen = new StackPanel { Spacing = 8 };
        var why = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = Res("SoftBrush") };
        chosen.Children.Add(chosenName);
        chosen.Children.Add(why);
        chosen.Children.Add(pickRow);
        chosen.Children.Add(bar);
        chosen.Children.Add(status);
        var chosenCard = Card(chosen);
        chosenCard.Visibility = Visibility.Collapsed;
        var message = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Res("SoftBrush"), FontSize = 12.5 };

        // ----- already here
        var installed = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = "Models already on this PC" };
        var remove = new Button { Content = "Remove", Style = ButtonStyle("QuietButton"), IsEnabled = false };
        var use = new Button { Content = "Use this model", Style = ButtonStyle("PrimaryButton"), IsEnabled = false };
        var installedRow = new Grid { ColumnSpacing = 8 };
        installedRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        installedRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        installedRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        installedRow.Children.Add(installed);
        Grid.SetColumn(use, 1);
        installedRow.Children.Add(use);
        Grid.SetColumn(remove, 2);
        installedRow.Children.Add(remove);

        var panel = new StackPanel { Spacing = 10, Width = Math.Clamp(root.Size.Width - 110, 380, 700) };      // narrower in a small window, so nothing is cut off
        panel.Children.Add(pc);
        panel.Children.Add(limits);
        panel.Children.Add(new TextBlock { Text = "Already on this PC: pick one and press Use", Foreground = Res("SoftBrush"), FontWeight = FontWeights.SemiBold });
        panel.Children.Add(installedRow);
        panel.Children.Add(new TextBlock { Text = "Download another", Foreground = Res("SoftBrush"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 0) });
        panel.Children.Add(tabs);
        panel.Children.Add(searchRow);
        panel.Children.Add(filters);
        panel.Children.Add(legend);
        panel.Children.Add(count);
        count.RegisterPropertyChangedCallback(TextBlock.TextProperty, (_, _) => count.Visibility = count.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed);
        panel.Children.Add(results);
        panel.Children.Add(chosenCard);
        panel.Children.Add(message);

        void PaintDownload()
        {
            download.IsEnabled = pull == null && versions.SelectedIndex >= 0 && versions.SelectedIndex < files.Count
                && (disk <= 0 || files[versions.SelectedIndex].Size <= disk);
        }

        UIElement Row(HfModel m, HfPick? pick = null)
        {
            var slash = m.Id.IndexOf('/');
            var title = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
            title.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = slash > 0 ? m.Id[(slash + 1)..] : m.Id, FontWeight = FontWeights.SemiBold });
            if (slash > 0)
                title.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "   by " + m.Id[..slash], Foreground = Res("MutedBrush"), FontSize = 12 });
            if (m.IsNew)
                title.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "   New", Foreground = new SolidColorBrush(Pink), FontSize = 12, FontWeight = FontWeights.SemiBold });
            var badges = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            foreach (var b in Badges(m, pick?.File))
                badges.Children.Add(b);
            var left = new StackPanel { Spacing = 5 };
            left.Children.Add(title);
            left.Children.Add(badges);
            var downloads = new TextBlock { Text = "↓ " + Count(m.Downloads) + (m.Created > DateTime.MinValue ? "\n" + Age(m.Created) : ""), TextAlignment = TextAlignment.Right, Foreground = Res("MutedBrush"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            var grid = new Grid { ColumnSpacing = 14, Padding = new Thickness(0, 7, 0, 7) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(RatingBox(Rated(m, pick)));
            Grid.SetColumn(left, 1);
            grid.Children.Add(left);
            Grid.SetColumn(downloads, 2);
            grid.Children.Add(downloads);
            return grid;
        }

        double? Rated(HfModel m, HfPick? pick) => pick?.Rating ?? HuggingFace.Rating(m);
        string Said(double? rating) => rating is { } r ? "Fits this PC: " + r.ToString("0.0", CultureInfo.InvariantCulture) + " out of 10" : "Will not work on this PC";

        // The rating for this PC, the first thing seen in every row.
        Border RatingBox(double? rating)
        {
            var color = rating switch { null => Gray, >= 8 => Green, >= 6 => Amber, _ => Gray };
            var text = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(color) };
            text.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = rating is { } r ? r.ToString("0.0", CultureInfo.InvariantCulture) : "–", FontSize = 19, FontWeight = FontWeights.Bold });
            if (rating != null)
                text.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "/10", FontSize = 11 });
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { text,
                new TextBlock { Text = rating == null ? "won't work" : "fits this PC", FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Res("SoftBrush"), Margin = new Thickness(0, -2, 0, 0) } } };
            var box = new Border { Child = stack, Width = 78, Height = 50, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1.5), VerticalAlignment = VerticalAlignment.Center,
                BorderBrush = new SolidColorBrush(color), Background = new SolidColorBrush(Windows.UI.Color.FromArgb(30, color.R, color.G, color.B)) };
            ToolTipService.SetToolTip(box, Said(rating) + (rating == null ? "" : ".\nCounts how fast it runs here, how big it is, coding tools, how many people like it and how new it is. It is not a test of its answers. Click the model to see why."));
            return box;
        }

        List<Border> Badges(HfModel m, HfFile? file = null)
        {
            var made = new List<Border>();
            if (m.Params <= 0)
                made.Add(Badge("Size unknown", Red));
            else if (m.Opens)
                made.Add(FitBadge(file != null ? Hardware.Rate(file.Size) : m.Fit));
            if (!m.Chat)
                made.Add(Badge("Not a chat model", Red));
            if (!m.Opens)
                made.Add(Badge("Too new for this app", Red));
            if (!m.Downloadable)
                made.Add(Badge("Cannot be downloaded here", Red));
            if (m.Uncensored)
                made.Add(Badge("Uncensored", Pink));
            made.Add(m.Vision ? Badge("Sees images", Blue) : Badge("Text only", Gray));
            made.Add(m.Tools ? Badge("Coding tools", Purple) : m.ToolsKnown ? Badge("No coding tools", Gray) : Badge("Coding tools: not stated", Gray));
            if (m.Params > 0)
                made.Add(Badge(m.ParamsText + (file != null ? " · " + HuggingFace.Gb(file.Size) : " · ~" + HuggingFace.Gb(m.UsualSize)), Gray));
            if (m.Context > 0)
                made.Add(Badge(Count(m.Context) + " context", Gray));
            return made;
        }

        void PaintPicks()
        {
            results.Items.Clear();
            foreach (var p in picks)
            {
                var item = new ListViewItem { Content = Row(p.Model, p), Tag = p, HorizontalContentAlignment = HorizontalAlignment.Stretch };
                AutomationProperties.SetName(item, Said(p.Rating) + ": " + p.Model.Id + " | " + string.Join(", ", Badges(p.Model, p.File).Select(b => ((TextBlock)b.Child).Text)));
                results.Items.Add(item);
            }
            count.Text = "";
            if (picks.Count > 0)
                results.SelectedIndex = 0;      // ready to download
        }

        void PaintResults()
        {
            if (list == HfList.Best)
            {
                PaintPicks();
                return;
            }
            results.Items.Clear();
            var shown = 0;
            var hidden = 0;
            // What runs fast here comes first; within that, the most downloaded.
            foreach (var m in found.OrderBy(m => m.Works ? (int)m.Fit : 9).ThenByDescending(m => list == HfList.Popular ? m.Downloads : m.Trend))
            {
                if (!m.Works && showAll.IsChecked != true) { hidden++; continue; }
                if (fastOnly.IsChecked == true && m.Fit != Fit.Fast) continue;
                if (visionOnly.IsChecked == true && !m.Vision) continue;
                if (toolsOnly.IsChecked == true && !m.Tools) continue;
                var item = new ListViewItem { Content = Row(m), Tag = m, HorizontalContentAlignment = HorizontalAlignment.Stretch };
                AutomationProperties.SetName(item, m.Id + " | " + Said(Rated(m, null)) + ", " + string.Join(", ", Badges(m).Select(b => ((TextBlock)b.Child).Text)));
                results.Items.Add(item);
                shown++;
            }
            count.Text = found.Count == 0
                ? ""
                : shown + (shown == 1 ? " model" : " models") + (list == HfList.Popular ? ", fastest on this PC first, then most downloaded" : ", fastest on this PC first, then what is trending now")
                    + (hidden > 0 ? " · " + hidden + " hidden that would not work here" : "");
        }

        var searchTurn = 0;
        async Task RunSearch()
        {
            var turn = ++searchTurn;
            searchButton.IsEnabled = false;
            // Above the list, where it is seen in a small window too.
            count.Text = list == HfList.Best ? "Looking for the best ones for this PC…" : "Searching…";
            message.Text = "";
            results.Items.Clear();
            chosenCard.Visibility = Visibility.Collapsed;
            try
            {
                if (list == HfList.Best)
                {
                    var best = await HuggingFace.Best();
                    if (turn != searchTurn)
                        return;
                    picks = best;
                    message.Text = picks.Count == 0 ? "None of the best-liked models runs well on this PC. \"Popular\" shows all that work." : "";
                    PaintResults();
                }
                else
                {
                    var got = await HuggingFace.Search(search.Text, list);
                    if (turn != searchTurn)
                        return;
                    found = got;
                    PaintResults();
                    message.Text = found.Count == 0 ? "Nothing found. Try fewer or other words." : "";
                }
            }
            catch (Exception ex)
            {
                if (turn != searchTurn)
                    return;
                count.Text = ex is TaskCanceledException ? "Hugging Face took too long to answer. Try again in a moment." : "Could not search Hugging Face: " + ex.Message;
            }
            searchButton.IsEnabled = true;
        }

        async Task Choose(HfList which)
        {
            list = which;
            filters.Visibility = which == HfList.Best ? Visibility.Collapsed : Visibility.Visible;
            results.Height = which == HfList.Best ? 290 : 210;
            bestTab.Style = ButtonStyle(which == HfList.Best ? "PrimaryButton" : "QuietButton");
            popularTab.Style = ButtonStyle(which == HfList.Popular ? "PrimaryButton" : "QuietButton");
            uncensoredTab.Style = ButtonStyle(which == HfList.Uncensored ? "PrimaryButton" : "QuietButton");
            codingTab.Style = ButtonStyle(which == HfList.Coding ? "PrimaryButton" : "QuietButton");
            await RunSearch();
        }
        bestTab.Click += async (_, _) => await Choose(HfList.Best);
        popularTab.Click += async (_, _) => await Choose(HfList.Popular);
        uncensoredTab.Click += async (_, _) => await Choose(HfList.Uncensored);
        codingTab.Click += async (_, _) => await Choose(HfList.Coding);

        // Words to search for are looked up among all models, not among the few picks.
        Task Find() => list == HfList.Best ? Choose(HfList.Popular) : RunSearch();
        searchButton.Click += async (_, _) => await Find();
        search.KeyDown += async (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                e.Handled = true;
                await Find();
            }
        };
        foreach (var box in new[] { fastOnly, visionOnly, toolsOnly, showAll })
        {
            box.Checked += (_, _) => PaintResults();
            box.Unchecked += (_, _) => PaintResults();
        }

        results.SelectionChanged += async (_, _) =>
        {
            var pick = (results.SelectedItem as ListViewItem)?.Tag as HfPick;
            if ((pick?.Model ?? (results.SelectedItem as ListViewItem)?.Tag as HfModel) is not { } model)
                return;
            repo = model.Id;
            versions.Items.Clear();
            files.Clear();
            chosenName.Text = model.Id;
            why.Inlines.Clear();
            if (Rated(model, pick) is { } rating)
            {
                why.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "Why " + rating.ToString("0.0", CultureInfo.InvariantCulture) + ":", FontWeight = FontWeights.SemiBold });
                foreach (var (good, text) in HuggingFace.Reasons(model, pick?.File))
                {
                    why.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = good ? "   ✓ " : "   – ", FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(good ? Green : Amber) });
                    why.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = text });
                }
            }
            why.Visibility = why.Inlines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            chosenCard.Visibility = Visibility.Visible;
            bar.Visibility = Visibility.Collapsed;
            status.Text = "Reading the sizes…";
            PaintDownload();
            try
            {
                var got = await HuggingFace.Files(model.Id);
                if (repo != model.Id)
                    return;   // another model was clicked meanwhile
                // Sizes that are too big for this PC are left out, unless that is all there is.
                var usable = got.Files.Where(f => Hardware.Rate(f.Size) != Fit.TooBig).ToList();
                projector = got.Projector;
                files.AddRange(usable.Count > 0 || showAll.IsChecked != true ? usable : got.Files);
                var usual = files.FindIndex(f => f.Tag == "Q4_K_M");
                if (usual < 0 || Hardware.Rate(files[usual].Size) != Fit.Fast)
                {
                    // Prefer the best size that is still fast; else the usual one; else the smallest.
                    var bestFast = files.FindLastIndex(f => Hardware.Rate(f.Size) == Fit.Fast && f.Tag.StartsWith("Q4", StringComparison.Ordinal));
                    if (bestFast >= 0) usual = bestFast;
                }
                if (pick != null && files.FindIndex(f => f.Path == pick.File.Path) is >= 0 and var picked)
                    usual = picked;
                for (var i = 0; i < files.Count; i++)
                    versions.Items.Add(files[i].Tag + "   ·   " + HuggingFace.Gb(files[i].Size) + "   ·   " + Hardware.Word(Hardware.Rate(files[i].Size))
                        + (i == usual ? "   ·   recommended" : ""));
                if (files.Count == 0)
                    status.Text = "No size of this model fits this PC. Pick a smaller model.";
                else
                {
                    versions.SelectedIndex = usual >= 0 ? usual : 0;
                    status.Text = "Smaller sizes are faster; bigger ones answer better.";
                }
            }
            catch (Exception ex)
            {
                status.Text = "Could not read that model: " + ex.Message;
            }
            PaintDownload();
        };
        versions.SelectionChanged += (_, _) =>
        {
            PaintDownload();
            if (versions.SelectedIndex >= 0 && versions.SelectedIndex < files.Count && pull == null)
            {
                var f = files[versions.SelectedIndex];
                status.Text = disk > 0 && f.Size > disk
                    ? "Not enough free disk space for this size (" + HuggingFace.Gb(disk) + " free)."
                    : Hardware.Rate(f.Size) switch
                    {
                        Fit.Fast => "Fits in the graphics card, so it answers quickly.",
                        Fit.Slow => "Bigger than the graphics card holds, so it answers slowly. A smaller size will be faster.",
                        _ => "Too big for this PC.",
                    };
            }
        };

        download.Click += async (_, _) =>
        {
            if (versions.SelectedIndex < 0 || versions.SelectedIndex >= files.Count || pull != null)
                return;
            var file = files[versions.SelectedIndex];
            var from = repo;
            var image = projector;
            var name = LocalEngine.IdFor(from, file);
            pull = new CancellationTokenSource();
            PaintDownload();
            stop.Visibility = Visibility.Visible;
            bar.Visibility = Visibility.Visible;
            bar.IsIndeterminate = true;
            status.Text = "Starting the download…";
            var queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            var last = Environment.TickCount64;
            try
            {
                var token = pull.Token;
                await Task.Run(() => LocalEngine.Download(from, file, image, (done, total) =>
                {
                    // Progress comes many times a second; a few repaints a second are plenty.
                    var now = Environment.TickCount64;
                    if (now - last < 250)
                        return;
                    last = now;
                    queue.TryEnqueue(() =>
                    {
                        bar.IsIndeterminate = total <= 0;
                        bar.Value = total > 0 ? 100.0 * done / total : 0;
                        status.Text = "Downloading: " + (done <= 0 ? "0 GB" : HuggingFace.Gb(done)) + " of " + HuggingFace.Gb(total)
                            + (total > 0 ? " (" + (int)(100.0 * done / total) + "%)" : "");
                    });
                }, () => queue.TryEnqueue(() =>
                {
                    bar.IsIndeterminate = true;
                    status.Text = "Checking the file…";
                }), token), token);
                downloaded = name;
                bar.IsIndeterminate = false;
                bar.Value = 100;
                status.Text = "Done. It is in the model list under \"On this PC\" and will be selected when you close this window.";
                await LoadInstalled();
            }
            catch (OperationCanceledException)
            {
                status.Text = "Download stopped. Downloading the same model again carries on where it left off.";
            }
            catch (Exception ex)
            {
                status.Text = "The download failed: " + ex.Message;
            }
            pull.Dispose();
            pull = null;
            stop.Visibility = Visibility.Collapsed;
            if (downloaded != name)
                bar.Visibility = Visibility.Collapsed;
            PaintDownload();
        };
        stop.Click += (_, _) => pull?.Cancel();

        async Task LoadInstalled()
        {
            installed.Items.Clear();
            try
            {
                foreach (var m in await LocalModels())
                {
                    var item = new ComboBoxItem { Content = ModelRowContent(m), Tag = m.Model };
                    AutomationProperties.SetName(item, m.Model);
                    installed.Items.Add(item);
                }
            }
            catch
            {
                // Nothing readable: the list stays empty.
            }
            remove.Content = "Remove";
            remove.IsEnabled = false;
            use.IsEnabled = false;
        }

        installed.SelectionChanged += (_, _) =>
        {
            remove.Content = "Remove";
            remove.IsEnabled = installed.SelectedItem != null;
            use.IsEnabled = installed.SelectedItem != null;
        };
        (LocalModel Model, ModelTrash.Plan Plan) going = default;
        remove.Click += async (_, _) =>
        {
            if ((installed.SelectedItem as ComboBoxItem)?.Tag is not string name)
                return;
            if ((string)remove.Content == "Remove")
            {
                // Two clicks: it can be many gigabytes to download again.
                try { going = await LocalEngine.PlanDelete(name); }
                catch (Exception ex) { message.Text = ex.Message; return; }
                remove.Content = going.Plan.BinFits ? "Click again: to the Recycle Bin" : "Too big for the bin. Delete for good";
                return;
            }
            try
            {
                await LocalEngine.Delete(going.Model, going.Plan, !going.Plan.BinFits, WinRT.Interop.WindowNative.GetWindowHandle(App.Window));
                message.Text = Deleted(name, going.Plan);
                if (downloaded == name)
                    downloaded = null;
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                message.Text = "Could not delete it: " + ex.Message;
            }
            await LoadInstalled();
        };

        var dialog = new ContentDialog
        {
            Title = "Free models for this PC",
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 14, 0) },
            CloseButtonText = "Close",
            XamlRoot = root,
        };
        // The stock dialog is too narrow for a list with badges.
        dialog.Resources["ContentDialogMaxWidth"] = 800.0;
        dialog.Resources["ContentDialogMaxHeight"] = 900.0;
        // The window's caller selects the returned model in the model list.
        use.Click += (_, _) =>
        {
            if ((installed.SelectedItem as ComboBoxItem)?.Tag is not string name)
                return;
            downloaded = name;
            dialog.Hide();
        };
        dialog.Opened += async (_, _) =>
        {
            await LoadInstalled();
            await Choose(HfList.Best);
        };
        await dialog.ShowAsync();
        pull?.Cancel();
        return downloaded;
    }

    static string ShortGpu(string name)
    {
        name = name.Replace("NVIDIA ", "").Replace("GeForce ", "").Replace("AMD ", "").Replace("Radeon ", "Radeon ").Replace("(TM)", "").Replace("(R)", "").Trim();
        return name.Length == 0 ? "Graphics card" : name;
    }

    static long FreeDisk()
    {
        try
        {
            return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(LocalEngine.ModelsDir))!).AvailableFreeSpace;
        }
        catch
        {
            return 0;
        }
    }

    static string Age(DateTime when)
    {
        var days = (int)(DateTime.UtcNow - when).TotalDays;
        return days <= 0 ? "today" : days == 1 ? "yesterday" : days < 60 ? days + " days ago" : days < 730 ? days / 30 + " months ago" : days / 365 + " years ago";
    }

    static string Count(long n)
    {
        if (n >= 1_000_000) return (n / 1_000_000d).ToString("0.0") + "M";
        if (n >= 1000) return (n / 1000d).ToString("0.#") + "k";
        return n.ToString();
    }
}
