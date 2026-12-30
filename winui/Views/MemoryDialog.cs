using System.IO;
using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

// "Project memory": the notes in NOFILTERGPT.md that the agent reads in every chat in this folder (LocalAgent.Memory).
// One row per line of the file: change it, remove it, or add one. Saving writes the file back; nothing left removes it.
public static class MemoryDialog
{
    const int Reaches = 6000;       // what LocalAgent.Memory passes on

    static Brush Res(string key) => (Brush)Application.Current.Resources[key];
    static Style Look(string key) => (Style)Application.Current.Resources[key];

    // A line of the file: its bullet ("- ", "* " or none) and its text. Headings and other lines keep their own marks.
    sealed record Line(string Mark, string Text);

    static List<Line> Read(string path)
    {
        var lines = new List<Line>();
        if (!File.Exists(path))
            return lines;
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.TrimEnd();
            if (line.Trim().Length == 0)
                continue;
            var t = line.TrimStart();
            lines.Add(t.StartsWith("- ", StringComparison.Ordinal) || t.StartsWith("* ", StringComparison.Ordinal) ? new Line(t[..2], t[2..].Trim()) : new Line("", line));
        }
        return lines;
    }

    public static async Task Show(XamlRoot over, string workspace)
    {
        var path = Path.Combine(workspace, LocalAgent.MemoryFile);
        List<Line> lines;
        try { lines = Read(path); }
        catch (Exception) { lines = []; }
        // Headings ("# Project notes") aren't notes: they stay at the top of the file, out of the list.
        var heads = lines.Where(l => l.Mark.Length == 0 && l.Text.TrimStart().StartsWith('#')).Select(l => l.Text).ToList();
        lines = lines.Where(l => !(l.Mark.Length == 0 && l.Text.TrimStart().StartsWith('#'))).ToList();
        var made = 0;

        var rows = new StackPanel { Spacing = 8 };
        var boxes = new List<(TextBox Box, string Mark, Grid Row)>();
        var empty = new TextBlock
        {
            Text = "Nothing remembered yet. Ask the agent to remember something, or add a note here.", TextWrapping = TextWrapping.Wrap,
            Foreground = Res("MutedBrush"), Margin = new Thickness(0, 6, 0, 6),
        };
        var size = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Res("MutedBrush") };
        void Count()
        {
            empty.Visibility = boxes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            var n = boxes.Sum(b => b.Box.Text.Trim().Length + b.Mark.Length + 1);
            size.Text = n > Reaches ? "This is long: only the first " + Reaches.ToString("N0") + " characters reach the agent. Remove notes it no longer needs."
                : boxes.Count == 1 ? "1 note" : boxes.Count + " notes";
            size.Foreground = Res(n > Reaches ? "ErrorBrush" : "MutedBrush");
        }
        void Add(Line line, bool focus)
        {
            var box = new TextBox
            {
                Text = line.Text, AcceptsReturn = false, TextWrapping = TextWrapping.Wrap, PlaceholderText = "Something the agent should always know",
                MaxLength = 1000, VerticalAlignment = VerticalAlignment.Center,
            };
            made++;
            AutomationProperties.SetName(box, "Note " + made);
            var bin = Hand.On(new Button
            {
                Content = new FontIcon { Glyph = "\uE74D", FontSize = 14 }, Style = Look("GhostButton"), VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(8),
            });
            AutomationProperties.SetName(bin, "Remove note " + made);
            ToolTipService.SetToolTip(bin, "Remove");
            var row = new Grid { ColumnSpacing = 6 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(box);
            Grid.SetColumn(bin, 1);
            row.Children.Add(bin);
            var entry = (box, line.Mark, row);
            boxes.Add(entry);
            rows.Children.Add(row);
            box.TextChanged += (_, _) => Count();
            bin.Click += (_, _) =>
            {
                boxes.Remove(entry);
                rows.Children.Remove(row);
                Count();
            };
            if (focus)
                box.Loaded += (_, _) => box.Focus(FocusState.Programmatic);
            Count();
        }
        foreach (var line in lines)
            Add(line, false);
        Count();

        var add = Hand.On(new Button { Style = Look("QuietButton"), HorizontalAlignment = HorizontalAlignment.Left });
        var addFace = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        addFace.Children.Add(new FontIcon { Glyph = "\uE710", FontSize = 12 });
        addFace.Children.Add(new TextBlock { Text = "Add a note" });
        add.Content = addFace;
        AutomationProperties.SetName(add, "Add a note");
        add.Click += (_, _) => Add(new Line("- ", ""), true);

        var problem = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Res("ErrorBrush"), Visibility = Visibility.Collapsed };
        var list = new ScrollViewer { Content = rows, MaxHeight = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 12, 0) };
        var body = new StackPanel
        {
            Spacing = 12, Width = 480,
            Children =
            {
                new TextBlock
                {
                    Text = "The agent reads these notes in every chat in this project, and adds one when you ask it to remember something. They're kept in "
                        + LocalAgent.MemoryFile + " in the project folder.",
                    TextWrapping = TextWrapping.Wrap, Foreground = Res("SoftBrush"),
                },
                empty, list, add, size, problem,
            },
        };
        var dialog = new ContentDialog
        {
            Title = "Project memory", Content = body, PrimaryButtonText = "Save", CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = over,
        };
        dialog.PrimaryButtonClick += (_, args) =>
        {
            try
            {
                var kept = boxes.Where(b => b.Box.Text.Trim().Length > 0).Select(b => b.Mark + b.Box.Text.Trim().Replace("\r", " ").Replace("\n", " ")).ToList();
                if (kept.Count == 0)
                {
                    if (File.Exists(path))
                        File.Delete(path);
                }
                else
                    File.WriteAllText(path, string.Join("\n", heads.Concat(kept)) + "\n", new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                args.Cancel = true;
                problem.Text = "Couldn't save the notes: " + ex.Message;
                problem.Visibility = Visibility.Visible;
            }
        };
        try { await dialog.ShowAsync(); }
        catch (Exception) { }       // another window of the app is open already
    }
}
