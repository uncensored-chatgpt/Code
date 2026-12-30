using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using NoFilterGPT.Code.Services;
using Windows.Storage.Streams;

namespace NoFilterGPT.Code.Views;

// The catalog: a card with a picture for every mini-tool, with who made it, a search, and three shelves.
public sealed partial class MiniToolsPage
{
    // Shelf: "ours", "mine" or "users".
    sealed record Entry(string Id, string Name, string About, string Author, string Shelf, string Glyph, string Right, bool Dim, bool InChat, Action Open, Func<Task<ImageSource?>>? Picture, MiniTools.Service? Service = null, string Site = "");

    readonly StackPanel _above = new() { Spacing = 10 }, _below = new() { Spacing = 10 }, _nothing = new() { Spacing = 10, Visibility = Visibility.Collapsed };
    readonly Controls.CardGrid _cards = new();
    readonly TextBox _find = Named(new TextBox { PlaceholderText = "Search tools, or who made them", MinWidth = 200 }, "Search tools");
    readonly List<(string Shelf, ToggleButton Button)> _shelves = [];
    readonly Dictionary<string, Task<ImageSource?>> _pictures = [];
    string _shelf = "";

    // The parts stay, only what is in them changes, so the search box keeps what is typed when the list loads again.
    void SetUp()
    {
        var row = new StackPanel { Spacing = 8, Margin = new Thickness(0, 6, 0, 0) };
        row.Children.Add(_find);
        var shelves = new Controls.WrapRow();
        foreach (var (shelf, label) in new[] { ("", "All"), ("fav", "\u2665 Favourites"), ("recent", "Recently used"), ("ours", "NoFilterGPT"), ("mine", "Made by you"), ("users", "From users") })
        {
            var chip = Named(new ToggleButton { Content = label, IsChecked = shelf == _shelf, CornerRadius = new CornerRadius(16), Padding = new Thickness(12, 5, 12, 6) }, "Show " + label);
            foreach (var state in new[] { "", "PointerOver", "Pressed" })
                chip.Resources["ToggleButtonForegroundChecked" + state] = Res("TextBrush");
            chip.Click += (_, _) =>
            {
                _shelf = shelf;
                foreach (var (s, b) in _shelves)
                    b.IsChecked = s == _shelf;
                FillCards();
            };
            _shelves.Add((shelf, chip));
            shelves.Children.Add(chip);
        }
        row.Children.Add(shelves);
        _find.TextChanged += (_, _) => FillCards();
        foreach (var part in new FrameworkElement[] { _above, row, _cards, _nothing, _below })
            _list.Children.Add(part);
    }

    void Paint()
    {
        _above.Children.Clear();
        _below.Children.Clear();
        var top = Columns(Star, Fit, Fit, Fit);
        var title = new StackPanel { Spacing = 2 };
        title.Children.Add(Text("Mini-tools", size: 20, bold: true));
        title.Children.Add(Text(_seen is { Balance: { } cents } ? "Your balance: " + MiniTools.Money(cents) + (_seen.Gift > 0 ? ", plus " + MiniTools.Money(_seen.Gift) + " free from us for tools and Mistral 5 Nano" : "") : _loading ? "Loading" : "Small tools from NoFilterGPT and its users", "MutedBrush"));
        Put(top, 0, title);
        if (_seen != null)
            Put(top, 1, Press("Add credits", "QuietButton", () => Buy("balance")));
        if (_seen is { CanSubmit: true } or { Mine.Count: > 0 })
            Put(top, 2, Press("My tools", "QuietButton", ShowEarnings, "My tools"));
        Put(top, 3, Press("Make a tool", "PrimaryButton", ShowMaker));
        _above.Children.Add(top);

        void Tell(string text, string button, Action click, string name = "")
        {
            var row = Columns(Star, Fit);
            Put(row, 0, Text(text, "SoftBrush"));
            Put(row, 1, Press(button, "PrimaryButton", click, name));
            _above.Children.Add(new Border { Style = Look("StatCard"), Padding = new Thickness(16, 12, 12, 12), Child = row });
        }
        if (!Account.SignedIn)
            Tell("Sign in with your NoFilterGPT account to use ours and the ones from users.", "Sign in", () => SignIn?.Invoke(), "Sign in to use mini-tools");
        if (_error.Length > 0)
            Tell(_error, Offline.On ? "Go online" : "Try again", () =>
            {
                if (Offline.On)
                    Offline.Switch(false);
                Load();
            });
        if (_seen != null)
            _above.Children.Add(Limits(_seen));
        _above.Children.Add(Text("Switch on \u201CIn chat\u201D and you can ask Code for a tool in your own words. It asks you first when something costs money or needs your word.", "MutedBrush", 12.5));

        FillCards();

        if (_seen == null)
            return;
        if (_seen.Waiting.Count > 0)
        {
            _below.Children.Add(Head("Waiting for you to decide"));
            foreach (var s in _seen.Waiting)
                _below.Children.Add(Waiting(s));
        }
    }

    List<Entry> Entries()
    {
        var all = new List<Entry>();
        foreach (var own in Ours)
        {
            // Without an answer from the server there is nothing to open. Face search only shows once the server says so.
            if (Find(own.Id) is { } tool)
                all.Add(new(own.Id, own.Name, own.About, own.By, "ours", own.Glyph, Left(tool), !tool.Available, true, () => Open(own.Id), null, Site: own.Site));
        }
        foreach (var tool in MyTools.All())
        {
            var waiting = tool.Problem.Length > 0 || MyTools.Untouched(tool);
            all.Add(new(tool.Id, tool.Name, tool.About, tool.Author.Length > 0 ? tool.Author : "you", "mine", tool.Page ? "\uE7C3" : "\uE943", waiting ? "Not ready yet" : Shared(tool) switch { { Status: "live" } => "Shared with others", { } => "Waiting for approval", _ => "Free, on your PC" }, waiting,
                !tool.Page && !waiting, () => OpenMine(tool.Folder), MyTools.Thumb(tool.Folder) is { } file ? () => FromFile(file) : null));
        }
        foreach (var s in _seen?.Services ?? [])
            if (s.Shared)
                all.Add(new(s.Id, s.Name, s.About, s.Author.Length > 0 ? s.Author : s.Mine ? "you" : "a user", "users", s.Kind == "page" ? "\uE7C3" : "\uE943", s.Mine ? "Shared by you" : s.Has ? "Yours" : Price(s), false,
                    (s.Has || s.Mine) && SharedTools.Installed(s) is { Page: false }, () => OpenShared(s), s.HasThumb ? () => FromServer(s.Id) : null, s));
            else
                all.Add(new(s.Id, s.Name, s.About, s.Author.Length > 0 ? s.Author : s.Mine ? "you" : "a user", "users", "\uE943",
                Price(s) + (s.UsedToday > 0 ? " · " + s.UsedToday + " today" + (s.SpentToday > 0 ? ", " + MiniTools.Money(s.SpentToday) : "") : ""), false, true, () => Open(s.Id, s), s.HasThumb ? () => FromServer(s.Id) : null, s));
        return all;
    }

    void FillCards()
    {
        _cards.Children.Clear();
        _nothing.Children.Clear();
        var all = Entries();
        var words = _find.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool OnShelf(Entry e) => _shelf switch
        {
            "" => true,
            "fav" => _settings.Favourites.Contains(e.Id),
            "recent" => _settings.ToolUsedAt.ContainsKey(e.Id),
            _ => e.Shelf == _shelf,
        };
        var shown = all.Where(e => OnShelf(e) && words.All(w => (e.Name + " " + e.About + " " + e.Author).Contains(w, StringComparison.CurrentCultureIgnoreCase))).ToList();
        if (_shelf == "recent")
            shown = shown.OrderByDescending(e => _settings.ToolUsedAt[e.Id]).Take(12).ToList();
        // The user's own tool is there once, unless they look at what users offer.
        if (_shelf.Length == 0)
            shown.RemoveAll(e => e.Service is { Mine: true, Shared: true } s && _settings.SharedAs.Any(p => p.Value == s.Id && MyTools.Has(p.Key)));
        foreach (var entry in shown)
            _cards.Children.Add(Card(entry));
        _nothing.Visibility = shown.Count == 0 && !(_loading && _seen == null) && (Account.SignedIn || words.Length > 0 || _shelf == "mine") ? Visibility.Visible : Visibility.Collapsed;
        if (_nothing.Visibility == Visibility.Collapsed)
            return;
        if (_shelf is "fav" or "recent" && words.Length == 0)
        {
            _nothing.Children.Add(Text(_shelf == "fav" ? "No favourites yet. Press the heart on a tool to keep it here." : "Tools you open show up here.", "SoftBrush"));
            return;
        }
        _nothing.Children.Add(Text(words.Length > 0 ? "No tool like that yet. Code can build it for you." : _shelf == "users" ? "No tools from users yet." : "Nothing here yet. Say what you need, and Code builds it.", "SoftBrush"));
        if (_shelf != "users" || words.Length > 0)
        {
            var make = Press("Make it", "PrimaryButton", () =>
            {
                if (_find.Text.Trim().Length > 0)
                    _wish = _wish with { What = _find.Text.Trim() };
                ShowMaker();
            });
            make.HorizontalAlignment = HorizontalAlignment.Left;
            _nothing.Children.Add(make);
        }
    }

    // ------------------------------------------------------------------ one card

    static readonly (byte R, byte G, byte B)[] Tints = [(255, 56, 96), (124, 58, 237), (14, 116, 144), (180, 83, 9), (21, 128, 61), (190, 24, 93), (29, 78, 216)];

    // A picture, or a colored field with the tool's sign when it has none.
    Grid Cover(string id, string glyph, Func<Task<ImageSource?>>? picture, double height)
    {
        var sum = 0;
        foreach (var c in id)
            sum = sum * 31 + c & 0xFFFF;
        // Ours stand next to each other, so each gets its own color. The others get one from their id.
        var place = Array.FindIndex(Ours, o => o.Id == id);
        var (r, g, b) = Tints[(place >= 0 ? place : sum) % Tints.Length];
        var cover = new Grid
        {
            Height = height,
            Background = new LinearGradientBrush
            {
                StartPoint = new(0, 0), EndPoint = new(1, 1),
                GradientStops = { new GradientStop { Color = Windows.UI.Color.FromArgb(255, r, g, b), Offset = 0 }, new GradientStop { Color = Windows.UI.Color.FromArgb(255, (byte)(r / 4), (byte)(g / 4), (byte)(b / 4)), Offset = 1 } },
            },
        };
        cover.Children.Add(new FontIcon { Glyph = glyph, FontSize = height / 3, Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(235, 255, 255, 255)) });
        if (picture != null)
            _ = Fill();
        return cover;

        async Task Fill()
        {
            try
            {
                if (await picture!() is { } source)
                    cover.Children.Add(new Image { Source = source, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            }
            catch (Exception) { }       // then the colored field stays
        }
    }

    // The heart on the picture: keeps the tool on the Favourites shelf.
    Button Heart(Entry e)
    {
        var on = _settings.Favourites.Contains(e.Id);
        var icon = new FontIcon { Glyph = on ? "\uEB52" : "\uEB51", FontSize = 14, Foreground = on ? Res("AccentBrush") : new SolidColorBrush(Microsoft.UI.Colors.White) };
        var heart = Hand.On(new Button
        {
            Content = icon, Width = 32, Height = 32, Padding = new Thickness(0), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(0),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(140, 0, 0, 0)), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 8, 8, 0),
        });
        void Say() => AutomationProperties.SetName(heart, (on ? "Remove " : "Add ") + e.Name + (on ? " from favourites" : " to favourites"));
        Say();
        ToolTipService.SetToolTip(heart, on ? "In your favourites" : "Add to favourites");
        heart.Click += (_, _) =>
        {
            on = !on;
            if (on) _settings.Favourites.Add(e.Id); else _settings.Favourites.Remove(e.Id);
            _settings.Save();
            icon.Glyph = on ? "\uEB52" : "\uEB51";
            icon.Foreground = on ? Res("AccentBrush") : new SolidColorBrush(Microsoft.UI.Colors.White);
            ToolTipService.SetToolTip(heart, on ? "In your favourites" : "Add to favourites");
            Say();
            if (_shelf == "fav")
                FillCards();
        };
        return heart;
    }

    Border Card(Entry e)
    {
        var words = new StackPanel { Spacing = 2, Margin = new Thickness(12, 10, 12, 4) };
        TextBlock Title()
        {
            var title = Text(e.Name, size: 14, bold: true);
            (title.MaxLines, title.TextTrimming) = (2, TextTrimming.CharacterEllipsis);
            return title;
        }
        var name = Title();
        var by = Text("by " + e.Author, "AccentBrush", 12);
        (by.MaxLines, by.TextTrimming) = (1, TextTrimming.CharacterEllipsis);
        by.Opacity = e.Site.Length > 0 ? 0 : 1;     // then the link below is in its place
        var about = Text(e.About, "MutedBrush", 12.5);
        (about.MaxLines, about.TextTrimming, about.Margin) = (2, TextTrimming.CharacterEllipsis, new Thickness(0, 3, 0, 0));
        words.Children.Add(name);
        words.Children.Add(by);
        words.Children.Add(about);
        var face = new StackPanel();
        face.Children.Add(Cover(e.Id, e.Glyph, e.Picture, 104));
        face.Children.Add(words);
        var open = Named(new Button
        {
            Content = face, Padding = new Thickness(0), BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(8, 8, 0, 0), Background = Res("CardBrush"),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top,
        }, e.Name + " by " + e.Author + ", " + e.Right);
        open.Click += (_, _) =>
        {
            _settings.ToolUsedAt[e.Id] = DateTime.UtcNow;
            foreach (var old in _settings.ToolUsedAt.OrderByDescending(p => p.Value).Skip(30).Select(p => p.Key).ToList())
                _settings.ToolUsedAt.Remove(old);
            _settings.Save();
            e.Open();
        };
        ToolTipService.SetToolTip(open, e.About);

        var foot = Columns(Star, Fit, Fit);
        foot.ColumnSpacing = 6;
        foot.Margin = new Thickness(12, 0, 10, 4);
        foot.MinHeight = 40;
        if (e.Shelf == "ours" && CanTopUp(e.Id) && Out(Find(e.Id)))
        {
            var top = Press("Top up", "PrimaryButton", () => Buy(e.Id), "Top up " + e.Name);
            top.HorizontalAlignment = HorizontalAlignment.Left;
            top.Padding = new Thickness(10, 4, 10, 5);
            top.FontSize = 12;
            ToolTipService.SetToolTip(top, e.Right);
            Put(foot, 0, top);
        }
        else
            Put(foot, 0, Text(e.Right, e.Dim ? "AccentBrush" : "MutedBrush", 12));
        if (e.InChat)
        {
            Put(foot, 1, Text("In chat", "SoftBrush", 12));
            Put(foot, 2, ChatSwitch(e.Id, e.Name));
        }
        var card = new Grid();
        card.RowDefinitions.Add(new RowDefinition { Height = Star });
        card.RowDefinitions.Add(new RowDefinition { Height = Fit });
        card.RowDefinitions.Add(new RowDefinition { Height = Fit });
        card.Children.Add(open);
        card.Children.Add(Heart(e));
        if (e.Site.Length > 0)
        {
            // A link inside a button cannot be reached with the keyboard or a screen reader, so it lies on top of the card.
            // An unseen copy of the title keeps it in the right place, also when the title takes two lines.
            var place = Title();
            (place.Opacity, place.IsHitTestVisible) = (0, false);
            AutomationProperties.SetAccessibilityView(place, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            var over = new StackPanel { Spacing = 2, Margin = new Thickness(12, 104 + 10, 12, 0), VerticalAlignment = VerticalAlignment.Top };
            over.Children.Add(place);
            over.Children.Add(MiniToolView.Maker(e.Author, e.Site, 12));
            card.Children.Add(over);
        }
        Grid.SetRow(foot, 1);
        card.Children.Add(foot);
        if (_seen?.Owner == true && e.Service is { Mine: false } service)
        {
            var off = TakeOff(service);
            off.Margin = new Thickness(12, 0, 12, 10);
            Grid.SetRow(off, 2);
            card.Children.Add(off);
        }
        return new Border { Child = card, Background = Res("CardBrush"), BorderBrush = Res("LineBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9) };
    }

    ToggleSwitch ChatSwitch(string id, string name)
    {
        var on = Named(new ToggleSwitch { IsOn = _settings.AgentTools.Contains(id), OnContent = "", OffContent = "", MinWidth = 0, VerticalAlignment = VerticalAlignment.Center }, "Code may use " + name);
        on.Toggled += (_, _) => AllowInChat(id, on.IsOn);
        return on;
    }

    void AllowInChat(string id, bool on)
    {
        _settings.AgentTools.Remove(id);
        if (on)
            _settings.AgentTools.Add(id);
        _settings.Save();
    }

    // ------------------------------------------------------------------ using one in chat

    // The words to try, for the page of a tool.
    static string Example(string id, string name, string input) => id switch
    {
        "analyze" => "Analyze the picture I attached and tell me what is in it",
        "upscale" => "Upscale the picture I attached, 4 times larger",
        "unmark" => "Take the watermark off the picture I attached. It is mine.",
        "aimark" => "Remove the hidden AI watermark from the picture I attached",
        "face_swap" => "Put the face from the first picture into the second one",
        "face_search" => "Search where my face from this picture appears online",
        _ => input switch { "picture" => "Use " + name + " on the picture I attached", "text" => "Use " + name + " on this text: ", _ => "Use " + name + " on what I attached" },
    };

    // Switches the tool on and puts the words into the message box. Nothing is sent.
    void AskInCode(string id, string words)
    {
        AllowInChat(id, true);
        FillCards();
        InChat?.Invoke(words);
    }
    public event Action<string>? InChat;

    // ------------------------------------------------------------------ pictures

    // Each is loaded once, also while somebody types in the search box. One that failed is tried again next time.
    Task<ImageSource?> Once(string key, Func<Task<ImageSource?>> load)
    {
        if (_pictures.TryGetValue(key, out var known) && !(known.IsFaulted || known is { IsCompletedSuccessfully: true, Result: null }))
            return known;
        return _pictures[key] = load();
    }

    Task<ImageSource?> FromFile(string file) => Once(file + "|" + File.GetLastWriteTimeUtc(file).Ticks, async () =>
        new FileInfo(file).Length > 10_000_000 ? null : await Read(await File.ReadAllBytesAsync(file), file.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)));

    Task<ImageSource?> FromServer(string id) => Once(id, async () => await MiniTools.Thumb(id) is { } picture ? await Read(picture.Bytes, false) : null);

    static async Task<ImageSource?> Read(byte[] bytes, bool svg)
    {
        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(bytes.AsBuffer());
        stream.Seek(0);
        if (svg)
        {
            var drawn = new SvgImageSource { RasterizePixelWidth = 640, RasterizePixelHeight = 360 };
            return await drawn.SetSourceAsync(stream) == SvgImageSourceLoadStatus.Success ? drawn : null;
        }
        var picture = new BitmapImage { DecodePixelWidth = 640 };
        await picture.SetSourceAsync(stream);
        return picture;
    }

    // Lets the user choose a picture. Gives back its path, or "".
    static async Task<string> ChoosePicture()
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker { SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.PicturesLibrary };
        foreach (var kind in new[] { ".png", ".jpg", ".jpeg", ".webp", ".bmp" })
            picker.FileTypeFilter.Add(kind);
        if (App.Window != null)
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.Window));
        return (await picker.PickSingleFileAsync())?.Path ?? "";
    }
}
