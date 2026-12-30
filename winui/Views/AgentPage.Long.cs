using System.Diagnostics;
using System.Text.Json;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Controls;
using NoFilterGPT.Code.Models;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

// Long chats without a frozen window. The whole chat is always there; only the order of the work differs:
//   opening   -> the newest part first, the rest above it in slices so short that nobody notices
//   answering -> paragraphs that are finished are set once; only the last piece is laid out again while text arrives
public sealed partial class AgentPage
{
    // ---- opening ----

    // What has not been drawn yet, oldest first.
    readonly List<List<ChatMessage>> _older = [];
    Dictionary<ToolCallInfo, ChatMessage?> _results = [];
    Dictionary<ChatMessage, int> _ordinals = [];
    int _insertAt = -1;                 // where new blocks go: -1 = at the end of the chat, otherwise the place in _bundle
    // The older part lies in bundles. In one long list every new block would make Windows place all the others again.
    StackPanel? _bundle;
    const int BundleSize = 40;
    // A really long chat is drawn this far by itself. What is older comes when somebody scrolls towards it, or searches.
    const int DrawnAhead = 600;
    int _drawn;
    bool _waiting;
    int _history;                       // counts the chats shown, so slices of an earlier one stop
    readonly List<ToolGroup> _unsettled = [];
    const int FirstBlocks = 24, FirstLetters = 24000, SliceMs = 10;

    void Place(UIElement element)
    {
        if (_insertAt < 0)
            Transcript.Children.Add(element);
        else
            _bundle!.Children.Insert(_insertAt++, element);
    }

    UIElement? LastPlaced => _insertAt > 0 ? _bundle!.Children[_insertAt - 1] : _insertAt < 0 && Transcript.Children.Count > 0 ? Transcript.Children[^1] : null;

    void ForgetOlder()
    {
        _history++;
        _bundle = null;
        _waiting = false;
        _drawAll = false;
        _older.Clear();
        _results = [];
        _ordinals = [];
    }

    void RenderHistory(List<ChatMessage> messages)
    {
        CloseFind();
        ForgetOlder();
        Transcript.Children.Clear();
        _cards.Clear();
        _lastCard = null;
        _userBubbles = 0;
        var tools = messages.Where(m => m.Role == "tool").ToList();
        var ti = 0;
        var lastTasks = "";
        // Parts start at a message that is a block of its own, so a run of steps is never torn apart.
        foreach (var message in messages)
        {
            if (message.Role == "tool")
                continue;
            if (message.Role == "user" && ShownOf(message.Content) != null)
                _ordinals[message] = _userBubbles++;
            foreach (var call in message.Role == "assistant" ? message.ToolCalls ?? [] : [])
            {
                if (call.Name == "done")
                    continue;
                _results[call] = ti < tools.Count ? tools[ti++] : null;
                if (call.Name == "update_tasks" && call.Arguments.ValueKind == JsonValueKind.Object && call.Arguments.TryGetProperty("tasks", out var saved))
                    lastTasks = saved.GetRawText();
            }
            var block = message.Content.Length > 0 && !message.Content.StartsWith(LocalAgent.ShotMarker, StringComparison.Ordinal);
            if (block || _older.Count == 0)
                _older.Add([]);
            _older[^1].Add(message);
        }
        RenderTasks(lastTasks);
        int blocks = 0, letters = 0, from = _older.Count;
        while (from > 0 && blocks < FirstBlocks && letters < FirstLetters)
        {
            from--;
            blocks++;
            letters += _older[from].Sum(m => m.Content.Length);
        }
        foreach (var part in _older.Skip(from))
            Render(part);
        _drawn = _older.Count - from;
        _older.RemoveRange(from, _older.Count - from);
        _stick = true;
        ScrollEnd();
        if (_older.Count > 0)
            RenderOlder(_history);
    }

    void Render(List<ChatMessage> part)
    {
        foreach (var message in part)
        {
            if (message.Role == "user" && message.Content.StartsWith(LocalAgent.ShotMarker, StringComparison.Ordinal))
                continue;       // the picture that followed a screenshot_page call; the tool row already shows it happened
            else if (message.Role == "user" && message.Content.StartsWith(LocalAgent.SummaryMarker, StringComparison.Ordinal))
                AddNote("\U0001F5DC The conversation above was summarised here to free up room for the model.");
            else if (message.Role == "user" && message.Content.StartsWith(UndoMarker, StringComparison.Ordinal))
                AddNote("↩ " + message.Content[UndoMarker.Length..].Trim());
            else if (message.Role == "user" && message.Content.StartsWith(LocalAgent.CheckMarker, StringComparison.Ordinal))
                AddNote("\U0001F50D The app showed the agent its page (screenshot and page errors).");
            else if (message.Role == "user")
                AddBubble(StripEnv(message.Content), user: true, error: false, ordinal: _ordinals.GetValueOrDefault(message));
            else if (message.Role == "assistant" && message.Content.Length > 0)
                Polish((TextBlock)AddBubble(message.Content, user: false, error: false).Child);
            if (message.Role != "assistant" || message.ToolCalls == null)
                continue;
            foreach (var call in message.ToolCalls)
            {
                if (call.Name is "done" or "update_tasks")
                    continue;
                var result = _results.GetValueOrDefault(call);
                if (LastPlaced is not ToolGroup group)
                {
                    group = new ToolGroup();
                    Place(group);
                }
                if (!_unsettled.Contains(group))
                    _unsettled.Add(group);
                group.AddStored(call.Name, call.Arguments, result?.Content ?? "", result?.Diff ?? "");
            }
        }
        foreach (var group in _unsettled)
            group.Settle();
        _unsettled.Clear();
    }

    async void RenderOlder(int history)
    {
        try
        {
            while (true)
            {
                await Breath();
                if (history != _history || _older.Count == 0)
                    return;
                if (_drawn >= DrawnAhead && !NearTop && !_drawAll)
                {
                    _waiting = true;
                    return;
                }
                // Never while somebody is scrolling: it would pull the page out of their hand.
                if (!_stick && _since.Elapsed.TotalMilliseconds - _scrolledAt < 150)
                {
                    await Task.Delay(30);
                    continue;
                }
                var to = Slice(_drawAll ? 2 * SliceMs : SliceMs);
                // The place is only right again once the window has moved there.
                for (var i = 0; i < 10 && to >= 0 && history == _history && Math.Abs(TranscriptScroll.VerticalOffset - to) > 1; i++)
                    await Frame();
                if (_older.Count == 0 && !Finding)
                    FindLater();
            }
        }
        catch (Exception ex) { App.LogCrash("RenderOlder", ex); }
    }

    bool NearTop => TranscriptScroll.VerticalOffset < 3 * TranscriptScroll.ViewportHeight;

    void WakeOlder()
    {
        if (!_waiting || !NearTop)
            return;
        _waiting = false;
        RenderOlder(_history);
    }

    // When the window has nothing better to do.
    Task Breath()
    {
        var done = new TaskCompletionSource();
        if (!_queue.TryEnqueue(DispatcherQueuePriority.Low, () => done.TrySetResult()))
            done.TrySetCanceled();
        return done.Task;
    }

    static Task Frame()
    {
        var done = new TaskCompletionSource();
        void Next(object? s, object e)
        {
            CompositionTarget.Rendering -= Next;
            done.TrySetResult();
        }
        CompositionTarget.Rendering += Next;
        return done.Task;
    }

    double _scrolledAt = -1000, _ownMove = -1, _upAt = -1000;

    void GoingUp()
    {
        if (TranscriptScroll.VerticalOffset <= 0)
            return;
        _stick = false;
        _upAt = _since.Elapsed.TotalMilliseconds;
    }

    // Puts some of the older part above what is there. What somebody is reading stays where it is: returns where that is now,
    // or -1 when the page follows the end.
    double Slice(double ms)
    {
        var clock = Stopwatch.StartNew();
        var before = TranscriptHost.ActualHeight;
        var at = TranscriptScroll.VerticalOffset;
        do
        {
            if (_bundle == null || _bundle.Children.Count >= BundleSize)
                Transcript.Children.Insert(0, _bundle = new StackPanel { Spacing = Transcript.Spacing });
            _insertAt = 0;
            try { Render(_older[^1]); }
            finally { _insertAt = -1; }
            _older.RemoveAt(_older.Count - 1);
            _drawn++;
            if (ms < 1000)
                Transcript.UpdateLayout();      // counts as part of the slice
        } while (_older.Count > 0 && clock.Elapsed.TotalMilliseconds < ms);
        TranscriptScroll.UpdateLayout();
        if (_stick)
        {
            ScrollEnd();
            return -1;
        }
        _ownMove = at + TranscriptHost.ActualHeight - before;
        TranscriptScroll.ChangeView(null, _ownMove, null, true);
        return _ownMove;
    }

    // Searching needs all of it, but not at once.
    void DrawAll()
    {
        _drawAll = _older.Count > 0;
        if (!_drawAll || !_waiting)
            return;
        _waiting = false;
        RenderOlder(_history);
    }

    bool _drawAll;

    // For tests.
    void FinishHistory()
    {
        if (_older.Count > 0)
            Slice(double.MaxValue);
    }

    // ---- answering ----

    // From this length on a message is always set in paragraphs, also when it has no other formatting.
    public const int LongAnswer = 1500;

    static Border? BubbleOf(TextBlock? text) => text?.Parent as Border ?? (text?.Parent as Panel)?.Parent as Border;

    // Takes what is finished out of the text that is still growing. Laying out a whole long answer again for every new
    // word is what made the window slow.
    static void CutLive(TextBlock live)
    {
        var text = live.Text;
        if (text.Length < LongAnswer || BubbleOf(live) is not { } bubble)
            return;
        var thought = (live.Tag as string) == "thinking";
        var at = thought ? text.LastIndexOf('\n') + 1 : Markdown.LastBreak(text);
        if (at <= 0)
            return;
        if (bubble.Child is not StackPanel parts)
        {
            bubble.Child = null;
            parts = new StackPanel { Spacing = thought ? 0 : Markdown.Gap };
            parts.Children.Add(live);
            bubble.Child = parts;
        }
        var done = text[..at].TrimEnd('\r', '\n');
        if (done.Length > 0)
            parts.Children.Insert(parts.Children.Count - 1, thought
                ? new TextBlock { Text = done, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Foreground = live.Foreground, LineHeight = live.LineHeight, FontStyle = live.FontStyle, FontSize = live.FontSize }
                : Markdown.Render(done, live.Foreground));
        live.Text = text[at..].TrimStart('\r', '\n');
    }

    // Swaps a finished plain-text reply for its formatted version (code blocks, bold, bullets).
    static void Polish(TextBlock block)
    {
        if ((block.Tag as string) == "thinking")
            return;
        if (block.Parent is StackPanel parts)       // the last piece of a long answer; the ones above are formatted already
        {
            var at = parts.Children.IndexOf(block);
            var rest = block.Text;
            parts.Children.RemoveAt(at);
            if (rest.Trim().Length > 0)
                parts.Children.Insert(at, Markdown.Render(rest, block.Foreground));
            return;
        }
        if (block.Parent is not Border border)
            return;
        var text = block.Text.Trim();
        if (text.Length == 0)
        {
            border.Visibility = Visibility.Collapsed;
            return;
        }
        if (text.Length < LongAnswer && !Markdown.LooksLikeMarkdown(text))
            return;
        try { border.Child = Markdown.Render(text, block.Foreground); }
        catch (Exception) { }
    }

    // ---- pace ----

    readonly Stopwatch _since = Stopwatch.StartNew();
    double _notBefore;

    // New text waits while the window is still busy with the last piece, so there is always time left for the person using it.
    void DrainInPace()
    {
        var start = _since.Elapsed.TotalMilliseconds;
        if (start < _notBefore || _events.IsEmpty)
            return;
        Drain();
        _notBefore = double.MaxValue;
        if (!_queue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            var now = _since.Elapsed.TotalMilliseconds;
            _notBefore = now + Math.Min(1000, 3 * (now - start));
        }))
            _notBefore = 0;
    }
}
