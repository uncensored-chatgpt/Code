using System.IO;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

// Mini-tools: the catalog (MiniToolsPage.Catalog.cs), making one (MiniToolsPage.Make.cs), buying, and the form to submit one.
// Each opened tool keeps its own view, so work goes on while another one is looked at.
public sealed partial class MiniToolsPage : UserControl
{
    // By and Site: a partner made it. The author is a link to them then.
    sealed record Own(string Id, string Name, string Glyph, string About, string By = "NoFilterGPT", string Site = "");
    static readonly Own[] Ours =
    [
        new("analyze", "Unfiltered Analyze", "\uE890", "Ask anything about a picture"),
        new("upscale", "Unfiltered Upscale", "\uE8A3", "Enlarge a picture and add real detail"),
        new("unmark", "Unfiltered Watermark Remover", "\uE75C", "Take a mark, logo or date off your own picture"),
        new("aimark", "Unfiltered AI Watermark Remover", "\uE99A", "Remove hidden AI watermarks and AI tags from a picture"),
        new("face_swap", "Unfiltered Face Swap", "\uE748", "Put a face into another picture"),
        new("face_search", "World Face Search", "\uE721", "Find where your own face appears online", "PreCheckAI", "https://precheck.ai/?utm_source=nofiltergpt"),
    ];

    readonly StackPanel _list = new() { Spacing = 10, MaxWidth = 1120, Margin = new Thickness(0, 0, 14, 24) };
    readonly ScrollViewer _scroll;
    readonly ContentControl _front = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    readonly Dictionary<string, MiniToolView> _views = [];
    MiniTools.Overview? _seen;
    string _error = "", _account = Account.Key;
    bool _loading;
    int _asked;
    readonly UiSettings _settings;

    public event Action? SignIn;
    public event Action<string, string>? UseInCode;
    // The balance in cents, or null when it is not known: for the left bar.
    public event Action<int?>? Balance;

    public MiniToolsPage(UiSettings settings)
    {
        _settings = settings;
        _scroll = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        _front.Content = _scroll;
        var page = new Grid { Padding = new Thickness(24, 16, 10, 0), Background = Res("BgBrush") };
        page.Children.Add(_front);
        Content = page;
        Account.Changed += () => DispatcherQueue.TryEnqueue(() =>
        {
            if (_account == Account.Key)
                return;
            // Somebody else, or nobody: nothing of the last account stays on the screen.
            _account = Account.Key;
            // Tools they made themselves belong to this PC, not to an account.
            foreach (var (id, view) in _views.Where(v => v.Value.Own is not { Shared: false }).ToList())
            {
                view.Stop();
                _views.Remove(id);
            }
            _seen = null;
            foreach (var folder in _pages.Where(p => p.Value.Tool.Shared).Select(p => p.Key).ToList())
                ClosePage(folder);
            if (_front.Content is not (OwnToolView { Shared: false } or MiniToolView { Own.Shared: false }))
                _front.Content = _scroll;
            Load();
        });
        SetUp();
        Paint();
    }

    static Brush Res(string key) => (Brush)Application.Current.Resources[key];
    static Style Look(string key) => (Style)Application.Current.Resources[key];
    static TextBlock Text(string text, string brush = "TextBrush", double size = 14, bool bold = false) => new()
    {
        Text = text, Foreground = Res(brush), FontSize = size, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
    };
    static Button Press(string label, string style, Action click, string name = "")
    {
        var button = new Button { Content = label, Style = Look(style), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(button, name.Length > 0 ? name : label);
        button.Click += (_, _) => click();
        return button;
    }

    public static void Browse(string path)
    {
        var url = path.StartsWith("https://", StringComparison.Ordinal) ? path : Account.Page(path);
        if (url == Account.PlansUrl)
            Account.AwaitPro();
        if (OneCopy.TestCopy)
            File.WriteAllText(Path.Combine(UiSettings.DirectoryPath, "opened-url.txt"), url);
        else
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
    }

    public async void Load()
    {
        var mine = ++_asked;
        if (!Account.SignedIn)
        {
            _seen = null;
            _error = "";
            Balance?.Invoke(null);
            Paint();
            return;
        }
        _loading = true;
        if (_seen == null)
            Paint();
        MiniTools.Overview? got = null;
        var error = "";
        try { got = await MiniTools.Load(); }
        catch (MiniTools.Refused ex) { error = ex.Message; }
        if (mine != _asked)
            return;
        _loading = false;
        _error = error;
        if (got != null)
            _seen = got;
        Paint();
        foreach (var (id, view) in _views)
            Tell(id, view);
        FreshOffer();
        if (_seen != null)
            Balance?.Invoke(_seen.Together);
    }

    // The credits window, over whatever page is open.
    bool _opening;
    public async void AddCredits(XamlRoot over)
    {
        if (_opening || _buying)
            return;
        _opening = true;
        try
        {
            var account = Account.Key;
            var why = "Credits cannot be bought right now. Please try again later.";
            // The website can take a few seconds. Then the window shows straight away and says so, or it looks like nothing happened.
            var loading = MiniTools.Load();
            ContentDialog? wait = null;
            Windows.Foundation.IAsyncOperation<ContentDialogResult>? waiting = null;
            bool hiding = false, gaveUp = false;
            if (await Task.WhenAny(loading, Task.Delay(400)) != loading)
            {
                wait = new ContentDialog
                {
                    Title = "Add credits", CloseButtonText = "Close", XamlRoot = over,
                    Content = new StackPanel { Spacing = 12, Width = 400, Children = { new ProgressRing { IsActive = true, Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Left }, Text("Getting your balance", "SoftBrush") } },
                };
                wait.Closed += (_, _) => gaveUp = !hiding;
                waiting = wait.ShowAsync();
            }
            try
            {
                var got = await loading;
                if (account != Account.Key)
                    return;
                _seen = got;
                Balance?.Invoke(got.Together);
            }
            catch (MiniTools.Refused ex)
            {
                _seen = null;
                why = ex.Message;
            }
            catch (Exception ex)
            {
                // An answer this app cannot read. Never nothing at all: they get the general line, the log gets the reason.
                _seen = null;
                ProblemLog.Write("add_credits", "", "", ex.ToString());
            }
            if (wait != null)
            {
                if (gaveUp)
                    return;
                hiding = true;
                wait.Hide();
                await waiting!;
            }
            if (_seen?.Packs.TryGetValue("balance", out var packs) == true && packs.Count > 0)
                Buy("balance", over);
            else
                await new ContentDialog { Title = "Add credits", Content = Text(why, "SoftBrush"), CloseButtonText = "Close", XamlRoot = over }.ShowAsync();
        }
        catch (Exception ex) { ProblemLog.Write("add_credits", "", "", ex.ToString()); }      // another window of the app is open already
        finally { _opening = false; }
    }

    // What is left today, for a view that is open.
    void Tell(string id, MiniToolView view)
    {
        if (_seen != null || id == "analyze")
            view.Update(_seen?.Pro == true, Find(id), _seen?.Balance, CanTopUp(id));
    }

    // Analyze counts as reading pictures, and the user's own model helps out. So it is there for everybody, always.
    MiniTools.Tool? Find(string id)
    {
        if (id != "analyze")
            return _seen?.Tools.FirstOrDefault(t => t.Id == id);
        var share = _seen?.Limits.FirstOrDefault(l => l.Id == "upload");
        return new(id, share?.Used ?? 0, share?.Limit ?? 0, share?.NoLimit == true, share?.Credits, false, true, "");
    }

    // ------------------------------------------------------------------ topping up

    // Analyze counts as reading pictures, "upload" at the server.
    static string Feature(string id) => id == "analyze" ? "upload" : id;
    bool CanTopUp(string id) => _seen?.Packs.GetValueOrDefault(Feature(id)) is { Count: > 0 } && Find(id) is { NoLimit: false };
    // Nothing left today, and nothing bought.
    public static bool Out(MiniTools.Tool? t) => t is { NoLimit: false } && (t.Id == "analyze" ? t.Used >= t.Limit && t.Credits is not > 0 : !t.Available);

    // From anywhere in the app, over whatever page is open.
    public async void TopUp(string id, XamlRoot over)
    {
        if (_opening || _buying)
            return;
        _opening = true;
        try
        {
            var account = Account.Key;
            var got = await MiniTools.Load();
            if (account != Account.Key)
                return;
            _seen = got;
            if (CanTopUp(id))
                Buy(id, over);
        }
        catch (Exception) { }       // no connection, or another window of the app is open already
        finally { _opening = false; }
    }

    MiniToolView Open(string id, MiniTools.Service? service = null, bool trying = false)
    {
        // A service that changed since (another price, or approved now) gets a new view, unless it is at work.
        if (_views.TryGetValue(id, out var view) && !view.Working && (view.Service?.PriceCents != service?.PriceCents || view.Trying != trying))
        {
            _views.Remove(id);
            view = null;
        }
        if (view == null)
        {
            var own = Ours.FirstOrDefault(o => o.Id == id);
            _views[id] = view = new MiniToolView(id, service?.Name ?? own?.Name ?? id, service?.About ?? own?.About ?? "", service, trying, by: own?.By ?? "", site: own?.Site ?? "");
            view.Back += () =>
            {
                _front.Content = _scroll;
                Load();
            };
            view.Finished += Load;
            view.Buy += what => Buy(what);
            view.UseInCode += (file, text) => UseInCode?.Invoke(file, text);
            if (!trying)
                view.ShowChat(service is { Example.Length: > 0 } ? service.Example : Example(id, service?.Name ?? own?.Name ?? "", service?.Input ?? ""), words => AskInCode(id, words));
        }
        Tell(id, view);
        _front.Content = view;
        return view;
    }

    public static string Left(MiniTools.Tool t)
    {
        var bought = t.Credits is > 0 ? t.Credits + " extra left" : "";
        if (t.Id == "analyze" && !t.NoLimit && t.Used >= t.Limit && bought.Length == 0)
            return t.Limit > 0 ? "Used up today, now with your chosen model" : "With your chosen model";
        if (t.Id == "face_search")
            return t.Free ? "First search free" + (bought.Length > 0 ? " · " + bought : "") : bought.Length > 0 ? bought : "Top up to search";
        var today = t.NoLimit ? (t.Used > 0 ? t.Used + " today · no limit" : "No limit") : t.Limit == 0 ? (bought.Length > 0 ? "" : t.Available ? "From your free credit" : "With Pro") : Math.Min(t.Used, t.Limit) + " of " + t.Limit + " used today";
        // Used up today with nothing bought, and still open: the free starting credit pays for the next one.
        if (!t.NoLimit && t.Limit > 0 && t.Used >= t.Limit && bought.Length == 0 && t.Available)
            bought = "more from your free credit";
        return today + (today.Length > 0 && bought.Length > 0 ? " · " : "") + bought;
    }

    static readonly GridLength Star = new(1, GridUnitType.Star), Fit = GridLength.Auto;
    static Grid Columns(params GridLength[] widths)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        foreach (var w in widths)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        return grid;
    }
    static void Put(Grid grid, int column, FrameworkElement what)
    {
        Grid.SetColumn(what, column);
        grid.Children.Add(what);
    }

    // The account's limits in one place: the plan, the cloud models, and what the website counts for pictures.
    static Border Limits(MiniTools.Overview seen)
    {
        var cells = new List<(string Name, string Value, double Share)>
        {
            ("Plan", seen.Pro ? "Pro" : "Free", -1),
            ("Cloud models", !seen.Pro ? "With Pro" : Account.Limited ? Account.UsedPercent + "% used today" : "No daily limit", seen.Pro && Account.Limited ? Account.UsedShare : -1),
        };
        foreach (var l in seen.Limits)
            cells.Add((l.Id switch { "generate" => "Pictures made", "edit" => "Pictures edited", "upload" => "Pictures read", _ => l.Id },
                (l.NoLimit ? (l.Used > 0 ? l.Used + " today" : "No limit") : l.Limit == 0 ? "With Pro" : Math.Min(l.Used, l.Limit) + " of " + l.Limit + " today") + (l.Credits > 0 ? " + " + l.Credits + " bought" : ""),
                l.NoLimit || l.Limit == 0 ? -1 : (double)l.Used / l.Limit));
        var grid = Columns(cells.Select(_ => Star).ToArray());
        for (var i = 0; i < cells.Count; i++)
        {
            var (name, value, share) = cells[i];
            var cell = new StackPanel { Spacing = 3 };
            cell.Children.Add(Text(name, "MutedBrush", 12.5));
            cell.Children.Add(Text(value, size: 13.5, bold: true));
            if (share >= 0)
                cell.Children.Add(Named(new ProgressBar { Value = Math.Min(100, share * 100), Foreground = Res("AccentBrush"), Margin = new Thickness(0, 3, 0, 0) }, name + " used"));
            Put(grid, i, cell);
        }
        var box = new StackPanel { Spacing = 10 };
        box.Children.Add(Text("Your NoFilterGPT account today", bold: true));
        box.Children.Add(grid);
        return new Border { Style = Look("StatCard"), Padding = new Thickness(16, 12, 16, 14), Child = box };
    }

    static string Price(MiniTools.Service s) => s.PriceCents == 0 ? "Free" : MiniTools.Money(s.PriceCents) + (s.Shared ? " once" : " each");

    static TextBlock Head(string text)
    {
        var head = Text(text, "SoftBrush", 14, true);
        head.Margin = new Thickness(0, 12, 0, 0);
        return head;
    }

    Border Waiting(MiniTools.Service s)
    {
        var box = new StackPanel { Spacing = 6 };
        if (s.HasThumb)
        {
            var cover = Cover(s.Id, "\uE943", () => FromServer(s.Id), 104);
            (cover.Width, cover.HorizontalAlignment) = (220, HorizontalAlignment.Left);
            box.Children.Add(cover);
        }
        box.Children.Add(Text(s.Name + " · " + Price(s), bold: true));
        if (s.Author.Length > 0)
            box.Children.Add(Text("by " + s.Author, "AccentBrush", 12.5));
        box.Children.Add(Text(s.About, "SoftBrush"));
        if (s.Example.Length > 0)
            box.Children.Add(Text("In chat: " + s.Example, "SoftBrush", 12.5));
        box.Children.Add(Text((s.Shared ? s.Kind == "page" ? "Runs in the app, with a page of its own" : "Runs in the app" : s.Url) + (s.UsesAi ? " · asks the AI" : "") + (s.From.Length > 0 ? " · from " + s.From : ""), "MutedBrush", 12.5));
        if (s.Replaces.Length > 0)
            box.Children.Add(Text("A new version of " + (_seen?.Services.FirstOrDefault(o => o.Id == s.Replaces)?.Name ?? "a tool on the list") + ".", "OkBrush", 12.5));
        var row = new Controls.WrapRow { Margin = new Thickness(0, 4, 0, 0) };
        if (s.Status == "live")
        {
            // On the list already, and somebody reported it.
            var said = Text("Reported " + (s.Reports == 1 ? "once" : s.Reports + " times"), "AccentBrush", 13);
            box.Children.Add(said);
            _ = Say();
            async Task Say()
            {
                try { said.Text += ": " + string.Join(" · ", (await MiniTools.Reports(s)).Select(w => "\u201C" + w + "\u201D")); }
                catch (MiniTools.Refused) { }
            }
            row.Children.Add(Press("It can stay", "PrimaryButton", () => Decide(s, "fine"), s.Name + " can stay"));
            row.Children.Add(TakeOff(s));
        }
        else
        {
            row.Children.Add(Press("Approve", "PrimaryButton", () => Decide(s, "approve"), "Approve " + s.Name));
            row.Children.Add(Press("Decline", "QuietButton", () => Decline(s), "Decline " + s.Name));
        }
        row.Children.Add(Press("Try it", "QuietButton", () =>
        {
            if (s.Shared)
                OpenShared(s, trying: true);
            else
                Open(s.Id, s, trying: true);
        }, "Try " + s.Name));
        if (s.Shared)
            row.Children.Add(Press("Look at the code", "QuietButton", () => ShowCode(s), "Look at the code of " + s.Name));
        box.Children.Add(row);
        return new Border { Style = Look("StatCard"), Padding = new Thickness(16, 12, 16, 12), Child = box };
    }

    Button TakeOff(MiniTools.Service s, Action? after = null) => Press("Take off", "QuietButton", async () =>
    {
        var sure = new ContentDialog
        {
            Title = "Take " + s.Name + " off the list?", Content = Text((!s.Shared ? "" : s.Mine || _seen?.Owner != true ? "People who have it keep it. " : "Nobody can load it any more, also those who bought it. ") + "To bring it back it has to be sent again.", "SoftBrush"),
            PrimaryButtonText = "Take it off", CloseButtonText = "Keep it", XamlRoot = XamlRoot,
        };
        if (await sure.ShowAsync() == ContentDialogResult.Primary)
            Decide(s, "off", after: after);
    }, "Take off " + s.Name);

    async void Decide(MiniTools.Service s, string what, string why = "", Action? after = null)
    {
        try { await MiniTools.Decide(s, what, why); }
        catch (MiniTools.Refused ex)
        {
            _error = ex.Message;
            Paint();
            return;
        }
        if (_views.Remove(s.Id, out var view))
            view.Stop();
        Load();
        after?.Invoke();
    }

    // ------------------------------------------------------------------ buying

    int Has(string id) => id == "balance" ? _seen?.Balance ?? 0 : Find(id)?.Credits ?? 0;
    bool _buying;

    // Paying happens on the payment page in the browser. This window looks now and then and closes once it arrived.
    async void Buy(string feature, XamlRoot? over = null)
    {
        if (_buying || _seen == null || !_seen.Packs.TryGetValue(Feature(feature), out var packs) || packs.Count == 0)
            return;
        _buying = true;
        try
        {
            var title = Ours.FirstOrDefault(o => o.Id == feature)?.Name ?? "";
            string Uses(int n) => n + (feature switch { "analyze" => " picture readings", "upscale" => " upscales", "unmark" => " watermarks removed", "aimark" => " AI watermarks removed", "face_swap" => " face swaps", "face_search" => " face searches", _ => " uses" });
            var money = feature == "balance";
            var body = new StackPanel { Spacing = 14, Width = 440 };

            // What they have now: a card with the amount, and the free credit beside it.
            var sum = new StackPanel { Spacing = 4 };
            sum.Children.Add(Text(money ? "Your balance" : "Extra " + Uses(0)[2..] + " you have", "MutedBrush", 13));
            var amount = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            amount.Children.Add(new TextBlock { Text = money ? MiniTools.Money(Has(feature)) : Has(feature).ToString(), FontSize = 30, FontWeight = FontWeights.SemiBold, Foreground = Res("TextBrush") });
            if (money && _seen.Gift > 0)
                amount.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Windows.UI.Color.FromArgb(38, 74, 222, 128)), CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 3, 10, 4),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = "+ " + MiniTools.Money(_seen.Gift) + " free from us", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Res("OkBrush") },
                });
            sum.Children.Add(amount);
            if (money && _seen.Gift > 0)
                sum.Children.Add(Text("The free credit is used first: for Alternative Cloud models, and for our mini-tools once their daily uses run out.", "SoftBrush", 13));
            body.Children.Add(new Border
            {
                Background = Res("FieldBrush"), BorderBrush = Res("LineBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16, 14, 16, 14), Child = sum,
            });
            body.Children.Add(Text(money
                ? "Credits pay for Alternative Cloud models" + (_seen.Pro ? "" : " (with Pro)") + ", tools from other users, and Cinematic videos on the website. They never expire."
                : "Used only after your free daily uses run out. They last a year.", "SoftBrush", 13));

            // The amounts, as tiles to pick from; one button pays for the picked one.
            body.Children.Add(Text(money ? "Choose an amount" : "Choose a pack", "TextBrush", 14, bold: true));
            var columns = packs.Count <= 2 ? packs.Count : 3;
            var tiles = new Grid { ColumnSpacing = 8, RowSpacing = 8 };
            for (var c = 0; c < columns; c++)
                tiles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (var r = 0; r < (packs.Count + columns - 1) / columns; r++)
                tiles.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var picked = 0;
            var pay = new Button { Style = Look("PrimaryButton"), HorizontalAlignment = HorizontalAlignment.Stretch, Height = 44 };
            var buttons = new List<Button>();
            string PayText(int i) => money ? "Add " + MiniTools.Money(packs[i].Count) : "Buy " + Uses(packs[i].Count) + " for " + MiniTools.Money(packs[i].Cents);
            void Show()
            {
                for (var i = 0; i < buttons.Count; i++)
                {
                    buttons[i].BorderBrush = Res(i == picked ? "AccentBrush" : "LineBrush");
                    buttons[i].BorderThickness = new Thickness(i == picked ? 2 : 1);
                }
                pay.Content = PayText(picked);
                AutomationProperties.SetName(pay, PayText(picked));
            }
            foreach (var (pack, i) in packs.Select((p, i) => (p, i)))
            {
                var face = new StackPanel { Spacing = 2, HorizontalAlignment = HorizontalAlignment.Center };
                face.Children.Add(new TextBlock { Text = money ? (pack.Count % 100 == 0 ? "$" + pack.Count / 100 : MiniTools.Money(pack.Count)) : pack.Count.ToString(), FontSize = 20, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Res("TextBrush") });
                if (!money)
                    face.Children.Add(new TextBlock { Text = MiniTools.Money(pack.Cents) + " · " + MiniTools.Money((int)Math.Ceiling(pack.Cents / (double)pack.Count)) + " each", FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Res("MutedBrush") });
                var tile = Hand.On(new Button
                {
                    Content = face, Style = Look("QuietButton"), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
                    MinHeight = money ? 56 : 64, Background = Res("FieldBrush"), CornerRadius = new CornerRadius(10),
                });
                AutomationProperties.SetName(tile, money ? MiniTools.Money(pack.Count) : Uses(pack.Count) + " for " + MiniTools.Money(pack.Cents));
                var at = i;
                tile.Click += (_, _) => { picked = at; Show(); };
                Grid.SetRow(tile, i / columns);
                Grid.SetColumn(tile, i % columns);
                tiles.Children.Add(tile);
                buttons.Add(tile);
            }
            body.Children.Add(tiles);
            var note = Text("", "MutedBrush", 13);
            pay.Click += async (_, _) =>
            {
                note.Text = "Opening the payment page…";
                pay.IsEnabled = false;
                try
                {
                    Browse(await MiniTools.Checkout(Feature(feature), picked));
                    note.Text = "Finish paying in your browser. This window closes by itself when it's done.";
                }
                catch (MiniTools.Refused ex) { note.Text = ex.Message; }
                finally { pay.IsEnabled = true; }
            };
            Show();
            body.Children.Add(Hand.On(pay));
            var secure = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
            secure.Children.Add(new FontIcon { Glyph = "\uE72E", FontSize = 12, Foreground = Res("MutedBrush") });
            secure.Children.Add(Text("Secure checkout by Stripe, in your browser", "MutedBrush", 12));
            body.Children.Add(secure);
            body.Children.Add(note);
            var dialog = new ContentDialog { Title = feature == "balance" ? "Add credits" : "Top up " + title, Content = body, CloseButtonText = "Close", XamlRoot = over ?? XamlRoot };
            var had = Has(feature);
            var account = _account;
            var open = true;
            dialog.Closed += (_, _) => open = false;
            async Task Watch()
            {
                while (open)
                {
                    await Task.Delay(4000);
                    if (!open || _account != account)
                        break;
                    try { _seen = await MiniTools.Load(); }
                    catch (MiniTools.Refused) { continue; }
                    if (Has(feature) > had)
                        break;
                }
                if (open)
                    dialog.Hide();
            }
            var watch = Watch();
            await dialog.ShowAsync();
            Load();
            await watch;
        }
        catch (Exception ex) { ProblemLog.Write("buy_" + feature, "", "", ex.ToString()); }
        finally { _buying = false; }
    }

    // ------------------------------------------------------------------ small helpers

    static T Named<T>(T box, string name) where T : FrameworkElement
    {
        AutomationProperties.SetName(box, name);
        return box;
    }

    static TextBox Code(string text, string name) => Named(new TextBox
    {
        Text = text, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontFamily = (FontFamily)Application.Current.Resources["MonoFont"], FontSize = 12,
    }, name);

    // For automatic tests: "form", or "<tool or service name>;<picture>;<picture>;<text>"
    public async Task Test(string what)
    {
        for (var i = 0; i < 60 && _seen == null && _error.Length == 0 && Account.SignedIn; i++)
            await Task.Delay(250);
        if (what.StartsWith("find;", StringComparison.Ordinal))
        {
            _find.Text = what[5..];
            return;
        }
        if (what == "make")
        {
            ShowMaker();
            return;
        }
        if (what.StartsWith("mine;", StringComparison.Ordinal))
        {
            var mine = what.Split(';');
            if (MyTools.All().FirstOrDefault(t => t.Name == mine[1]) is { } tool)
            {
                OpenMine(tool.Folder);
                if (_front.Content is MiniToolView shown)
                    await shown.Fill(mine.Skip(2).ToArray());
            }
            return;
        }
        if (what.StartsWith("card;", StringComparison.Ordinal))
        {
            if (MyTools.All().FirstOrDefault(t => t.Name == what[5..]) is { } own)
                ChangeCard(own, null);
            return;
        }
        if (what == "form")
        {
            ShowShare();
            return;
        }
        if (what == "earn")
        {
            ShowEarnings();
            return;
        }
        if (what.StartsWith("share;", StringComparison.Ordinal))
        {
            if (MyTools.All().FirstOrDefault(t => t.Name == what[6..]) is { } own)
                Share(own);
            return;
        }
        var parts = what.Split(';');
        var service = _seen?.Services.FirstOrDefault(s => s.Name == parts[0]);
        if (service is { Shared: true })
        {
            OpenShared(service);
            for (var i = 0; i < 40 && !ReferenceEquals(_front.Content, _views.GetValueOrDefault(service.Id)); i++)
                await Task.Delay(100);
            if (_front.Content is MiniToolView got)
                await got.Fill(parts.Skip(1).ToArray());
            return;
        }
        await Open(service?.Id ?? parts[0], service).Fill(parts.Skip(1).ToArray());
    }
}
