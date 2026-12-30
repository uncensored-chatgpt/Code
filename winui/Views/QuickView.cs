using System.Diagnostics;
using System.IO;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace NoFilterGPT.Code.Views;

// "Quick view": what is in the project folder, with small pictures, and a preview of the file that is clicked.
public static class QuickView
{
    static readonly HashSet<string> Pictures = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".ico", ".svg" };
    static readonly HashSet<string> Films = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".webm", ".mov", ".mkv", ".avi", ".m4v", ".wmv", ".mp3", ".wav", ".m4a", ".flac" };
    static readonly HashSet<string> Texts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".html", ".htm", ".css", ".js", ".mjs", ".ts", ".tsx", ".jsx", ".json", ".xml", ".csv", ".py", ".cs", ".xaml", ".java", ".c", ".cpp", ".h",
        ".go", ".rs", ".php", ".rb", ".sh", ".ps1", ".bat", ".yml", ".yaml", ".toml", ".ini", ".log", ".sql", ".srt", ".vtt", ".gitignore",
    };
    const int Most = 400;

    static Brush Res(string key) => (Brush)Application.Current.Resources[key];
    static Style ButtonStyle(string key) => (Style)Application.Current.Resources[key];

    static string Size(long b) => b < 1024 ? b + " B" : b < 1_048_576 ? (b / 1024.0).ToString("0") + " KB" : b < 1_073_741_824 ? (b / 1_048_576.0).ToString("0.0") + " MB" : (b / 1_073_741_824.0).ToString("0.0") + " GB";

    // attach = puts a file in the message box of the chat.
    public static async Task Show(XamlRoot xamlRoot, string root, Action<string> attach)
    {
        root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        var width = Math.Clamp(xamlRoot.Size.Width - 160, 480, 1120);
        var height = Math.Clamp(xamlRoot.Size.Height - 260, 300, 640);
        var folder = root;
        var turn = 0;
        string? chosen = null;
        MediaPlayerElement? player = null;

        var up = new Button { Content = new FontIcon { Glyph = "", FontSize = 13 }, Style = ButtonStyle("QuietButton"), Height = 34, Padding = new Thickness(10, 0, 10, 0) };
        AutomationProperties.SetName(up, "Up one folder");
        ToolTipService.SetToolTip(up, "Up one folder");
        var where = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold };
        var count = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = Res("MutedBrush"), FontSize = 12.5 };
        var head = new Grid { ColumnSpacing = 10 };
        foreach (var w in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        head.Children.Add(up);
        Grid.SetColumn(where, 1);
        head.Children.Add(where);
        Grid.SetColumn(count, 2);
        head.Children.Add(count);

        var tiles = new GridView { SelectionMode = ListViewSelectionMode.Single, IsItemClickEnabled = false };
        var none = new TextBlock { Text = "This folder is empty.", Foreground = Res("MutedBrush"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };

        var stage = new Grid();
        var name = new TextBlock { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis };
        var facts = new TextBlock { Foreground = Res("MutedBrush"), FontSize = 12.5 };
        Button Act(string text, string style)
        {
            var b = new Button { Content = text, Style = ButtonStyle(style), Height = 34, Padding = new Thickness(12, 0, 12, 0) };
            return b;
        }
        var open = Act("Open", "PrimaryButton");
        var add = Act("Add to message", "QuietButton");
        var find = Act("Show in Explorer", "QuietButton");
        var acts = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        acts.Children.Add(open);
        acts.Children.Add(add);
        acts.Children.Add(find);
        var side = new Grid { RowSpacing = 10, Visibility = Visibility.Collapsed };
        foreach (var h in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto })
            side.RowDefinitions.Add(new RowDefinition { Height = h });
        var row = 0;
        foreach (var part in new FrameworkElement[] { new Border { Child = stage, Background = Res("CodeBrush"), CornerRadius = new CornerRadius(8) }, name, facts, acts })
        {
            Grid.SetRow(part, row++);
            side.Children.Add(part);
        }

        var body = new Grid { ColumnSpacing = 14, Height = height };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var sideColumn = new ColumnDefinition { Width = new GridLength(0) };
        body.ColumnDefinitions.Add(sideColumn);
        body.Children.Add(tiles);
        body.Children.Add(none);
        Grid.SetColumn(side, 1);
        body.Children.Add(side);

        var page = new Grid { RowSpacing = 12, Width = width };
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.Children.Add(head);
        Grid.SetRow(body, 1);
        page.Children.Add(body);

        var dialog = new ContentDialog { Title = "Quick view", Content = page, CloseButtonText = "Close", XamlRoot = xamlRoot };
        dialog.Resources["ContentDialogMaxWidth"] = width + 60;
        dialog.Resources["ContentDialogMaxHeight"] = height + 260;

        void Quiet()
        {
            if (player?.MediaPlayer is { } p)
            {
                p.Pause();
                player.SetMediaPlayer(null);
                p.Dispose();
            }
            player = null;
            stage.Children.Clear();
        }

        void CloseSide()
        {
            Quiet();
            chosen = null;
            side.Visibility = Visibility.Collapsed;
            sideColumn.Width = new GridLength(0);
        }

        async Task Fill()
        {
            var mine = ++turn;
            CloseSide();
            tiles.Items.Clear();
            up.IsEnabled = !folder.Equals(root, StringComparison.OrdinalIgnoreCase);
            where.Text = folder.Equals(root, StringComparison.OrdinalIgnoreCase) ? Path.GetFileName(root) : Path.GetFileName(root) + " › " + Path.GetRelativePath(root, folder).Replace("\\", " › ");
            ToolTipService.SetToolTip(where, folder);
            var here = folder;
            List<FileSystemInfo> all;
            try
            {
                // Folders first, then the newest files: what the agent just made is at the top.
                all = await Task.Run(() =>
                {
                    var d = new DirectoryInfo(here);
                    if (!d.Exists)
                        return [];
                    return d.EnumerateDirectories().Where(x => !x.Attributes.HasFlag(System.IO.FileAttributes.Hidden) && x.Name is not ("node_modules" or ".git")).OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Cast<FileSystemInfo>()
                        .Concat(d.EnumerateFiles().Where(x => !x.Attributes.HasFlag(System.IO.FileAttributes.Hidden)).OrderByDescending(x => x.LastWriteTime)).ToList();
                });
            }
            catch (Exception ex)
            {
                none.Text = ex.Message;
                none.Visibility = Visibility.Visible;
                return;
            }
            if (mine != turn)
                return;
            none.Text = "This folder is empty.";
            none.Visibility = all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            count.Text = all.Count + (all.Count == 1 ? " item" : " items") + (all.Count > Most ? ", the first " + Most + " shown" : "");
            var waiting = new List<(string Path, Image Into, FontIcon Instead)>();
            foreach (var item in all.Take(Most))
            {
                var dir = item is DirectoryInfo;
                var ext = item.Extension;
                var icon = new FontIcon
                {
                    Glyph = dir ? "" : Films.Contains(ext) ? "" : Pictures.Contains(ext) ? "" : "",
                    FontSize = 30,
                    Foreground = Res(dir ? "AccentBrush" : "MutedBrush"),
                };
                var image = new Image { Stretch = Stretch.UniformToFill };
                var box = new Grid { Width = 148, Height = 92, Background = Res("FieldBrush"), CornerRadius = new CornerRadius(8) };
                box.Children.Add(icon);
                box.Children.Add(image);
                var tile = new StackPanel { Width = 148, Spacing = 4, Margin = new Thickness(4) };
                tile.Children.Add(box);
                tile.Children.Add(new TextBlock { Text = item.Name, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis });
                tile.Children.Add(new TextBlock { Text = dir ? "Folder" : Size(((FileInfo)item).Length), FontSize = 11.5, Foreground = Res("MutedBrush") });
                ToolTipService.SetToolTip(tile, item.Name + "\n" + item.LastWriteTime.ToString("g"));
                var cell = new GridViewItem { Content = tile, Tag = item };
                AutomationProperties.SetName(cell, (dir ? "Folder " : "File ") + item.Name);
                cell.DoubleTapped += (_, _) => Enter(item);
                tiles.Items.Add(cell);
                if (!dir && (Pictures.Contains(ext) || Films.Contains(ext)))
                    waiting.Add((item.FullName, image, icon));
            }
            // The small pictures come from Windows, the same ones Explorer shows; a few at a time.
            foreach (var group in waiting.Chunk(6))
            {
                if (mine != turn)
                    return;
                await Task.WhenAll(group.Select(async g =>
                {
                    try
                    {
                        var file = await StorageFile.GetFileFromPathAsync(g.Path);
                        using var thumb = await file.GetThumbnailAsync(ThumbnailMode.VideosView, 260, ThumbnailOptions.UseCurrentScale);
                        if (thumb == null || thumb.Type != ThumbnailType.Image || mine != turn)
                            return;
                        var bitmap = new BitmapImage();
                        await bitmap.SetSourceAsync(thumb);
                        g.Into.Source = bitmap;
                        g.Instead.Visibility = Visibility.Collapsed;
                    }
                    catch (Exception) { }       // no picture for this one: its icon stays
                }));
            }
        }

        void Enter(FileSystemInfo item)
        {
            if (item is DirectoryInfo d)
            {
                folder = d.FullName;
                _ = Fill();
            }
            else
                Start(item.FullName, select: false);
        }

        static void Start(string path, bool select)
        {
            try
            {
                if (select)
                    Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = false });
                else
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception) { }
        }

        tiles.SelectionChanged += async (_, _) =>
        {
            if ((tiles.SelectedItem as GridViewItem)?.Tag is not FileInfo f)
            {
                CloseSide();
                return;
            }
            Quiet();
            chosen = f.FullName;
            name.Text = f.Name;
            facts.Text = (f.Exists ? Size(f.Length) : "") + " · " + f.LastWriteTime.ToString("g");
            side.Visibility = Visibility.Visible;
            sideColumn.Width = new GridLength(Math.Max(300, width * 0.42));
            // Programs and scripts are shown in Explorer, not started with one click.
            open.IsEnabled = !new[] { ".exe", ".bat", ".cmd", ".ps1", ".msi", ".vbs", ".js", ".lnk", ".scr", ".com", ".reg" }.Contains(f.Extension.ToLowerInvariant());
            void Say(string text) => stage.Children.Add(new TextBlock { Text = text, Foreground = Res("MutedBrush"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16) });
            try
            {
                if (f.Extension.Equals(".svg", StringComparison.OrdinalIgnoreCase))
                    stage.Children.Add(new Image { Source = new SvgImageSource(new Uri(f.FullName)), Stretch = Stretch.Uniform });
                else if (Pictures.Contains(f.Extension))
                {
                    // Read into memory, so the agent can still replace the file while it is shown.
                    var bitmap = new BitmapImage();
                    using (var mem = new MemoryStream(await File.ReadAllBytesAsync(f.FullName)))
                        await bitmap.SetSourceAsync(mem.AsRandomAccessStream());
                    if (chosen == f.FullName)
                        stage.Children.Add(new Image { Source = bitmap, Stretch = Stretch.Uniform });
                }
                else if (Films.Contains(f.Extension))
                {
                    player = new MediaPlayerElement { AreTransportControlsEnabled = true, AutoPlay = false, Stretch = Stretch.Uniform };
                    player.Source = Windows.Media.Core.MediaSource.CreateFromUri(new Uri(f.FullName));
                    stage.Children.Add(player);
                }
                else if (Texts.Contains(f.Extension) || f.Length < 200_000 && !(await Head(f.FullName)).Contains('\0'))
                {
                    var text = await Head(f.FullName);
                    if (chosen == f.FullName)
                        stage.Children.Add(new ScrollViewer
                        {
                            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                            Padding = new Thickness(12),
                            Content = new TextBlock { Text = text, FontFamily = (FontFamily)Application.Current.Resources["MonoFont"], FontSize = 12, IsTextSelectionEnabled = true, Foreground = Res("SoftBrush") },
                        });
                }
                else
                    Say("No preview for this kind of file.");
            }
            catch (Exception ex)
            {
                Say("Could not show it: " + ex.Message);
            }
        };

        static async Task<string> Head(string path)
        {
            using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            var buffer = new char[20_000];
            var n = await reader.ReadBlockAsync(buffer, 0, buffer.Length);
            return new string(buffer, 0, n) + (n == buffer.Length ? "\n…" : "");
        }

        up.Click += (_, _) =>
        {
            if (folder.Length > root.Length)
            {
                folder = Path.GetDirectoryName(folder)!;
                _ = Fill();
            }
        };
        open.Click += (_, _) => { if (chosen != null) Start(chosen, select: false); };
        find.Click += (_, _) => { if (chosen != null) Start(chosen, select: true); };
        add.Click += (_, _) =>
        {
            if (chosen != null)
                attach(chosen);
            dialog.Hide();
        };
        dialog.Opened += (_, _) => _ = Fill();
        dialog.Closed += (_, _) => { turn++; Quiet(); };
        await dialog.ShowAsync();
    }
}
