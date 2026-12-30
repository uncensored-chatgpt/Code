using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

// "Git": the project's changes, branches, commits and history in one window, and GitHub (Services/GitRepo).
public static class GitDialog
{
    static Brush Res(string key) => (Brush)Application.Current.Resources[key];
    static Style Look(string key) => (Style)Application.Current.Resources[key];

    static Button Btn(string text, string style, string glyph = "")
    {
        var face = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (glyph.Length > 0)
            face.Children.Add(new FontIcon { Glyph = glyph, FontSize = 13 });
        face.Children.Add(new TextBlock { Text = text });
        var b = Hand.On(new Button { Content = face, Style = Look(style), VerticalAlignment = VerticalAlignment.Center });
        AutomationProperties.SetName(b, text);
        return b;
    }

    public static async Task Show(XamlRoot over, string workspace)
    {
        var repo = new GitRepo(workspace);
        var root = new StackPanel { Spacing = 12, Width = 700 };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Res("MutedBrush"), Visibility = Visibility.Collapsed };
        void Say(string text, bool bad = false)
        {
            status.Text = text;
            status.Foreground = Res(bad ? "ErrorBrush" : "OkBrush");
            status.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        var dialog = new ContentDialog { Title = "Git", Content = root, CloseButtonText = "Close", XamlRoot = over };
        dialog.Resources["ContentDialogMaxWidth"] = 780.0;

        async Task Fill()
        {
            root.Children.Clear();
            if (!await GitRepo.Installed())
            {
                root.Children.Add(new TextBlock { Text = "Git isn't installed on this PC. It keeps every version of your project, so you can look back and undo.", TextWrapping = TextWrapping.Wrap, Foreground = Res("SoftBrush") });
                var get = Btn("Get Git", "PrimaryButton", "\uE896");
                get.HorizontalAlignment = HorizontalAlignment.Left;
                get.Click += (_, _) => MiniToolsPage.Browse(OperatingSystem.IsMacOS() ? "https://git-scm.com/download/mac" : "https://git-scm.com/download/win");
                root.Children.Add(get);
                return;
            }
            if (!await repo.IsRepo())
            {
                root.Children.Add(new TextBlock { Text = "This project isn't tracked yet. Start tracking to keep every version, compare changes and put it on GitHub.", TextWrapping = TextWrapping.Wrap, Foreground = Res("SoftBrush") });
                var start = Btn("Start tracking changes", "PrimaryButton", "\uE710");
                start.HorizontalAlignment = HorizontalAlignment.Left;
                start.Click += async (_, _) =>
                {
                    start.IsEnabled = false;
                    var r = await repo.Start();
                    if (r.Ok) await Fill();
                    else { Say(r.Said, true); start.IsEnabled = true; }
                };
                root.Children.Add(start);
                root.Children.Add(status);
                return;
            }

            // Branch, and GitHub on the right.
            var top = new Grid { ColumnSpacing = 8 };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var branch = await repo.Branch();
            var branches = await repo.Branches();
            if (branch.Length > 0 && !branches.Contains(branch))
                branches.Insert(0, branch);
            var pick = new ComboBox { ItemsSource = branches, SelectedItem = branch, MinWidth = 180, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(pick, "Branch");
            ToolTipService.SetToolTip(pick, "Switch branch");
            var newName = new TextBox { PlaceholderText = "new-branch-name", Width = 170, Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(newName, "New branch name");
            var make = Btn("New branch", "QuietButton", "\uE710");
            var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { pick, newName, make } };
            Grid.SetColumnSpan(left, 2);
            top.Children.Add(left);
            pick.SelectionChanged += async (_, _) =>
            {
                if (pick.SelectedItem is not string to || to == branch)
                    return;
                var r = await repo.Switch(to);
                if (r.Ok) await Fill();
                else
                {
                    Say(r.Said.Contains("would be overwritten", StringComparison.Ordinal) ? "Commit your changes first, then switch." : r.Said, true);
                    pick.SelectedItem = branch;
                }
            };
            make.Click += async (_, _) =>
            {
                if (newName.Visibility == Visibility.Collapsed)
                {
                    newName.Visibility = Visibility.Visible;
                    newName.Focus(FocusState.Programmatic);
                    return;
                }
                var name = string.Join("-", newName.Text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
                if (name.Length == 0)
                    return;
                var r = await repo.NewBranch(name);
                if (r.Ok) await Fill();
                else Say(r.Said, true);
            };

            var remote = await repo.Remote();
            var cloud = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            // Protected files that were committed some day go along with every upload. Said once; pressing again goes on.
            var warned = false;
            async Task<bool> Warned(Button button)
            {
                if (warned || (await repo.Known()) is not { Count: > 0 } known)
                    return false;
                warned = true;
                Say("Careful: " + string.Join(", ", known.Take(4)) + (known.Count > 4 ? " and " + (known.Count - 4) + " more" : "")
                    + (known.Count == 1 ? " is a protected file and is" : " are protected files and are") + " already in this project's history, so uploading would share it. Press again to upload anyway.", true);
                button.IsEnabled = true;
                return true;
            }
            if (remote.Length > 0)
            {
                var where = remote.Replace("https://github.com/", "").Replace("git@github.com:", "").TrimEnd('/');
                if (where.EndsWith(".git", StringComparison.Ordinal)) where = where[..^4];
                cloud.Children.Add(new TextBlock { Text = where, Foreground = Res("MutedBrush"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 160, TextTrimming = TextTrimming.CharacterEllipsis });
                var pull = Btn("Pull", "QuietButton", "\uE896");
                var push = Btn("Push", "QuietButton", "\uE898");
                pull.Click += async (_, _) => { pull.IsEnabled = false; var r = await repo.Pull(); Say(r.Ok ? "Up to date with " + where + "." : r.Said, !r.Ok); await Fill(); };
                push.Click += async (_, _) => { push.IsEnabled = false; if (await Warned(push)) return; var r = await repo.Push(); Say(r.Ok ? "Pushed to " + where + "." : r.Said, !r.Ok); push.IsEnabled = true; };
                if (Offline.On)
                {
                    pull.IsEnabled = push.IsEnabled = false;
                    cloud.Children.Add(new TextBlock { Text = "Needs internet", Foreground = Res("AccentBrush"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
                }
                cloud.Children.Add(pull);
                cloud.Children.Add(push);
            }
            else if (await GitRepo.GitHubReady(workspace))
            {
                var publish = Btn("Put on GitHub", "QuietButton", "\uE898");
                ToolTipService.SetToolTip(publish, "Make a private repository on your GitHub account and upload this project");
                publish.Click += async (_, _) =>
                {
                    publish.IsEnabled = false;
                    if (await Warned(publish))
                        return;
                    Say("Making the repository…");
                    var r = await repo.PublishToGitHub();
                    Say(r.Ok ? "It's on GitHub now, as a private repository." : r.Said, !r.Ok);
                    if (r.Ok) await Fill(); else publish.IsEnabled = true;
                };
                cloud.Children.Add(publish);
            }
            else if (Offline.On)
                cloud.Children.Add(new TextBlock { Text = "GitHub needs internet. Offline mode is on.", Foreground = Res("MutedBrush"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
            else
                cloud.Children.Add(new TextBlock { Text = "To put it on GitHub, install GitHub CLI and sign in (gh auth login).", Foreground = Res("MutedBrush"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(cloud, 3);
            top.Children.Add(cloud);
            root.Children.Add(top);

            // What changed: the files on the left, the lines of the picked one on the right.
            var changes = await repo.Changes();
            var mid = new Grid { ColumnSpacing = 10, Height = 200 };
            mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
            mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var files = new ListView { SelectionMode = ListViewSelectionMode.Single };
            AutomationProperties.SetName(files, "Changed files");
            var lines = new StackPanel();
            var diff = new ScrollViewer
            {
                Content = lines, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(10, 8, 10, 8),
            };
            var diffBox = new Border { Child = diff, Background = Res("FieldBrush"), BorderBrush = Res("LineBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10) };
            Grid.SetColumn(diffBox, 1);
            var listBox = new Border { Child = files, Background = Res("FieldBrush"), BorderBrush = Res("LineBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(0, 4, 0, 4) };
            mid.Children.Add(listBox);
            mid.Children.Add(diffBox);
            var mono = (FontFamily)Application.Current.Resources["MonoFont"];
            var added = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 74, 222, 128));
            var removed = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 248, 113, 113));
            async Task ShowDiff(GitRepo.Change c)
            {
                lines.Children.Clear();
                var text = await repo.Diff(c);
                var all = text.Replace("\r\n", "\n").Split('\n');
                foreach (var l in all.Take(500))
                {
                    if (l.StartsWith("diff --git", StringComparison.Ordinal) || l.StartsWith("index ", StringComparison.Ordinal) || l.StartsWith("--- ", StringComparison.Ordinal) || l.StartsWith("+++ ", StringComparison.Ordinal))
                        continue;
                    lines.Children.Add(new TextBlock
                    {
                        Text = l.Length > 400 ? l[..400] + "…" : l, FontFamily = mono, FontSize = 12, IsTextSelectionEnabled = true,
                        Foreground = l.StartsWith('+') ? added : l.StartsWith('-') ? removed : l.StartsWith("@@", StringComparison.Ordinal) ? Res("AccentBrush") : Res("SoftBrush"),
                    });
                }
                if (all.Length > 500)
                    lines.Children.Add(new TextBlock { Text = "… " + (all.Length - 500) + " more lines", FontSize = 12, Foreground = Res("MutedBrush") });
            }
            foreach (var c in changes)
            {
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var slash = c.Path.LastIndexOf('/');
                row.Children.Add(new TextBlock { Text = c.Path[(slash + 1)..], TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Res("TextBrush") });
                var tag = new TextBlock
                {
                    Text = c.Label, FontSize = 11, VerticalAlignment = VerticalAlignment.Center,
                    Foreground = c.Status is "??" or "A" ? added : c.Status == "D" ? removed : Res("MutedBrush"),
                };
                Grid.SetColumn(tag, 1);
                row.Children.Add(tag);
                var item = Hand.On(new ListViewItem { Content = row, Tag = c, MinHeight = 34, Padding = new Thickness(10, 2, 10, 2) });
                ToolTipService.SetToolTip(item, c.Path);
                AutomationProperties.SetName(item, c.Path + ", " + c.Label);
                files.Items.Add(item);
            }
            files.SelectionChanged += async (_, _) => { if (files.SelectedItem is ListViewItem { Tag: GitRepo.Change c }) await ShowDiff(c); };
            if (changes.Count > 0)
                files.SelectedIndex = 0;
            root.Children.Add(new TextBlock
            {
                Text = changes.Count == 0 ? "Nothing has changed since the last commit." : changes.Count == 1 ? "1 changed file" : changes.Count + " changed files",
                FontWeight = FontWeights.SemiBold, Foreground = Res("TextBrush"),
            });
            if (changes.Count > 0)
                root.Children.Add(mid);

            // Commit.
            var message = new TextBox { PlaceholderText = "What did you change? (for example: Blue navigation bar)", MaxLength = 300 };
            AutomationProperties.SetName(message, "Commit message");
            var commit = Btn("Commit all", "PrimaryButton", "\uE73E");
            commit.IsEnabled = false;
            message.TextChanged += (_, _) => commit.IsEnabled = changes.Count > 0 && message.Text.Trim().Length > 0;
            commit.Click += async (_, _) =>
            {
                commit.IsEnabled = false;
                var r = await repo.CommitAll(message.Text.Trim());
                if (r.Ok) { await Fill(); Say(repo.LeftOut.Count == 0 ? "Committed." : "Committed, without your protected files: " + string.Join(", ", repo.LeftOut) + "."); }
                else { Say(r.Said, true); commit.IsEnabled = true; }
            };
            var commitRow = new Grid { ColumnSpacing = 8 };
            commitRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            commitRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            commitRow.Children.Add(message);
            Grid.SetColumn(commit, 1);
            commitRow.Children.Add(commit);
            if (changes.Count > 0)
                root.Children.Add(commitRow);

            // History.
            var history = await repo.History();
            root.Children.Add(new TextBlock { Text = "History", FontWeight = FontWeights.SemiBold, Foreground = Res("TextBrush") });
            var past = new StackPanel { Spacing = 2 };
            foreach (var h in history)
            {
                var row = new Grid { ColumnSpacing = 10 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(new TextBlock { Text = h.Hash, FontFamily = mono, FontSize = 12, Foreground = Res("AccentBrush"), VerticalAlignment = VerticalAlignment.Center });
                var subject = new TextBlock { Text = h.Subject, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Res("TextBrush"), FontSize = 13 };
                Grid.SetColumn(subject, 1);
                row.Children.Add(subject);
                var when = new TextBlock { Text = h.When, FontSize = 12, Foreground = Res("MutedBrush"), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(when, 2);
                row.Children.Add(when);
                past.Children.Add(row);
            }
            if (history.Count == 0)
                past.Children.Add(new TextBlock { Text = "No commits yet.", Foreground = Res("MutedBrush") });
            root.Children.Add(new ScrollViewer { Content = past, MaxHeight = changes.Count > 0 ? 110 : 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 12, 0) });
            root.Children.Add(status);
        }

        root.Children.Add(new ProgressRing { IsActive = true, Width = 28, Height = 28, Margin = new Thickness(0, 30, 0, 30) });
        dialog.Opened += async (_, _) =>
        {
            try { await Fill(); }
            catch (Exception ex) { root.Children.Clear(); root.Children.Add(status); Say("Git couldn't be read here: " + ex.Message, true); }
        };
        try { await dialog.ShowAsync(); }
        catch (Exception) { }       // another window of the app is open already
    }
}
