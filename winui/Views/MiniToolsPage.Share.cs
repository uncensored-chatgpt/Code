using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using NoFilterGPT.Code.Services;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace NoFilterGPT.Code.Views;

// Sharing a tool with others: its card, its price, a last look, and off it goes for approval.
public sealed partial class MiniToolsPage
{
    const string HowCalled =
        "We send a POST with JSON. Only what the person added is in it:\n" +
        "{ \"id\": \"...\", \"user\": \"...\", \"text\": \"...\", \"image\": \"data:image/png;base64,...\" }\n\n" +
        "Answer within 90 seconds with one of these:\n" +
        "{ \"text\": \"...\" }\n{ \"image\": \"data:image/png;base64,...\" }\n{ \"error\": \"what went wrong\" }\n\n" +
        "To be sure it is us, compare the header X-NoFilterGPT-Signature with\n" +
        "HMAC-SHA256(your secret, X-NoFilterGPT-Time + \".\" + body), written as hex.";
    const string NoCash = "Your part goes to your NoFilterGPT balance, which pays for tools, Alternative Cloud models and Cinematic videos. It cannot be paid out as cash yet.";

    const string Personal = "We arrange your part with you personally.";

    int MakerShare => _seen?.Share ?? 0;
    int Yours(int cents) => cents * MakerShare / 100;

    // The one in the catalog this folder became, if it is still there or waits for approval.
    MiniTools.Service? Shared(MyTools.Tool? tool) =>
        tool != null && _settings.SharedAs.TryGetValue(tool.Folder, out var id) ? _seen?.Mine.FirstOrDefault(s => s.Id == id && s.Status is "live" or "waiting" && s.Id == id) : null;

    void Share(MyTools.Tool tool)
    {
        if (tool.Kind is "simple" or "page" || tool.Kind == "service" && tool.Url.StartsWith("https://", StringComparison.Ordinal))
            ShowShare(tool);
        else
            NotYet(tool);
    }

    // A program would run on other people's PCs with everything it may do there, so that is not possible.
    async void NotYet(MyTools.Tool tool)
    {
        var program = tool.Kind == "program";
        var dialog = new ContentDialog
        {
            Title = program ? "Programs cannot be shared" : "Your service is only on this PC",
            Content = Text(program ? "A program can do anything on somebody's PC, so nobody would be safe with it. Code can rebuild it as a tool that runs inside the app. That one can be shared."
                : "Others can use it once it has an https address online. Put that address into its tool.json, and it can be shared. Or Code can rebuild it as a tool that runs inside the app, without a server.", "SoftBrush"),
            PrimaryButtonText = "Rebuild it with Code", CloseButtonText = "Close", DefaultButton = ContentDialogButton.Primary, XamlRoot = XamlRoot,
        };
        try
        {
            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
                return;
            var folder = AgentPage.NewProjectFolder(tool.Name);
            var words = MyTools.Create(folder, new("The same as my tool \"" + tool.Name + "\": " + tool.About, Name: tool.Name, Input: tool.Input,
                More: "The old one is in " + tool.Folder + ". Read it and keep what it does, but build it as a page, as HOW-IT-WORKS.md says."));
            _front.Content = _scroll;
            Build?.Invoke(folder, words, true);
        }
        catch (Exception) { }       // another window of the app is open already
    }

    void ShowShare() => ShowShare(null);
    void ShowShare(MyTools.Tool? from)
    {
        var inside = from is { Kind: "simple" or "page" };      // runs on the buyer's PC. Else it is a web service.
        var old = Shared(from);
        var next = old is { Status: "live" };

        static TextBox Line(string hint, int max, string label, string text) => Named(new TextBox { MaxLength = max, PlaceholderText = hint, TextWrapping = TextWrapping.Wrap, Text = text }, label);
        var name = Line("Background remover", 60, "Name", from?.Name ?? "");
        var about = Line("Cuts out the person or thing in a photo", 300, "What it does", from?.About ?? "");
        var author = Line("Your name or studio", 40, "Made by", from is { Author.Length: > 0 } ? from.Author : _seen?.Mine.FirstOrDefault(s => s.Author.Length > 0)?.Author ?? "");
        var example = Line("Cut out the person in the picture I attached", 200, "How to ask for it in chat", from?.Example ?? "");
        var url = Line("https://example.com/run", 500, "Address of your service", from?.Url ?? "");
        var input = Named(new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch }, "What people send");
        foreach (var kind in new[] { "Text", "A picture", "Text, a picture or both" })
            input.Items.Add(new ComboBoxItem { Content = kind });
        input.SelectedIndex = from?.Input switch { "picture" => 1, "both" => 2, _ => 0 };
        var price = Named(new NumberBox
        {
            Minimum = 0, Maximum = 20, Value = (old?.PriceCents ?? (inside ? 299 : 10)) / 100.0, SmallChange = inside ? 0.5 : 0.05, LargeChange = 1, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
            NumberFormatter = new Windows.Globalization.NumberFormatting.DecimalFormatter { FractionDigits = 2, IntegerDigits = 1 }, Width = 180, HorizontalAlignment = HorizontalAlignment.Left,
        }, inside ? "Price in dollars" : "Price in dollars for each use");
        int Cents() => double.IsNaN(price.Value) ? -1 : (int)Math.Round(price.Value * 100);

        // ---- the card, as others will see it
        var picture = from == null ? "" : MyTools.Thumb(from.Folder) ?? "";       // a file, or "" for the colored field
        var preview = new Border();
        var gets = new StackPanel { Spacing = 3 };
        FrameworkElement? face = null;
        void ShowCard()
        {
            static string Or(TextBox box, string empty) => box.Text.Trim().Length > 0 ? box.Text : empty;
            var cents = Math.Max(0, Cents());
            var file = picture;
            face = Cover(from?.Id ?? "form", "\uE943", file.Length > 0 ? () => FromFile(file) : null, 124);
            preview.Child = Face(Or(name, "Name of your tool"), Or(author, "you"), Or(about, "What it does"), cents == 0 ? "Free" : MiniTools.Money(cents) + (inside ? " once" : " each"), face);
            gets.Children.Clear();
            gets.Children.Add(Text(cents == 0 ? "Free for everybody" : MakerShare == 0 ? "People pay " + MiniTools.Money(cents) + (inside ? " once" : " each time") : "You get " + MiniTools.Money(Yours(cents)) + (inside ? " of each sale" : " of each use"), size: 16, bold: true));
            gets.Children.Add(Text(cents == 0 ? "A good way to become known. A new version can have a price later."
                : MakerShare == 0 ? Personal : (inside ? "If 100 people buy it: " : "If it is used 100 times: ") + MiniTools.Money(Yours(cents) * 100), "MutedBrush", 12.5));
        }

        // ---- the form
        var form = new StackPanel { Spacing = 6 };
        var note = Text("", "AccentBrush");
        void Field(string label, FrameworkElement box)
        {
            var words = Text(label, "SoftBrush", 13);
            words.Margin = new Thickness(0, 6, 0, 0);
            form.Children.Add(words);
            form.Children.Add(box);
        }
        void Step(string number, string title)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 18, 0, 0) };
            var digit = Text(number, size: 13, bold: true);
            digit.HorizontalAlignment = HorizontalAlignment.Center;
            row.Children.Add(new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = Res("AccentBrush"), Child = digit });
            row.Children.Add(Text(title, size: 16, bold: true));
            form.Children.Add(row);
        }
        form.Children.Add(BackHome());
        form.Children.Add(Text(next ? "Share a new version of " + old!.Name : "Share " + (from?.Name ?? "your web service"), size: 20, bold: true));
        form.Children.Add(Text(next ? "The version people have now stays until we have looked at the new one. Whoever has it gets the new one for free."
            : inside ? "Others find it under Mini-tools and run it on their own PC, locked in: no internet, no way to their files. We look at each tool before others see it."
            : "Any web service of yours can be a mini-tool. We look at each one before others see it. People pay only when your service gives an answer.", "MutedBrush"));

        Step("1", "Its card");
        Field("Picture", Press("Choose a picture", "QuietButton", async () =>
        {
            try
            {
                if (await ChoosePicture() is not { Length: > 0 } path)
                    return;
                await MiniTools.ReadFile(path, 640, redraw: true);      // says now when it is not a picture
                picture = path;
                note.Text = "";
                ShowCard();
            }
            catch (MiniTools.Refused ex) { note.Text = ex.Message; }
            catch (Exception) { note.Text = "That picture could not be opened."; }
        }));
        Field("Name", name);
        Field("What it does", about);
        Field("Made by", author);
        if (from?.Kind != "page")
            Field("How to ask for it in chat", example);
        if (!inside)
        {
            Field("Address of your service", url);
            Field("What people send", input);
        }

        Step("2", "Its price");
        form.Children.Add(Text(inside ? "People pay once and keep it, with every new version." : "People pay for each use that works.", "MutedBrush", 13));
        var chips = new Controls.WrapRow { Margin = new Thickness(0, 4, 0, 2) };
        foreach (var cents in inside ? new[] { 0, 99, 299, 499, 999 } : new[] { 0, 5, 10, 25, 100 })
        {
            var label = cents == 0 ? "Free" : MiniTools.Money(cents);
            chips.Children.Add(Press(label, "QuietButton", () => price.Value = cents / 100.0, "Price " + label));
        }
        form.Children.Add(chips);
        form.Children.Add(price);
        form.Children.Add(Text(MakerShare == 0 ? Personal : "You get " + MakerShare + "% of the price. " + NoCash, "MutedBrush", 12.5));

        Step("3", "A last look");
        SharedTools.Pack? pack = null;
        var checks = new StackPanel { Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
        const string Good = "\uE73E", Care = "\uE7BA";
        void Check(string glyph, string brush, string text, FrameworkElement? more = null)
        {
            var words = new StackPanel { Spacing = 6 };
            words.Children.Add(Text(text, "SoftBrush", 13.5));
            if (more != null)
                words.Children.Add(more);
            checks.Children.Add(Fact(glyph, brush, words));
        }
        form.Children.Add(checks);
        const string Word = "I made this or may share it, and it does nothing harmful or against the law.";
        var sure = Named(new CheckBox { Content = Text(Word, "SoftBrush", 13.5), Margin = new Thickness(0, 6, 0, 0) }, Word);
        form.Children.Add(sure);
        Button send = null!;
        var sending = false;
        void Ready() => send.IsEnabled = !sending && sure.IsChecked == true && name.Text.Trim().Length > 0 && about.Text.Trim().Length > 0 && Cents() >= 0 && (inside ? pack is { Problem.Length: 0 } : url.Text.Trim().Length > 0);
        send = Press(next ? "Send the new version" : "Send it for approval", "PrimaryButton", async () =>
        {
            (note.Text, sending) = ("", true);
            Ready();
            try
            {
                // A drawing is photographed off the card, so nobody's drawing code travels.
                var thumb = picture.Length == 0 || face == null ? "" : picture.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) ? await Shot(face) : (await MiniTools.ReadFile(picture, 640, redraw: true)).Url;
                var made = await MiniTools.Submit(new(name.Text.Trim(), about.Text.Trim(), inside ? from!.Input : input.SelectedIndex switch { 0 => "text", 1 => "picture", _ => "both" }, Cents(), author.Text.Trim(),
                    from?.Kind == "page" ? "" : example.Text.Trim(), thumb, inside ? from!.Kind : "service", inside ? "" : url.Text.Trim(), pack?.Zip ?? "", pack?.UsesAi == true, next ? old!.Id : ""));
                // One that still waits is replaced by this one.
                if (old is { Status: "waiting" })
                    try { await MiniTools.Decide(old, "off"); } catch (MiniTools.Refused) { }
                if (from != null)
                {
                    if (!next)
                        _settings.SharedAs[from.Folder] = made.Id;
                    _settings.Save();
                    try { MyTools.Card(from.Folder, name.Text, about.Text, author.Text, example.Text, null); } catch (Exception) { }
                }
                Sent(next, made.Secret);
                Load();
            }
            catch (MiniTools.Refused ex) { note.Text = ex.Message; }
            catch (Exception ex) { note.Text = "It could not be sent: " + ex.Message; }
            sending = false;
            Ready();
        });
        send.HorizontalAlignment = HorizontalAlignment.Left;
        send.Margin = new Thickness(0, 8, 0, 0);
        form.Children.Add(send);
        form.Children.Add(note);

        async void LookAtFiles()
        {
            Check("\uE895", "MutedBrush", "Looking at the files");
            pack = await Task.Run(() => SharedTools.Collect(from!.Folder));
            checks.Children.Clear();
            if (pack.Problem.Length > 0)
                Check(Care, "AccentBrush", pack.Problem);
            else
                Check(Good, "OkBrush", pack.Files.Count + (pack.Files.Count == 1 ? " file" : " files") + " will be shared, " + Math.Max(1, pack.Size / 1024).ToString("N0") + " KB. Your chats and other files stay with you.",
                    Fold("Show the files", Code(string.Join("\n", pack.Files), "Files that will be shared")));
            if (pack.Online.Length > 0)
            {
                var fix = Press("Fix it with Code", "QuietButton", () =>
                {
                    _front.Content = _scroll;
                    Build?.Invoke(from!.Folder, "I want to share this mini-tool. Shared tools have no internet, but this one loads something from there:\n\n" + pack.Online
                        + "\n\nRead HOW-IT-WORKS.md. Put what it needs into this folder as files, or do it without, then try the tool again.", true);
                });
                fix.HorizontalAlignment = HorizontalAlignment.Left;
                Check(Care, "AccentBrush", "It seems to need the internet, which shared tools do not have. That part will not work for others. " + pack.Online, fix);
            }
            else if (pack.Problem.Length == 0)
                Check(Good, "OkBrush", "It loads nothing from the internet.");
            if (pack.UsesAi)
                Check(Good, "OkBrush", "It can ask the AI. Its page says so, because each person uses their own model for it.");
            Ready();
        }

        // ---- both next to each other, or the card below when there is little room
        var side = new StackPanel { Spacing = 12, VerticalAlignment = VerticalAlignment.Top };
        side.Children.Add(Text("This is how others see it", "MutedBrush", 12.5));
        side.Children.Add(preview);
        side.Children.Add(new Border { Style = Look("StatCard"), Padding = new Thickness(14, 12, 14, 12), Child = gets });
        foreach (var box in new[] { name, about, author, url })
            box.TextChanged += (_, _) =>
            {
                ShowCard();
                Ready();
            };
        price.ValueChanged += (_, _) =>
        {
            ShowCard();
            Ready();
        };
        sure.Click += (_, _) => Ready();
        ShowCard();
        Ready();
        if (inside)
            LookAtFiles();
        else
            checks.Children.Add(Fold("How your service is called", Code(HowCalled, "How your service is called")));
        _front.Content = TwoSides(form, side);
    }

    static Expander Fold(string title, FrameworkElement inside) => new() { Header = title, Content = inside, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };

    Button BackHome()
    {
        var back = Press("Back", "QuietButton", () => _front.Content = _scroll, "Back to the list");
        back.HorizontalAlignment = HorizontalAlignment.Left;
        return back;
    }

    // A sign and words next to it.
    static Grid Fact(string glyph, string brush, FrameworkElement words)
    {
        var row = Columns(Fit, Star);
        var sign = new FontIcon { Glyph = glyph, FontSize = 14, Foreground = Res(brush), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 0, 0) };
        AutomationProperties.SetAccessibilityView(sign, AccessibilityView.Raw);
        Put(row, 0, sign);
        Put(row, 1, words);
        return row;
    }

    // The main thing, and something next to it that goes below when the window is small.
    static ScrollViewer TwoSides(FrameworkElement main, FrameworkElement side)
    {
        var grid = new Grid { RowSpacing = 16, Margin = new Thickness(0, 0, 14, 24), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = Star });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = Fit });
        grid.RowDefinitions.Add(new RowDefinition { Height = Fit });
        grid.RowDefinitions.Add(new RowDefinition { Height = Fit });
        grid.Children.Add(main);
        grid.Children.Add(side);
        side.Width = 290;
        void Place(double wide)
        {
            var one = wide < 700;
            Grid.SetColumn(side, one ? 0 : 1);
            Grid.SetRow(side, one ? 1 : 0);
            Grid.SetColumnSpan(side, one ? 2 : 1);
            side.HorizontalAlignment = HorizontalAlignment.Left;
            grid.ColumnSpacing = one ? 0 : 28;
            main.Width = Math.Max(200, one ? Math.Min(620, wide) : Math.Min(620, wide - 290 - 28));
        }
        var page = new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        page.SizeChanged += (_, e) => Place(Math.Min(980, e.NewSize.Width - 14) - 4);
        Place(900);
        return page;
    }

    // A card that is only looked at.
    static Border Face(string name, string by, string about, string right, FrameworkElement cover)
    {
        var words = new StackPanel { Spacing = 2, Margin = new Thickness(12, 10, 12, 12) };
        var title = Text(name, size: 14, bold: true);
        (title.MaxLines, title.TextTrimming) = (2, TextTrimming.CharacterEllipsis);
        words.Children.Add(title);
        words.Children.Add(Text("by " + by, "AccentBrush", 12));
        var says = Text(about, "MutedBrush", 12.5);
        (says.MaxLines, says.TextTrimming, says.Margin) = (2, TextTrimming.CharacterEllipsis, new Thickness(0, 3, 0, 6));
        words.Children.Add(says);
        words.Children.Add(Text(right, "MutedBrush", 12));
        var card = new StackPanel();
        card.Children.Add(cover);
        card.Children.Add(words);
        return new Border { Child = card, Background = Res("CardBrush"), BorderBrush = Res("LineBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9) };
    }

    static async Task<string> Shot(FrameworkElement what)
    {
        var shot = new RenderTargetBitmap();
        await shot.RenderAsync(what, 640, 0);
        if (shot.PixelWidth == 0)
            return "";
        using var stream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, stream, new BitmapPropertySet { ["ImageQuality"] = new BitmapTypedValue(0.9f, Windows.Foundation.PropertyType.Single) });
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)shot.PixelWidth, (uint)shot.PixelHeight, 96, 96, (await shot.GetPixelsAsync()).ToArray());
        await encoder.FlushAsync();
        var bytes = new byte[stream.Size];
        stream.Seek(0);
        await stream.ReadAsync(bytes.AsBuffer(), (uint)bytes.Length, InputStreamOptions.None);
        return "data:image/jpeg;base64," + Convert.ToBase64String(bytes);
    }

    void Sent(bool next, string secret)
    {
        var box = new StackPanel { Spacing = 10, MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Left };
        box.Children.Add(Text(next ? "The new version is on its way" : "Sent. Thank you!", size: 20, bold: true));
        box.Children.Add(Text("We look at it first. Then it is there for everybody. You can see where it stands, and how many people have it, under My tools.", "SoftBrush"));
        var row = new Controls.WrapRow { Margin = new Thickness(0, 6, 0, 0) };
        if (secret.Length > 0)
        {
            box.Children.Add(Text("Your secret. It is shown only now, so please copy it:", "SoftBrush"));
            box.Children.Add(Code(secret, "Your secret"));
            Button copy = null!;
            copy = Press("Copy", "PrimaryButton", () =>
            {
                var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
                data.SetText(secret);
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
                copy.Content = "Copied";
            }, "Copy the secret");
            row.Children.Add(copy);
        }
        row.Children.Add(Press("My tools", secret.Length > 0 ? "QuietButton" : "PrimaryButton", ShowEarnings));
        row.Children.Add(Press("Back to the list", "QuietButton", () => _front.Content = _scroll));
        box.Children.Add(row);
        _front.Content = box;
    }
}
