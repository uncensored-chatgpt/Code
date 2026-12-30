using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Controls;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

// For automatic tests only (--lag): opens a made-up chat, scrolls, types and sends, and writes down how long the window
// could not react to anybody. Never runs in the app people use.
public sealed partial class AgentPage
{
    // Knocks on the window's door all the time, from outside, and measures how long it takes to answer.
    sealed class Knocker(DispatcherQueue queue)
    {
        readonly ConcurrentQueue<double> _waits = new();
        volatile bool _stop;

        public void Start() => new Thread(() =>
        {
            using var answered = new AutoResetEvent(false);
            while (!_stop)
            {
                var clock = Stopwatch.StartNew();
                if (!queue.TryEnqueue(DispatcherQueuePriority.High, () => answered.Set()))
                    return;
                answered.WaitOne(60000);
                _waits.Enqueue(clock.Elapsed.TotalMilliseconds);
                Thread.Sleep(4);
            }
        }) { IsBackground = true }.Start();

        public void Stop() => _stop = true;

        public string Take(double seconds)
        {
            var all = new List<double>();
            while (_waits.TryDequeue(out var w))
                all.Add(w);
            var stuck = all.Where(w => w > 50).ToList();        // a person notices from about here
            return string.Create(CultureInfo.InvariantCulture,
                $"{seconds,6:0.0} s | longest freeze {all.DefaultIfEmpty().Max(),6:0} ms | freezes over 50 ms: {stuck.Count,4}, together {stuck.Sum() / 1000,5:0.0} s | busy {100 * all.Where(w => w > 8).Sum() / 1000 / Math.Max(0.1, seconds),3:0} %");
        }
    }

    public async Task TestLag(string chat)
    {
        var file = Path.Combine(UiSettings.DirectoryPath, "lag.txt");
        var knock = new Knocker(_queue);
        var clock = Stopwatch.StartNew();
        async Task Measure(string name, Func<Task> work)
        {
            knock.Take(1);
            clock.Restart();
            await work();
            await Idle();
            var seconds = clock.Elapsed.TotalSeconds;
            File.AppendAllText(file, name.PadRight(9) + knock.Take(seconds) + " | memory " + Process.GetCurrentProcess().PrivateMemorySize64 / 1048576 + " MB\n");
        }
        knock.Start();
        await Task.Delay(1500);
        await Measure("open", async () =>
        {
            OpenChat(chat);
            await Opened(chat);
            await Idle();
            File.AppendAllText(file, "first picture after " + clock.ElapsedMilliseconds + " ms\n");
            while (_older.Count > 0 && !_waiting)
                await Task.Delay(10);
        });
        File.AppendAllText(file, "blocks in the chat: " + Flat().Count() + ", height " + (int)TranscriptScroll.ExtentHeight + "\n");
        await Measure("nothing", () => Task.Delay(3000));
        await Measure("scroll", async () =>
        {
            // From the end to the beginning and back, like somebody turning the wheel quickly.
            for (var i = 0; i <= 120; i++)
            {
                var share = Math.Abs(1 - i / 60.0);
                TranscriptScroll.ChangeView(null, TranscriptScroll.ScrollableHeight * share, null, true);
                await Frame();
            }
        });
        await Measure("type", async () =>
        {
            for (var i = 0; i < 80; i++)
            {
                Prompt.Text += i % 7 == 6 ? " " : "a";
                await Task.Delay(30);
            }
            Prompt.Text = "";
        });
        await Measure("narrower", async () =>
        {
            for (var i = 0; i < 12; i++)
            {
                TranscriptHost.MaxWidth = 700 - 20 * (i % 6);
                await Frame();
            }
            TranscriptHost.MaxWidth = 980;
        });
        await Measure("answer", async () =>
        {
            _stick = true;
            TypeAndSend("Please go on with the made-up work.");
            for (var i = 0; i < 200 && !_busy; i++)
                await Task.Delay(10);
            while (_busy)
                await Task.Delay(50);
        });
        File.AppendAllText(file, "blocks in the chat: " + Flat().Count() + ", at the end: " + (TranscriptScroll.VerticalOffset >= TranscriptScroll.ScrollableHeight - 60) + "\n");
#if !OLD
        // Back through the whole chat, then the same with a search.
        await Measure("to the top", async () =>
        {
            for (var i = 0; i < 4000 && (_older.Count > 0 || TranscriptScroll.VerticalOffset > 0); i++)
            {
                TranscriptScroll.ChangeView(null, Math.Max(0, TranscriptScroll.VerticalOffset - 1500), null, true);
                await Frame();
                if (TranscriptScroll.VerticalOffset <= 0)
                    await Task.Delay(200);
            }
        });
        File.AppendAllText(file, "at the top: blocks " + Flat().Count() + ", not drawn " + _older.Count + "\n");
        OpenChat(Sessions.Items.OfType<ListViewItem>().Select(i => (string)i.Tag).First(i => i != chat && i.Contains("-a0")));
        await Task.Delay(1500);
        OpenChat(chat);
        await Opened(chat);
        await Idle();
        await Measure("search", async () =>
        {
            OpenFind("Question 3");
            await Idle();
        });
        File.AppendAllText(file, "found: " + FindCount.Text + "\n");
#endif
        knock.Stop();
        File.WriteAllText(file + ".done", "");
    }

    // --findlag: how long searching holds the window up, and exactly what it finds.
    public async Task TestFind(string chat)
    {
        var file = Path.Combine(UiSettings.DirectoryPath, "findlag.txt");
        var knock = new Knocker(_queue);
        knock.Start();
        await Task.Delay(1500);
        var other = Sessions.Items.OfType<ListViewItem>().Select(i => (string)i.Tag).First(i => i != chat && i.Contains("-a0"));
        async Task Measure(string name, Func<Task> work)
        {
            await Idle();
            knock.Take(1);
            var clock = Stopwatch.StartNew();
            await work();
            await Task.Delay(30);       // a changed search box reports a moment later
            while (Finding)
                await Task.Delay(5);
            await Idle();
            var line = name.PadRight(16) + knock.Take(clock.Elapsed.TotalSeconds) + " | " + FindCount.Text;
            var all = new System.Text.StringBuilder();
            foreach (var m in _finder.Matches)
                all.Append(m.At).Append(',').Append(m.Length).Append(',').Append(m.Piece.Text).Append('\n');
            var same = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(all.ToString())))[..10];
            var soon = _findAt < 0 ? 0 : (int)(TextFinder.Top(_finder.Matches[_findAt], TranscriptHost) - TranscriptScroll.VerticalOffset);
            await Task.Delay(300);
            var y = _findAt < 0 ? 0 : TextFinder.Top(_finder.Matches[_findAt], TranscriptHost) - TranscriptScroll.VerticalOffset;
            File.AppendAllText(file, line + " | places " + _finder.Matches.Count + " " + same + " | shown at " + soon + ", then " + (int)y + " of " + (int)TranscriptScroll.ViewportHeight + "\n");
        }
        async Task Fresh()
        {
            CloseFind();
            OpenChat(other);
            await Opened(other);
            OpenChat(chat);
            await Opened(chat);
            while (_older.Count > 0 && !_waiting)
                await Task.Delay(10);
            await Idle();
        }
        foreach (var words in new[] { "Question 3", "river", "npm", "zzz" })
        {
            await Fresh();
            await Measure(words, () => { OpenFind(words); return Task.CompletedTask; });
            await Measure("  next", () => { Step(1); return Task.CompletedTask; });
            await Measure("  back twice", () => { Step(-1); Step(-1); return Task.CompletedTask; });
        }
        await Fresh();
        await Measure("typed river", async () =>
        {
            OpenFind(null);
            foreach (var part in new[] { "r", "ri", "riv", "rive", "river" })
            {
                FindBox.Text = part;
                await Task.Delay(120);
            }
        });
        await Measure("then water", () => { FindBox.Text = "water"; return Task.CompletedTask; });
        // Steps that somebody opens by hand while the search is on have their marks too, and lose them when it is closed.
        await Fresh();
        await Measure("npm", () => { OpenFind("npm"); return Task.CompletedTask; });
        var closed = _finder.Matches.Select(m => m.Piece).Where(p => p.Group != null && !p.IsDrawn()).Distinct().ToList();
        var opened = new List<TextBlock>();
        foreach (var piece in closed.Where((_, i) => i % 10 == 0))
        {
            piece.Group!.Reveal();
            piece.Group.RowAt(piece.Step).Reveal(piece.Part);
            opened.Add(piece.Block ?? new TextBlock());
        }
        File.AppendAllText(file, "opened by hand: " + opened.Count + " of " + closed.Count + " closed ones, marked " + opened.Count(b => b.TextHighlighters.Count > 0) + "\n");
        CloseFind();
        File.AppendAllText(file, "after closing, still marked: " + opened.Count(b => b.TextHighlighters.Count > 0) + "\n");
        await Measure("closed", () => { CloseFind(); return Task.CompletedTask; });
        knock.Stop();
        File.WriteAllText(file + ".done", "");
    }

    public async Task Opened(string chat)
    {
        for (var i = 0; i < 3000 && (ChatId != chat || Transcript.Children.Count == 0); i++)
            await Task.Delay(10);
    }

    // --seen: writes down every word the chat shows, what searching finds, and whether the view stays where somebody reads.
    public async Task TestSeen(string chat)
    {
        string At(string name) => Path.Combine(UiSettings.DirectoryPath, name);
        var said = new List<string>();
        void Note(string line) => File.AppendAllText(At("seen.txt"), line + "\n");
        try
        {
            await Task.Delay(1000);
            OpenChat(chat);
            await Opened(chat);
#if !OLD
            // Reading higher up while the older part is still being filled in.
            await Frame();
            TranscriptScroll.UpdateLayout();
            var goal = TranscriptScroll.ScrollableHeight * 0.4;
            TranscriptScroll.ChangeView(null, goal, null, true);
            for (var i = 0; i < 60 && Math.Abs(TranscriptScroll.VerticalOffset - goal) > 1; i++)
                await Frame();
            await Frame();
            var mark = Flat().OfType<FrameworkElement>().First(c => c.TransformToVisual(TranscriptScroll).TransformPoint(new(0, 0)).Y > 20);
            double Y() => mark.TransformToVisual(TranscriptScroll).TransformPoint(new(0, 0)).Y;
            var y = Y();
            int left = _older.Count, frames = 0, wrong = 0;
            var off = 0.0;
            while (_older.Count > 0 && !_waiting)
            {
                await Frame();
                frames++;
                if (Math.Abs(Y() - y) > 1)
                    wrong++;
                off = Math.Max(off, Math.Abs(Y() - y));
            }
            for (var i = 0; i < 5; i++)
                await Frame();
            Note($"NEW stayed put while {left} older parts came in: {wrong} of {frames} pictures off, by at most {off:0.0}; at the end {Math.Abs(Y() - y):0.0}");
            FinishHistory();
#endif
            await Idle();
            Note("blocks " + Flat().Count() + ", height " + (int)TranscriptScroll.ExtentHeight);
            foreach (var words in new[] { "window", "water river", "server", "Question 3", "lines", "npm", "more char", "\"path\"", "zzz", "const" })
            {
                OpenFind(words);
                await Task.Delay(50);       // a changed search box reports a moment later
                while (Finding)
                    await Task.Delay(5);
                await Idle();
                Note("find " + words + ": " + FindCount.Text);
            }
            CloseFind();
            File.WriteAllText(At("seen-open.txt"), Shown());
            TranscriptScroll.ChangeView(null, TranscriptScroll.ScrollableHeight, null, true);
            await Idle();
            _stick = true;
            TypeAndSend("Please go on with the made-up work.");
            for (var i = 0; i < 300 && !_busy; i++)
                await Task.Delay(10);
            var up = false;
            while (_busy)
            {
                await Task.Delay(50);
                // Somebody turns the wheel up in the middle of the answer.
                if (!up && File.Exists(At("half")))
                {
                    up = true;
                    var to = TranscriptScroll.VerticalOffset - 900;
                    GoingUp();
                    TranscriptScroll.ChangeView(null, to, null, true);
                    await Task.Delay(1500);
                    Note("scrolled up while it writes: stays there " + (Math.Abs(TranscriptScroll.VerticalOffset - to) < 2));
                    for (var i = 0; i < 100 && !_stick; i++)
                    {
                        TranscriptScroll.ChangeView(null, TranscriptScroll.ScrollableHeight, null, true);
                        await Task.Delay(20);
                    }
                }
            }
            await Task.Delay(300);
            await Idle();
            Note("at the end after the answer: " + (TranscriptScroll.VerticalOffset >= TranscriptScroll.ScrollableHeight - 60));
            Note("END at " + (int)TranscriptScroll.VerticalOffset + " of " + (int)TranscriptScroll.ScrollableHeight + ", follows " + _stick + ", not drawn " + _older.Count + ", last up " + (int)(_since.Elapsed.TotalMilliseconds - _upAt) + " ms ago");
            File.WriteAllText(At("seen-end.txt"), Shown());
            // "Edit and resend from here" on the third message, pressed through the menu itself.
            var third = Flat().OfType<Border>().Select(b => b.Child as TextBlock).Where(b => b?.ContextFlyout is MenuFlyout).Skip(2).First()!;
            var menu = (MenuFlyout)third.ContextFlyout;
            var text = third.Text;
            menu.ShowAt(third);
            await Task.Delay(400);
            new Microsoft.UI.Xaml.Automation.Peers.MenuFlyoutItemAutomationPeer((MenuFlyoutItem)menu.Items[0]).Invoke();
            await Task.Delay(1200);
            Note("edit: the box has that message " + (Prompt.Text == text) + ", messages left " + Flat().OfType<Border>().Count(b => b.Child is TextBlock { ContextFlyout: MenuFlyout }));
        }
        catch (Exception ex) { Note("FAILED " + ex); }
        File.WriteAllText(At("seen.done"), "");
    }

    IEnumerable<UIElement> Flat() => Transcript.Children.SelectMany(c => c is StackPanel p and not Controls.ToolGroup ? p.Children.AsEnumerable() : [c]);

    string Shown()
    {
        var all = new System.Text.StringBuilder();
        void Walk(object? e)
        {
            switch (e)
            {
                case TextBlock { Visibility: Visibility.Visible } t:
                    all.Append(string.Concat(t.Inlines.Select(i => i is Microsoft.UI.Xaml.Documents.Run r ? r.Text : "\n"))).Append('\n');
                    break;
                case Controls.ToolCard c:
                    all.Append("[step " + c.VerbText + " | " + c.Target + " | failed " + c.Failed + "]\n");
                    c.DrawPart(3);
                    foreach (var t in c.DrawnParts!)
                        Walk(t);
                    break;
                case Controls.ToolGroup g:
#if OLD
                    foreach (var i in g.Items.ToList())
#else
                    g.MakeRows(double.MaxValue);
                    foreach (var i in g.Rows.ToList())
#endif
                        Walk(i);
                    break;
                case Border { Visibility: Visibility.Visible } b:
                    Walk(b.Child);
                    break;
                case Panel p:
                    foreach (var i in p.Children.ToList())
                        Walk(i);
                    break;
            }
        }
        Walk(Transcript);
        return all.ToString();
    }

    async Task Idle()
    {
        for (var i = 0; i < 2; i++)
        {
            await Frame();
            var done = new TaskCompletionSource();
            _queue.TryEnqueue(DispatcherQueuePriority.Low, () => done.SetResult());
            await done.Task;
        }
    }
}
