using System.IO;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

// One line of a comparison, as the list beside the chat shows it.
public sealed class DiffRow
{
    public string Old { get; init; } = "";
    public string New { get; init; } = "";
    public string Sign { get; init; } = "";
    public string Text { get; init; } = "";
    public Brush? Back { get; init; }
    public Brush? Fore { get; init; }
}

// "Files changed": the files this chat has changed as a tree above the message box, green for added lines and red for removed ones.
// A click on one shows its changes beside the chat.
public sealed partial class AgentPage
{
    const int MostFiles = 150;
    const int Around = 3;       // unchanged lines shown before and after a change

    List<FileChange> _changes = [];
    bool _comparing, _compareAgain;
    string _writing = "";       // the file the agent is writing at this moment
    int _writingLines;
    TextBlock? _writingLabel;
    FileChange? _shownChange;

    static Brush Paint(string key) => (Brush)Application.Current.Resources[key];
    static Brush Tint(string key)
    {
        var c = ((SolidColorBrush)Application.Current.Resources[key]).Color;
        return new SolidColorBrush(Windows.UI.Color.FromArgb(0x2B, c.R, c.G, c.B));
    }

    async void RefreshChanges()
    {
        if (_local == null && _changes.Count + _writing.Length > 0)
        {
            _changes = [];
            _writing = "";
            PaintChanges();
        }
        if (_comparing)
        {
            _compareAgain = true;
            return;
        }
        _comparing = true;
        try
        {
            do
            {
                _compareAgain = false;
                if (_local?.Info is not { } chat)
                    break;
                string id = chat.Id, workspace = chat.Workspace;
                var list = await Task.Run(() => FileChanges.Since(id, workspace));
                if (_local?.Info.Id != id)
                {
                    _compareAgain = true;       // another chat was opened meanwhile
                    continue;
                }
                _changes = list;
                PaintChanges();
                RefreshShown();
            } while (_compareAgain);
        }
        catch (Exception ex)
        {
            App.LogCrash("RefreshChanges", ex);
        }
        finally { _comparing = false; }
    }

    // path is as the model wrote it; "" = not writing any more.
    void ShowWriting(string path, int lines = 0)
    {
        var full = "";
        if (path.Length > 0)
        {
            try { full = Path.GetFullPath(Path.Combine(Workspace, path)); }
            catch (Exception) { }
        }
        _writingLines = lines;
        if (full == _writing)
        {
            if (_writingLabel != null)
                _writingLabel.Text = WritingWord();
            return;
        }
        _writing = full;
        PaintChanges();
    }

    string WritingWord() => _writingLines > 1 ? "writing, " + _writingLines + " lines" : "writing\u2026";

    bool Folded => Settings.ChangesFolded ?? ActualHeight is > 0 and < 660;

    void PaintChanges()
    {
        var folded = Folded;
        _writingLabel = null;
        ChangesTree.Children.Clear();
        var shown = _changes.ToList();
        if (_writing.Length > 0 && !shown.Any(c => c.Path.Equals(_writing, StringComparison.OrdinalIgnoreCase)))
            shown.Add(new FileChange { Path = _writing, Rel = Path.GetRelativePath(Workspace, _writing).Replace('\\', '/'), Kind = "coming", Counted = false });
        ChangesPanel.Visibility = shown.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (shown.Count == 0)
            return;
        int added = _changes.Sum(c => c.Added), removed = _changes.Sum(c => c.Removed);
        ChangesTitle.Text = shown.Count == 1 ? "1 file changed" : shown.Count + " files changed";
        ChangesAdded.Text = "+" + added;
        ChangesRemoved.Text = "\u2212" + removed;
        ChangesNow.Text = _writing.Length > 0 && folded ? "writing " + Path.GetFileName(_writing) + "\u2026" : "";
        ChangesChevron.Glyph = folded ? "\uE76C" : "\uE70D";
        ChangesScroll.Visibility = folded ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetName(ChangesHead, ChangesTitle.Text + ", " + added + " lines added, " + removed + " removed");
        if (folded)
            return;
        ChangesScroll.MaxHeight = Math.Clamp(ActualHeight * 0.18, 78, 190);

        var folder = "";
        FrameworkElement? now = null;
        foreach (var change in shown.OrderBy(c => Folder(c.Rel), StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Rel, StringComparer.OrdinalIgnoreCase).Take(MostFiles))
        {
            var at = Folder(change.Rel);
            if (!at.Equals(folder, StringComparison.OrdinalIgnoreCase))
            {
                folder = at;
                ChangesTree.Children.Add(FolderRow(at));
            }
            var row = FileRow(change, at.Length > 0);
            ChangesTree.Children.Add(row);
            if (change.Path.Equals(_writing, StringComparison.OrdinalIgnoreCase))
                now = row;
        }
        if (shown.Count > MostFiles)
            ChangesTree.Children.Add(new TextBlock { Text = "\u2026 " + (shown.Count - MostFiles) + " more", FontSize = 12, Margin = new Thickness(8, 2, 0, 2), Foreground = Paint("MutedBrush") });
        now?.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
    }

    static string Folder(string rel) => rel.LastIndexOf('/') is var cut and > 0 ? rel[..cut] : "";

    static FrameworkElement FolderRow(string name)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Margin = new Thickness(8, 3, 0, 1) };
        row.Children.Add(new FontIcon { Glyph = "\uE8B7", FontSize = 12, Foreground = Paint("MutedBrush") });
        row.Children.Add(new TextBlock { Text = name, FontSize = 12.5, Foreground = Paint("MutedBrush") });
        return row;
    }

    FrameworkElement FileRow(FileChange change, bool inFolder)
    {
        var busy = change.Path.Equals(_writing, StringComparison.OrdinalIgnoreCase);
        var grid = new Grid { ColumnSpacing = 8 };
        foreach (var w in new[] { new GridLength(14), GridLength.Auto, GridLength.Auto, GridLength.Auto })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        void Put(FrameworkElement part, int column)
        {
            Grid.SetColumn(part, column);
            part.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(part);
        }
        if (busy)
            Put(new ProgressRing { Width = 12, Height = 12, MinWidth = 12, MinHeight = 12, IsActive = true, Foreground = Paint("OkBrush") }, 0);
        else
            Put(new TextBlock
            {
                Text = change.Kind switch { "new" => "+", "deleted" => "\u2212", _ => "\u2022" }, FontSize = 14, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = Paint(change.Kind switch { "new" => "OkBrush", "deleted" => "AccentBrush", _ => "MutedBrush" }),
            }, 0);
        Put(new TextBlock
        {
            Text = Path.GetFileName(change.Path), FontSize = 13, MaxWidth = 420, TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = Paint(change.Kind switch { "new" => "OkBrush", "deleted" => "AccentBrush", _ => "TextBrush" }),
            TextDecorations = change.Kind == "deleted" ? Windows.UI.Text.TextDecorations.Strikethrough : Windows.UI.Text.TextDecorations.None,
        }, 1);
        if (busy)
        {
            _writingLabel = new TextBlock { Text = WritingWord(), FontSize = 12.5, Foreground = Paint("MutedBrush") };
            Put(_writingLabel, 2);
        }
        else if (!change.Counted)
            Put(new TextBlock { Text = change.Kind, FontSize = 12.5, Foreground = Paint("MutedBrush") }, 2);
        else
        {
            if (change.Added > 0)
                Put(new TextBlock { Text = "+" + change.Added, FontSize = 12.5, Foreground = Paint("OkBrush") }, 2);
            if (change.Removed > 0)
                Put(new TextBlock { Text = "\u2212" + change.Removed, FontSize = 12.5, Foreground = Paint("AccentBrush") }, 3);
        }
        var row = new Button
        {
            Content = grid, Style = (Style)Application.Current.Resources["GhostButton"], HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(inFolder ? 24 : 6, 3, 8, 3), MinHeight = 0, CornerRadius = new CornerRadius(6), IsEnabled = change.Kind != "coming",
        };
        AutomationProperties.SetName(row, change.Rel + ", " + change.Kind + (change.Counted ? ", " + change.Added + " lines added, " + change.Removed + " removed" : ""));
        ToolTipService.SetToolTip(row, change.Kind == "deleted" ? change.Rel + " was deleted. Click to see what was in it." : "Show what changed in " + change.Rel);
        row.Click += (_, _) => ShowChange(change);
        return row;
    }

    void ChangesHead_Click(object sender, RoutedEventArgs e)
    {
        Settings.ChangesFolded = !Folded;
        Settings.Save();
        PaintChanges();
    }

    // ---------- the changes of one file ----------

    async void ShowChange(FileChange change)
    {
        List<DiffLine>? lines;
        try { lines = await Task.Run(() => FileChanges.Read(change)); }
        catch (Exception) { lines = null; }
        if (lines == null)
        {
            if (File.Exists(change.Path))
                ShowFile(change.Path);      // a picture, for example
            return;
        }
        _shownFile = change.Path;
        _shownChange = change;
        DiffList.ItemsSource = DiffRows(lines);
        PaintShownTitle();
        FileScroll.Visibility = Visibility.Collapsed;
        DiffList.Visibility = Visibility.Visible;
        if (_apart == null)
            PreviewPane.Visibility = Visibility.Collapsed;
        FilePane.Visibility = Visibility.Visible;
        Arrange();
    }

    void PaintShownTitle()
    {
        FilePaneTitle.Text = _shownChange!.Rel + "   +" + _shownChange.Added + " \u2212" + _shownChange.Removed;
        FileMode.Content = "Whole file";
        FileMode.Visibility = _shownChange.Kind == "deleted" ? Visibility.Collapsed : Visibility.Visible;
    }

    static List<DiffRow> DiffRows(List<DiffLine> lines)
    {
        var near = new bool[lines.Count];
        for (int i = 0, until = -1; i < lines.Count; i++)
        {
            if (lines[i].Op != ' ')
                until = i + Around;
            near[i] = i <= until;
        }
        for (int i = lines.Count - 1, until = lines.Count; i >= 0; i--)
        {
            if (lines[i].Op != ' ')
                until = i - Around;
            near[i] |= i >= until;
        }
        Brush soft = Paint("SoftBrush"), muted = Paint("MutedBrush"), text = Paint("TextBrush"), green = Tint("OkBrush"), red = Tint("AccentBrush"), gap = Paint("CardBrush");
        var rows = new List<DiffRow>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (!near[i])
            {
                var from = i;
                while (i + 1 < lines.Count && !near[i + 1])
                    i++;
                var many = i - from + 1;
                rows.Add(new DiffRow { Text = many == 1 ? "1 line the same" : many + " lines the same", Back = gap, Fore = muted });
                continue;
            }
            var l = lines[i];
            rows.Add(new DiffRow
            {
                Old = l.Old > 0 ? l.Old.ToString() : "", New = l.New > 0 ? l.New.ToString() : "", Sign = l.Op switch { '-' => "\u2212", '+' => "+", _ => "" },
                Text = l.Text.Length > 2000 ? l.Text[..2000] + "\u2026" : l.Text, Back = l.Op switch { '-' => red, '+' => green, _ => null }, Fore = l.Op == ' ' ? soft : text,
            });
        }
        if (rows.Count == 0)
            rows.Add(new DiffRow { Text = "This file is empty.", Fore = muted });
        return rows;
    }

    // The changes on screen follow the file while the agent works on it, at the place that was being read.
    async void RefreshShown()
    {
        if (FilePane.Visibility != Visibility.Visible || _shownChange is not { } old)
            return;
        var fresh = _changes.FirstOrDefault(c => c.Path.Equals(old.Path, StringComparison.OrdinalIgnoreCase));
        if (fresh == null)
        {
            FileClose_Click(this, new RoutedEventArgs());       // undone, or another chat: nothing to compare any more
            return;
        }
        try
        {
            var lines = await Task.Run(() => FileChanges.Read(fresh));
            if (lines == null || !ReferenceEquals(_shownChange, old))
                return;
            _shownChange = fresh;
            PaintShownTitle();
            var rows = DiffRows(lines);
            if (DiffList.ItemsSource is List<DiffRow> had && had.Count == rows.Count && had.Zip(rows).All(p => p.First.Text == p.Second.Text && p.First.Sign == p.Second.Sign && p.First.New == p.Second.New))
                return;
            var place = Scroller(DiffList)?.VerticalOffset ?? 0;
            DiffList.ItemsSource = rows;
            DiffList.UpdateLayout();
            Scroller(DiffList)?.ChangeView(null, place, null, true);
        }
        catch (Exception) { }       // being written at this moment; the next step brings it
    }

    static ScrollViewer? Scroller(DependencyObject under)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(under); i++)
        {
            var child = VisualTreeHelper.GetChild(under, i);
            if ((child as ScrollViewer ?? Scroller(child)) is { } found)
                return found;
        }
        return null;
    }

    void FileMode_Click(object sender, RoutedEventArgs e)
    {
        if (_shownFile == null)
            return;
        if (_shownChange != null)
            ShowFile(_shownFile);
        else if (_changes.FirstOrDefault(c => c.Path.Equals(_shownFile, StringComparison.OrdinalIgnoreCase)) is { } change)
            ShowChange(change);
    }

    // For automatic tests: what a click on the file does, once the agent is done.
    public async Task TestChange(string rel)
    {
        for (var i = 0; i < 300; i++, await Task.Delay(100))
            if (!_busy && !_comparing && _changes.FirstOrDefault(c => c.Rel == rel) is { } change)
            {
                ShowChange(change);
                return;
            }
    }
}
