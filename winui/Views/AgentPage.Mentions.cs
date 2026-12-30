using System.IO;
using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace NoFilterGPT.Code.Views;

// "@index.html change the navigation bar": typing @ in the message box lists the project's files; picking one puts
// @path in the text. On sending, every @path that is a file or folder of the project goes along like an attachment.
public sealed partial class AgentPage
{
    static readonly string[] MentionSkip = [".git", "node_modules", "bin", "obj", "__pycache__", "venv", ".venv", "dist", ".next", "attachments"];
    const int MentionMax = 8;

    Popup? _mention;
    ListView? _mentionList;
    int _mentionAt = -1;                  // where the @ is in the text
    List<string> _mentionFiles = [];      // the project's files, relative, for this @
    string _mentionFolder = "";

    void SetUpMentions()
    {
        Prompt.TextChanged += (_, _) => MentionCheck();
        Prompt.SelectionChanged += (_, _) => MentionCheck();
        Prompt.LostFocus += (_, _) => DispatcherQueue.TryEnqueue(() => { if (_mentionList?.FocusState is null or FocusState.Unfocused) MentionClose(); });
    }

    // The files of the project, nearest first. Skips the folders the agent skips too, and stops at 4000.
    static List<string> ProjectFiles(string root)
    {
        var found = new List<string>();
        if (root.Length == 0 || !Directory.Exists(root))
            return found;
        var guarded = Services.Protected.Of(root);       // not offered: they are never shared
        var queue = new Queue<string>();
        queue.Enqueue(root);
        while (queue.Count > 0 && found.Count < 4000)
        {
            var dir = queue.Dequeue();
            try
            {
                foreach (var f in Directory.EnumerateFiles(dir))
                {
                    var rel = Path.GetRelativePath(root, f).Replace('\\', '/');
                    if (found.Count < 4000 && !guarded(rel))
                        found.Add(rel);
                }
                foreach (var d in Directory.EnumerateDirectories(dir))
                {
                    var name = Path.GetFileName(d);
                    if (!MentionSkip.Contains(name, StringComparer.OrdinalIgnoreCase) && !name.StartsWith('.'))
                        queue.Enqueue(d);
                }
            }
            catch (Exception) { }      // a folder it may not read
        }
        return found;
    }

    void MentionCheck()
    {
        var text = Prompt.Text;
        var caret = Math.Min(Prompt.SelectionStart, text.Length);
        var at = caret - 1;
        while (at >= 0 && !char.IsWhiteSpace(text[at]) && text[at] != '@')
            at--;
        // An @ at the start or after a space, with no space since: an email address doesn't count.
        if (at < 0 || text[at] != '@' || (at > 0 && !char.IsWhiteSpace(text[at - 1])) || Prompt.SelectionLength > 0)
        {
            MentionClose();
            return;
        }
        if (at != _mentionAt || _mentionFolder != Workspace)
        {
            _mentionFiles = ProjectFiles(Workspace);
            _mentionFolder = Workspace;
        }
        _mentionAt = at;
        var query = text[(at + 1)..caret];
        var hits = MentionRank(_mentionFiles, query);
        if (hits.Count == 0)
        {
            MentionClose();
            _mentionAt = at;
            return;
        }
        MentionShow(hits);
    }

    static List<string> MentionRank(List<string> files, string query)
    {
        int Score(string f)
        {
            var name = f.Split('/')[^1];
            if (query.Length == 0) return f.Count(c => c == '/') * 10 + Math.Min(f.Length, 9);
            if (name.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 0;
            if (f.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 1;
            if (name.Contains(query, StringComparison.OrdinalIgnoreCase)) return 2;
            if (f.Contains(query, StringComparison.OrdinalIgnoreCase)) return 3;
            return -1;
        }
        return files.Select(f => (f, s: Score(f))).Where(x => x.s >= 0).OrderBy(x => x.s).ThenBy(x => x.f.Length).Take(MentionMax).Select(x => x.f).ToList();
    }

    void MentionShow(List<string> hits)
    {
        if (_mention == null)
        {
            _mentionList = new ListView { SelectionMode = ListViewSelectionMode.Single, IsItemClickEnabled = true, MaxHeight = 300, MinWidth = 300 };
            AutomationProperties.SetName(_mentionList, "Project files");
            _mentionList.ItemClick += (_, e) => { if (e.ClickedItem is ListViewItem { Tag: string f }) MentionPick(f); };
            _mention = new Popup
            {
                Child = new Border
                {
                    Child = _mentionList, Padding = new Thickness(4), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1),
                    Background = (Brush)Application.Current.Resources["FieldBrush"], BorderBrush = (Brush)Application.Current.Resources["LineBrush"],
                },
                IsLightDismissEnabled = false, ShouldConstrainToRootBounds = true,
            };
        }
        _mentionList!.Items.Clear();
        foreach (var f in hits)
        {
            var slash = f.LastIndexOf('/');
            var face = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            face.Children.Add(new FontIcon { Glyph = "\uE8A5", FontSize = 13, Foreground = (Brush)Application.Current.Resources["MutedBrush"] });
            face.Children.Add(new TextBlock { Text = f[(slash + 1)..], Foreground = (Brush)Application.Current.Resources["TextBrush"] });
            if (slash > 0)
                face.Children.Add(new TextBlock { Text = f[..slash], FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)Application.Current.Resources["MutedBrush"] });
            var item = Hand.On(new ListViewItem { Content = face, Tag = f, Padding = new Thickness(10, 4, 10, 4), MinHeight = 32 });
            AutomationProperties.SetName(item, "@" + f);
            _mentionList.Items.Add(item);
        }
        _mentionList.SelectedIndex = 0;

        // Above the caret, inside the window.
        _mention!.XamlRoot = Prompt.XamlRoot;
        var caret = Prompt.GetRectFromCharacterIndex(Math.Max(0, _mentionAt), false);
        var at = Prompt.TransformToVisual(null).TransformPoint(new Windows.Foundation.Point(caret.X, caret.Y));
        _mention.Child.Measure(new Windows.Foundation.Size(600, 400));
        var high = _mention.Child.DesiredSize.Height;
        _mention.HorizontalOffset = Math.Max(8, at.X - 8);
        _mention.VerticalOffset = Math.Max(8, at.Y - high - 6);
        _mention.IsOpen = true;
    }

    void MentionClose()
    {
        _mentionAt = -1;
        if (_mention != null)
            _mention.IsOpen = false;
    }

    void MentionPick(string file)
    {
        var text = Prompt.Text;
        var caret = Math.Min(Prompt.SelectionStart, text.Length);
        if (_mentionAt < 0 || _mentionAt > caret)
            return;
        var put = "@" + (file.Contains(' ') ? "\"" + file + "\"" : file) + " ";
        var end = caret;
        while (end < text.Length && !char.IsWhiteSpace(text[end]))
            end++;
        if (end < text.Length && text[end] == ' ')
            end++;
        Prompt.Text = text[.._mentionAt] + put + text[end..];
        Prompt.SelectionStart = _mentionAt + put.Length;
        MentionClose();
        Prompt.Focus(FocusState.Programmatic);
    }

    // Up, Down, Enter, Tab and Escape while the list is open. True when the key was the list's.
    bool MentionKey(KeyRoutedEventArgs e)
    {
        if (_mention?.IsOpen != true || _mentionList == null || _mentionList.Items.Count == 0)
            return false;
        switch (e.Key)
        {
            case VirtualKey.Down:
                _mentionList.SelectedIndex = (_mentionList.SelectedIndex + 1) % _mentionList.Items.Count;
                break;
            case VirtualKey.Up:
                _mentionList.SelectedIndex = (_mentionList.SelectedIndex - 1 + _mentionList.Items.Count) % _mentionList.Items.Count;
                break;
            case VirtualKey.Enter or VirtualKey.Tab:
                if (_mentionList.SelectedItem is ListViewItem { Tag: string f })
                    MentionPick(f);
                break;
            case VirtualKey.Escape:
                MentionClose();
                break;
            default:
                return false;
        }
        e.Handled = true;
        _mentionList.ScrollIntoView(_mentionList.SelectedItem);
        return true;
    }

    static readonly Regex Mentioned = new(@"(?<=^|\s)@(?:""([^""]+)""|(\S+))", RegexOptions.Compiled);

    // The files and folders of the project the message names with @, for sending along. Never outside the project.
    List<string> MentionedFiles(string text, string root)
    {
        var found = new List<string>();
        if (root.Length == 0)
            return found;
        var full = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        foreach (Match m in Mentioned.Matches(text))
        {
            var name = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            foreach (var tryName in new[] { name, name.TrimEnd('.', ',', ':', ';', '!', '?', ')', ']', '\'', '"') })
            {
                if (tryName.Length == 0)
                    continue;
                string path;
                try { path = Path.GetFullPath(Path.Combine(root, tryName.Replace('/', Path.DirectorySeparatorChar))); }
                catch (Exception) { continue; }
                if (!path.StartsWith(full, StringComparison.OrdinalIgnoreCase) || !(File.Exists(path) || Directory.Exists(path)))
                    continue;
                if (!found.Contains(path, StringComparer.OrdinalIgnoreCase) && !Guarded(path))
                    found.Add(path);
                break;
            }
        }
        return found;
    }
}
