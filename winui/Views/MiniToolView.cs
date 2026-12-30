using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using NoFilterGPT.Code.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;

namespace NoFilterGPT.Code.Views;

// One open mini-tool: what goes in on the left, what came out on the right.
public sealed partial class MiniToolView : UserControl
{
    sealed class Slot
    {
        public string Label = "", Path = "";
        public required Button Box;
        public required Image Shown;
        public required FrameworkElement Hint;
    }

    static readonly string[] Kinds = [".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif", ".tif", ".tiff"];

    public string Id { get; }
    public MiniTools.Service? Service { get; }
    public bool Trying { get; }
    public bool Working => _running != null;
    public event Action? Back;
    public event Action? Finished;
    public event Action<string>? Buy;
    // Over to the Code page: a picture that was made (a file), and any text.
    public event Action<string, string>? UseInCode;
    // A tool of the user's own that failed: Code can look at it.
    public event Action<string>? Fix;
    public MyTools.Tool? Own { get; }

    readonly string _name;
    readonly List<Slot> _slots = [];
    readonly StackPanel _in = new() { Spacing = 10 };
    readonly Grid _out = new();
    readonly TextBlock _left, _note;
    readonly Button _go, _more, _top;
    readonly StackPanel _busy;
    TextBox? _text, _what, _where;
    ComboBox? _size;
    Slider? _detail;
    CheckBox? _sure, _adult;
    CancellationTokenSource? _running;
    bool _asking;
    MiniTools.Tool? _tool;
    string _source = "";        // the name of the picture the result was made from
    bool _known;
    int? _balance;
    string _moreAt = "";

    static Brush Res(string key) => (Brush)Application.Current.Resources[key];
    static Style Look(string key) => (Style)Application.Current.Resources[key];
    static TextBlock Say(string text, string brush = "SoftBrush", double size = 14) => new() { Text = text, Foreground = Res(brush), FontSize = size, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    static T Named<T>(T what, string name) where T : FrameworkElement
    {
        AutomationProperties.SetName(what, name);
        return what;
    }

    // "by Somebody", which opens their website.
    public static HyperlinkButton Maker(string who, string site, double size)
    {
        var words = new TextBlock { Text = "by " + who, FontSize = size, Foreground = Res("AccentBrush"), TextDecorations = Windows.UI.Text.TextDecorations.Underline };
        var link = Named(new HyperlinkButton { Content = words, Padding = new Thickness(0), MinHeight = 0, HorizontalAlignment = HorizontalAlignment.Left }, "Website of " + who);
        ToolTipService.SetToolTip(link, new Uri(site).Host);
        link.Click += (_, _) => MiniToolsPage.Browse(site);
        return link;
    }

    // One the user made. It behaves like a free service, but runs on this PC. top: its buttons instead of Back.
    public MiniToolView(MyTools.Tool own, FrameworkElement top)
        : this(own.Id, own.Name, own.About, new MiniTools.Service(own.Id, own.Name, own.About, own.Input, 0, "", 0, 0, true, "live", 0, 0, "", ""), false, own, top, by: own.Shared ? own.Author.Length > 0 ? own.Author : "a user" : "") { }

    public MiniToolView(string id, string name, string about, MiniTools.Service? service, bool trying, MyTools.Tool? own = null, FrameworkElement? top = null, string by = "", string site = "")
    {
        (Id, _name, Service, Trying, Own, _known) = (id, name, service, trying, own, own != null);
        _left = Say("", "MutedBrush", 12.5);
        _note = Say("", "AccentBrush");
        _go = new Button { Style = Look("PrimaryButton"), HorizontalAlignment = HorizontalAlignment.Stretch };
        _more = new Button { Style = Look("QuietButton"), HorizontalAlignment = HorizontalAlignment.Stretch, Visibility = Visibility.Collapsed };
        _top = Named(new Button { Content = "Top up", Style = Look("QuietButton"), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed }, "Top up " + name);
        _top.Click += (_, _) => Buy?.Invoke(Id);
        _busy = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Visibility = Visibility.Collapsed };

        var back = Named(new Button { Content = "Back", Style = Look("QuietButton"), HorizontalAlignment = HorizontalAlignment.Left }, "Back to the list");
        back.Click += (_, _) => Back?.Invoke();
        _in.Children.Add(top ?? back);
        _in.Children.Add(new TextBlock { Text = name, FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (site.Length > 0)
            _in.Children.Add(Maker(by, site, 13));
        else if (by.Length > 0)
            _in.Children.Add(Say("by " + by, "AccentBrush", 13));
        _in.Children.Add(Say(about, "MutedBrush"));
        Inputs();
        _go.Click += (_, _) => Run();
        _more.Click += (_, _) =>
        {
            if (_moreAt == "fix")
                Fix?.Invoke(_note.Text);
            else if (_moreAt.StartsWith('/'))
                MiniToolsPage.Browse(_moreAt);
            else
                Buy?.Invoke(_moreAt);
        };
        _busy.Children.Add(Controls.Motion.Make("waiting", 36, loop: true, still: 0));
        _busy.Children.Add(Say(id == "face_search" ? "Searching. This can take up to a minute." : "Working on it", "MutedBrush"));
        var left = new Grid { ColumnSpacing = 10 };
        left.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        left.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _left.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_top, 1);
        left.Children.Add(_left);
        left.Children.Add(_top);
        foreach (var part in new FrameworkElement[] { _go, left, _more, _busy, _note })
            _in.Children.Add(part);
        if (own != null)
            _in.Children.Add(Say(own.Where, "MutedBrush", 12.5));
        else if (service != null)
            _in.Children.Add(Say("What you send goes to " + service.Host + (service.Mine ? "." : ", a service from another user. They do not see who you are."), "MutedBrush", 12.5));

        _out.Children.Add(new TextBlock { Text = "The result appears here", Foreground = Res("MutedBrush"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        var page = new Grid { ColumnSpacing = 20 };
        page.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star), MaxWidth = 420 });
        page.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6, GridUnitType.Star) });
        _in.Margin = new Thickness(0, 0, 14, 24);
        page.Children.Add(new ScrollViewer { Content = _in, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var frame = new Border
        {
            Child = _out, Background = Res("ChromeBrush"), BorderBrush = Res("LineBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12), Margin = new Thickness(0, 0, 14, 16),
        };
        Grid.SetColumn(frame, 1);
        page.Children.Add(frame);
        Content = page;

        var paste = new KeyboardAccelerator { Key = Windows.System.VirtualKey.V, Modifiers = Windows.System.VirtualKeyModifiers.Control };
        paste.Invoked += async (_, e) =>
        {
            // In a text box Ctrl+V is for words, unless there is only a picture to paste.
            if (_slots.Count == 0 || (FocusManager.GetFocusedElement(XamlRoot) is TextBox && Clipboard.GetContent().Contains(StandardDataFormats.Text)))
                return;
            e.Handled = true;
            await TakeFrom(Clipboard.GetContent(), null);
        };
        KeyboardAccelerators.Add(paste);
        KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        Check();
    }

    // ------------------------------------------------------------------ what goes in

    void Inputs()
    {
        switch (Id)
        {
            case "upscale":
                AddSlot("Picture");
                Label("Size");
                _size = Choice("Size", 1, "Same size, restored", "2 times larger", "4 times larger");
                Label("Added detail. Low keeps faces the same, high adds more.");
                _detail = Named(new Slider { Minimum = 0, Maximum = 8, StepFrequency = 1, Value = 4 }, "Added detail");
                _in.Children.Add(_detail);
                break;
            case "unmark":
                AddSlot("Picture");
                _what = Words("What to remove (optional)", "the logo and any text over the picture", 200);
                _where = Words("Where it is (optional)", "bottom right", 200);
                _sure = Tick(MiniTools.Sure(Id));
                break;
            case "aimark":
                AddSlot("Picture");
                _in.Children.Add(Say("Changes the pixels very slightly. The picture looks the same.", "SoftBrush", 12.5));
                break;
            case "analyze":
                AddSlot("Picture");
                _text = Words("What do you want to know?", "Describe it", 2000, tall: true);
                var ready = new Controls.WrapRow { Gap = 6 };
                foreach (var (label, words) in PictureReader.Ready)
                {
                    var chip = Named(new Button { Content = label, Style = Look("QuietButton"), FontSize = 12.5, Padding = new Thickness(10, 5, 10, 5) }, label);
                    chip.Click += (_, _) => _text.Text = words;
                    ready.Children.Add(chip);
                }
                _in.Children.Add(ready);
                break;
            case "face_swap":
                AddSlot("The face");
                AddSlot("The picture it goes into");
                _sure = Tick(MiniTools.Sure(Id));
                break;
            case "face_search":
                AddSlot("A clear photo of your face");
                _sure = Tick(MiniTools.Sure(Id));
                _adult = Tick("Also search adult websites", on: true);
                break;
            default:
                if (Service?.TakesPicture == true)
                    AddSlot(Service.TakesText ? "Picture (optional)" : "Picture");
                if (Service?.TakesText == true)
                    _text = Words("Text", "", 20_000, tall: true);
                break;
        }
    }

    void Label(string text) => _in.Children.Add(Say(text, "SoftBrush", 13));

    ComboBox Choice(string label, int first, params string[] options)
    {
        var box = Named(new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch }, label);
        foreach (var option in options)
            box.Items.Add(new ComboBoxItem { Content = option });
        box.SelectedIndex = first;
        _in.Children.Add(box);
        return box;
    }

    TextBox Words(string label, string hint, int max, bool tall = false)
    {
        Label(label);
        var box = Named(new TextBox { PlaceholderText = hint, MaxLength = max, AcceptsReturn = tall, TextWrapping = TextWrapping.Wrap, MinHeight = tall ? 90 : 0, MaxHeight = 260 }, label);
        box.TextChanged += (_, _) => Check();
        _in.Children.Add(box);
        return box;
    }

    CheckBox Tick(string text, bool on = false)
    {
        var box = Named(new CheckBox { Content = Say(text, "SoftBrush", 13), IsChecked = on }, text);
        box.Checked += (_, _) => Check();
        box.Unchecked += (_, _) => Check();
        _in.Children.Add(box);
        return box;
    }

    void AddSlot(string label)
    {
        Label(label);
        var hint = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Spacing = 4 };
        hint.Children.Add(new FontIcon { Glyph = "\uE8B9", FontSize = 20, Foreground = Res("MutedBrush") });
        hint.Children.Add(Say("Choose, drop or paste a picture", "MutedBrush", 12.5));
        var shown = new Image { Stretch = Stretch.Uniform };
        var inside = new Grid { Height = 130 };
        inside.Children.Add(hint);
        inside.Children.Add(shown);
        var box = Named(new Button
        {
            Content = inside, Background = Res("FieldBrush"), BorderBrush = Res("LineBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(6),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, AllowDrop = true,
        }, label + ", choose a picture");
        var slot = new Slot { Label = label, Box = box, Shown = shown, Hint = hint };
        box.Click += async (_, _) => await Choose(slot);
        box.DragOver += (_, e) =>
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.Handled = true;
        };
        box.Drop += async (_, e) =>
        {
            e.Handled = true;
            var wait = e.GetDeferral();
            try { await TakeFrom(e.DataView, slot); }
            finally { wait.Complete(); }
        };
        _slots.Add(slot);
        _in.Children.Add(box);
    }

    async Task Choose(Slot slot)
    {
        try
        {
            var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.PicturesLibrary };
            foreach (var kind in Kinds)
                picker.FileTypeFilter.Add(kind);
            if (App.Window != null)
                WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.Window));
            if (await picker.PickSingleFileAsync() is { } file)
                await Take(slot, file.Path);
        }
        catch (Exception ex) { _note.Text = "The picture could not be opened: " + ex.Message; }
    }

    async Task TakeFrom(DataPackageView data, Slot? into)
    {
        try
        {
            into ??= _slots.FirstOrDefault(s => s.Path.Length == 0) ?? _slots[0];
            if (data.Contains(StandardDataFormats.StorageItems) && (await data.GetStorageItemsAsync()).OfType<StorageFile>().FirstOrDefault(f => Kinds.Contains(Path.GetExtension(f.Name).ToLowerInvariant())) is { Path.Length: > 0 } file)
                await Take(into, file.Path);
            else if (data.Contains(StandardDataFormats.Bitmap))
            {
                using var bitmap = await (await data.GetBitmapAsync()).OpenReadAsync();
                var buffer = new Windows.Storage.Streams.Buffer((uint)bitmap.Size);
                await bitmap.ReadAsync(buffer, (uint)bitmap.Size, InputStreamOptions.None);
                var path = Path.Combine(Path.GetTempPath(), "nofiltergpt-tool-" + Guid.NewGuid().ToString("N")[..8] + ".png");
                await File.WriteAllBytesAsync(path, buffer.ToArray());
                await Take(into, path);
            }
            else
                _note.Text = "That is not a picture.";
        }
        catch (Exception ex) { _note.Text = "The picture could not be used: " + ex.Message; }
    }

    async Task Take(Slot slot, string path)
    {
        if (await Load(await File.ReadAllBytesAsync(path), 800) is not { } picture)
        {
            _note.Text = "This file is not a picture that can be used.";
            return;
        }
        slot.Path = path;
        slot.Shown.Source = picture;
        slot.Hint.Visibility = Visibility.Collapsed;
        AutomationProperties.SetName(slot.Box, slot.Label + ", " + Path.GetFileName(path));
        _note.Text = "";
        Check();
    }

    static async Task<BitmapImage?> Load(byte[] bytes, int width = 0)
    {
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(bytes.AsBuffer());
            stream.Seek(0);
            var picture = new BitmapImage();
            if (width > 0)
                picture.DecodePixelWidth = width;
            await picture.SetSourceAsync(stream);
            return picture;
        }
        catch (Exception) { return null; }
    }

    // ------------------------------------------------------------------ what is left

    // topUp: more uses can be bought for this one.
    public void Update(bool pro, MiniTools.Tool? tool, int? balance, bool topUp)
    {
        (_tool, _balance, _known) = (tool, balance, true);
        _top.Visibility = topUp ? Visibility.Visible : Visibility.Collapsed;
        _top.Style = Look(topUp && MiniToolsPage.Out(tool) ? "PrimaryButton" : "QuietButton");
        if (Id == "upscale" && _size != null)
            foreach (var i in new[] { 0, 2 })
            {
                var item = (ComboBoxItem)_size.Items[i];
                item.IsEnabled = pro;
                item.Content = (i == 0 ? "Same size, restored" : "4 times larger") + (pro ? "" : " (Pro)");
            }
        Check();
    }

    int Price => Service == null || Service.Mine || Trying ? 0 : Service.PriceCents;

    void Offer(string more)
    {
        (var label, _moreAt) = more switch
        {
            "pro" => ("See Pro", "/#pricing"),
            "credits" => _top.Visibility == Visibility.Visible ? ("", "") : ("Top up", Id),     // the button is there already
            "balance" => ("Add credits", "balance"),
            "fix" when Own is not { Shared: true } => ("Fix it with Code", "fix"),
            _ => ("", ""),
        };
        _more.Content = label;
        _more.Visibility = label.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(_more, label);
    }

    void Check()
    {
        if (Content == null)        // still being built
            return;
        bool picture = _slots.Count > 0 && _slots.All(s => s.Path.Length > 0), text = _text?.Text.Trim().Length > 0;
        var filled = Id switch
        {
            "upscale" or "analyze" or "aimark" => picture,
            "unmark" or "face_swap" or "face_search" => picture && _sure!.IsChecked == true,
            _ => Service?.Input switch { "text" => text, "picture" => picture, _ => picture || text },
        };
        var poor = Price > 0 && _balance is { } have && have < Price;
        _go.Content = Id switch
        {
            "analyze" => "Analyze", "upscale" => "Upscale", "unmark" => "Remove it", "aimark" => "Remove AI watermark", "face_swap" => "Swap the face", "face_search" => "Search my face",
            _ => Price > 0 ? "Run for " + MiniTools.Money(Price) : "Run",
        };
        AutomationProperties.SetName(_go, (string)_go.Content);
        // It stays on while the tool works, or the focus would jump to the next button and take the next key press.
        _go.IsEnabled = filled && _known && (Service != null ? !poor : _tool?.Available == true);
        if (Own != null)
        {
            _left.Text = Own.Shared ? "Yours to use as often as you like" : "Free";
            Offer("");
        }
        else if (Service != null)
        {
            _left.Text = Price == 0 ? "Free for you" : _balance is { } cents ? "Your balance: " + MiniTools.Money(cents) + ". You pay only if it works." : "You pay only if it works.";
            Offer(poor ? "balance" : "");
        }
        else if (_tool != null)
        {
            _left.Text = MiniToolsPage.Left(_tool);
            Offer(_tool.Available ? "" : _tool.Needs);
        }
    }

    // ------------------------------------------------------------------ running it

    public void Stop() => _running?.Cancel();

    // How to ask Code for it, with words to start from.
    public void ShowChat(string words, Action<string> ask)
    {
        var box = new StackPanel { Spacing = 8 };
        box.Children.Add(new TextBlock { Text = "Use it in chat", FontWeight = FontWeights.SemiBold });
        box.Children.Add(Say("Just ask Code for it, for example:", "MutedBrush", 12.5));
        box.Children.Add(Say("\u201C" + words.Trim() + "\u201D"));
        var go = Named(new Button { Content = "Ask in chat", Style = Look("QuietButton") }, "Ask in chat");
        go.Click += (_, _) => ask(words);
        box.Children.Add(go);
        _in.Children.Add(new Border { Style = Look("StatCard"), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 8, 0, 0), Child = box });
    }

    // A program can do anything on this PC, so the user sees the command once before it runs, and again when it changes.
    async Task<bool> MayStart(MyTools.Tool own)
    {
        own = MyTools.Read(own.Folder);
        if (MyTools.MayStart(own))
            return true;
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(Say("This tool starts a program on your PC. Like any program, it can open your files and use the internet."));
        body.Children.Add(new TextBlock { Text = own.Start, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, FontFamily = (FontFamily)Application.Current.Resources["MonoFont"] });
        var ask = new ContentDialog { Title = "Let " + own.Name + " run?", Content = body, PrimaryButtonText = "Let it run", CloseButtonText = "Not now", DefaultButton = ContentDialogButton.Close, XamlRoot = XamlRoot };
        if (await ask.ShowAsync() != ContentDialogResult.Primary)
            return false;
        MyTools.AllowStart(own);
        return true;
    }

    async void Run()
    {
        if (_running != null || _asking)
            return;
        if (Own != null)
        {
            _asking = true;
            try
            {
                if (!await MayStart(Own))
                    return;
            }
            catch (Exception) { return; }       // another window of the app is open already
            finally { _asking = false; }
        }
        using var run = _running = new CancellationTokenSource();
        Check();
        _note.Text = "";
        _busy.Visibility = Visibility.Visible;
        var more = "";
        try
        {
            var side = Id == "face_swap" ? 1024 : 2048;
            var pictures = new List<MiniTools.Picture>();
            foreach (var slot in _slots.Where(s => s.Path.Length > 0))
            {
                try { pictures.Add(await MiniTools.ReadFile(slot.Path, side, redraw: Own == null ? Service != null : Own.Shared)); }
                catch (IOException) { throw new MiniTools.Refused("The picture is no longer there. Please choose it again."); }
            }
            _source = _slots.LastOrDefault(s => s.Path.Length > 0) is { } from ? Path.GetFileNameWithoutExtension(from.Path) : "";
            var result = Id switch
            {
                "upscale" => await MiniTools.Upscale(pictures[0], _size!.SelectedIndex switch { 0 => 1, 2 => 4, _ => 2 }, (int)_detail!.Value, run.Token),
                "analyze" => await PictureReader.Run(pictures[0], _text!.Text, modelFirst: false, run.Token),
                "unmark" => await MiniTools.Unmark(pictures[0], _what!.Text.Trim(), _where!.Text.Trim(), run.Token),
                "face_swap" => await MiniTools.FaceSwap(pictures[0], pictures[1], run.Token),
                "aimark" => await MiniTools.AiMark(pictures[0], run.Token),
                "face_search" => await MiniTools.FaceSearch(pictures[0], _adult!.IsChecked == true, run.Token),
                _ when Own != null => await ToolRunner.Run(Own, _text?.Text.Trim() ?? "", pictures.FirstOrDefault(), run.Token),
                _ => await MiniTools.Run(Service!, _text?.Text.Trim() ?? "", pictures.FirstOrDefault(), run.Token),
            };
            await Show(result);
        }
        catch (MiniTools.Refused ex)
        {
            _note.Text = ex.Message;
            more = ex.More;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _note.Text = "Something went wrong: " + ex.Message; }
        _running = null;
        _busy.Visibility = Visibility.Collapsed;
        Check();
        if (_note.Text.Length > 0)
            _in.DispatcherQueue.TryEnqueue(() => _note.StartBringIntoView());
        if (more.Length > 0)
            Offer(more);
        else
            Finished?.Invoke();
    }

    // ------------------------------------------------------------------ what came out

    async Task Show(MiniTools.Result result)
    {
        _out.Children.Clear();
        _out.RowDefinitions.Clear();
        _out.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _out.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        if (result.Matches is { } matches)
        {
            _out.Children.Add(Matches(matches));
            return;
        }
        var bar = new ResultBar(result, _source, _name, (file, text) => UseInCode?.Invoke(file, text));
        Grid.SetRow(bar, 1);
        var body = new StackPanel { Spacing = 12 };
        if (result.Text.Length > 0)
            body.Children.Add(new TextBlock { Text = result.Text, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Foreground = Res("SoftBrush") });
        if (result.Picture is { } made)
        {
            var image = Named(new Image { Source = await Load(made.Bytes), Stretch = Stretch.Uniform }, "The result");
            bar.DragFrom(image);
            if (result.Text.Length == 0)
                _out.Children.Add(image);
            else
                body.Children.Add(image);
        }
        if (result.Text.Length > 0)
            _out.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        _out.Children.Add(bar);
    }

    static FrameworkElement Matches(List<MiniTools.Match> matches)
    {
        if (matches.Count == 0)
            return new TextBlock { Text = "Your face was not found online.", Foreground = Res("SoftBrush"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var list = new StackPanel { Spacing = 8 };
        list.Children.Add(Say(matches.Count == 1 ? "1 page found" : matches.Count + " pages found"));
        foreach (var match in matches)
        {
            var row = new Grid { ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var thumb = new Image { Width = 56, Height = 56, Stretch = Stretch.UniformToFill };
            if (match.Thumb is { } bytes)
                _ = PutIn(thumb, bytes);
            row.Children.Add(thumb);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Say(match.Host, "TextBrush"));
            words.Children.Add(Say(match.Score + "% alike", "MutedBrush", 12.5));
            Grid.SetColumn(words, 1);
            row.Children.Add(words);
            var link = Named(new Button
            {
                Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Res("CardBrush"), BorderBrush = Res("LineBrush"),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(8),
            }, match.Host + ", " + match.Score + "% alike");
            ToolTipService.SetToolTip(link, match.Url);
            link.Click += (_, _) =>
            {
                if (!OneCopy.TestCopy && Uri.TryCreate(match.Url, UriKind.Absolute, out var url) && url.Scheme is "http" or "https")
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
            };
            list.Children.Add(link);
        }
        return new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    static async Task PutIn(Image image, byte[] bytes) => image.Source = await Load(bytes, 112);

    // For automatic tests: pictures by path, anything else is the text. Ticks what has to be ticked; starting it is a click.
    public async Task Fill(string[] with)
    {
        var next = 0;
        foreach (var part in with.Where(p => p.Length > 0))
            if (File.Exists(part) && next < _slots.Count)
                await Take(_slots[next++], part);
            else if (_text != null)
                _text.Text = part;
        if (_sure != null)
            _sure.IsChecked = true;
        Check();
    }
}
