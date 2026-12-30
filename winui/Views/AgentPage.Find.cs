using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using NoFilterGPT.Code.Controls;
using NoFilterGPT.Code.Services;
using Windows.System;

namespace NoFilterGPT.Code.Views;

// Searching: in the chat on screen (Ctrl+F), and in all chats (the box above the list).
public sealed partial class AgentPage
{
    readonly TextFinder _finder = new();
    int _findAt = -1;
    bool _findAgain;
    int _findRound;         // counts the searches, so an older one stops when a newer one starts
    int _findBusy;

    public bool Finding => _findBusy > 0;

    // Is this page the one people look at? Set by the window.
    public Func<bool>? InFront;

    static bool Held(VirtualKey key) =>
        (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key) & Windows.UI.Core.CoreVirtualKeyStates.Down) != 0;

    void Find_Shortcut(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e)
    {
        if (InFront?.Invoke() == false)
            return;
        e.Handled = true;
        if (sender.Modifiers.HasFlag(VirtualKeyModifiers.Shift))
        {
            _leftPinned = true;
            SetLeft(true);
            ShowTab(files: false);
            ChatSearch.Focus(FocusState.Programmatic);
            ChatSearch.SelectAll();
        }
        else
            OpenFind(null);
    }

    void Find_Click(object sender, RoutedEventArgs e) => OpenFind(null);

    // words = null keeps what was searched for last.
    public void OpenFind(string? words)
    {
        FindBar.Visibility = Visibility.Visible;
        TranscriptHost.Margin = new Thickness(0, 52, 0, 0);     // nothing of the chat stays hidden behind the bar
        if (words == null)
        {
            FindBox.Focus(FocusState.Programmatic);
            FindBox.SelectAll();
        }
        if (words != null && FindBox.Text != words)
            FindBox.Text = words;       // searches by itself
        else
            FindNow(jump: true);
    }

    void CloseFind()
    {
        if (FindBar.Visibility == Visibility.Collapsed)
            return;
        FindBar.Visibility = Visibility.Collapsed;
        TranscriptHost.Margin = new Thickness(0);
        _findRound++;
        _drawAll = false;
        FindCount.Text = "";
        _finder.Clear();
        _findAt = -1;
    }

    void FindClose_Click(object sender, RoutedEventArgs e)
    {
        CloseFind();
        Prompt.Focus(FocusState.Programmatic);
    }

    void FindBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _findAt = -1;
        FindNow(jump: true);
    }

    void FindBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.Enter or VirtualKey.F3)
            Step(Held(VirtualKey.Shift) ? -1 : 1);
        else if (e.Key == VirtualKey.Escape)
            FindClose_Click(sender, e);
        else
            return;
        e.Handled = true;
    }

    void FindNext_Click(object sender, RoutedEventArgs e) => Step(1);
    void FindBack_Click(object sender, RoutedEventArgs e) => Step(-1);

    void Step(int by)
    {
        var count = _finder.Matches.Count;
        if (count == 0 || Finding && _findAt < 0)
            return;
        _findAt = ((_findAt < 0 ? 0 : _findAt + by) % count + count) % count;
        ShowFound(jump: true);
    }

    // Works in slices of a few milliseconds, so the window stays alive however long the chat is.
    async void FindNow(bool jump)
    {
        if (FindBar.Visibility == Visibility.Collapsed)
            return;         // closed before the box could report its last letter
        var mine = ++_findRound;
        _findBusy++;
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var words = FindBox.Text;
            if (words.Trim().Length == 0)
                _finder.Clear();
            else
            {
                if (_findAt < 0)
                {
                    FindNext.IsEnabled = FindBack.IsEnabled = false;
                    // Not for a search that is over before anybody could read it.
                    _ = Task.Delay(150).ContinueWith(_ => _queue.TryEnqueue(() =>
                    {
                        if (mine == _findRound && Finding && _findAt < 0)
                            FindCount.Text = "Searching\u2026";
                    }));
                }
                // All of the chat has to be there.
                DrawAll();
                while (_older.Count > 0)
                {
                    await Task.Delay(5);
                    if (mine != _findRound)
                        return;
                }
                var slice = System.Diagnostics.Stopwatch.StartNew();
                foreach (var _ in _finder.Look(Transcript, words))
                {
                    if (slice.Elapsed.TotalMilliseconds < SliceMs)
                        continue;
                    await Breath();
                    if (mine != _findRound)
                        return;
                    slice.Restart();
                }
            }
            var count = _finder.Matches.Count;
            _findAt = count == 0 ? -1 : Math.Clamp(_findAt, 0, count - 1);
            await GoTo(jump);
            if (OneCopy.TestCopy)
                File.AppendAllText(Path.Combine(UiSettings.DirectoryPath, "find-times.txt"), words + ": " + FindCount.Text + ", " + clock.ElapsedMilliseconds + " ms\n");
        }
        catch (OperationCanceledException) { }          // the window closes
        catch (Exception ex) { App.LogCrash("Find", ex); }
        finally { _findBusy--; }
    }

    async void ShowFound(bool jump)
    {
        _findBusy++;
        try { await GoTo(jump); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { App.LogCrash("Find", ex); }
        finally { _findBusy--; }
    }

    async Task GoTo(bool jump)
    {
        var count = _finder.Matches.Count;
        FindCount.Text = FindBox.Text.Trim().Length == 0 ? "" : count == 0 ? "Not found" : (_findAt + 1) + " of " + count + (count >= TextFinder.Most ? "+" : "");
        FindNext.IsEnabled = FindBack.IsEnabled = count > 1;
        if (_findAt < 0)
            return;
        var match = _finder.Matches[_findAt];
        if (!jump)
        {
            if (match.Piece.IsDrawn())
                _finder.Go(match);
            return;
        }
        // A long run of steps is drawn bit by bit too.
        int round = _findRound, at = _findAt;
        while (match.Piece.Group?.MakeRows(SliceMs) == false)
        {
            await Breath();
            if (round != _findRound || at != _findAt)
                return;
        }
        _finder.Go(match);
        match.Piece.Open();
        TranscriptScroll.UpdateLayout();
        // A third of the way down, so there is something to read above it.
        var top = TextFinder.Top(match, TranscriptHost) - TranscriptScroll.ViewportHeight / 3;
        _stick = false;
        TranscriptScroll.ChangeView(null, Math.Clamp(top, 0, TranscriptScroll.ScrollableHeight), null, true);
    }

    // The chat grew while the search is open: look again, without moving the page.
    void FindLater()
    {
        if (_findAgain || FindBar.Visibility == Visibility.Collapsed)
            return;
        _findAgain = true;
        _ = Task.Delay(400).ContinueWith(_ => _queue.TryEnqueue(() =>
        {
            _findAgain = false;
            if (Finding)
                FindLater();
            else if (FindBar.Visibility == Visibility.Visible)
                FindNow(jump: false);
        }));
    }

    // ---- all chats ----

    Dictionary<string, ChatIndex.Hit> _hits = [];
    CancellationTokenSource? _searching;

    // The user's own words, without what the app adds to a message. Null = the transcript does not show it as theirs.
    static string? ShownOf(string text) =>
        text.StartsWith(LocalAgent.ShotMarker, StringComparison.Ordinal) || text.StartsWith(LocalAgent.SummaryMarker, StringComparison.Ordinal)
        || text.StartsWith(UndoMarker, StringComparison.Ordinal) || text.StartsWith(LocalAgent.CheckMarker, StringComparison.Ordinal) ? null : StripEnv(text);

    async void ChatSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        _hits = [];
        FillSessions();             // titles and project names, at once
        await SearchChats(typed: true);
    }

    async Task SearchChats(bool typed)
    {
        _searching?.Cancel();
        var mine = _searching = new CancellationTokenSource();
        var words = ChatSearch.Text.Trim();
        SearchState.Visibility = words.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (words.Length < ChatIndex.Shortest)
        {
            SearchState.Text = "Type one more letter to search in the messages";
            return;
        }
        if (typed)
            SearchState.Text = "Searching in the messages\u2026";
        try
        {
            if (typed)
                await Task.Delay(200, mine.Token);      // still typing
            var ids = _allSessions.Select(s => s.Id).ToList();
            var found = await Task.Run(() => ChatIndex.Search(words, ids, ShownOf, mine.Token), mine.Token);
            if (mine.IsCancellationRequested)
                return;
            _hits = found;
            FillSessions();
            var chats = Sessions.Items.Count;
            SearchState.Text = chats == 0 ? "Nothing found" : "Found in " + chats + (chats == 1 ? " chat" : " chats");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { SearchState.Text = "Could not search: " + ex.Message; }
    }

    void ChatSearch_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Escape || ChatSearch.Text.Length == 0)
            return;
        ChatSearch.Text = "";
        e.Handled = true;
    }

    // The chat that is open already was clicked in the results.
    void Sessions_ItemClick(object sender, ItemClickEventArgs e)
    {
        var row = e.ClickedItem as FrameworkElement;
        if ((row as ListViewItem ?? Sessions.Items.OfType<ListViewItem>().FirstOrDefault(i => i.Content == row))?.Tag is string id && id == ChatId)
            FindFromSearch(id);
    }

    // A chat opened from the results goes to the place that was found.
    void FindFromSearch(string id)
    {
        if (_hits.ContainsKey(id))
            OpenFind(ChatSearch.Text.Trim());
    }

    // "…the **opening hours** are on the left"
    static TextBlock Example(ChatIndex.Hit hit)
    {
        var res = Application.Current.Resources;
        var block = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0), Foreground = (Microsoft.UI.Xaml.Media.Brush)res["SoftBrush"] };
        block.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = hit.Before });
        block.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = hit.Match, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = (Microsoft.UI.Xaml.Media.Brush)res["AccentBrush"] });
        block.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = hit.After });
        return block;
    }
}
