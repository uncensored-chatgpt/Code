using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

// "Make a tool": say what it should do, and Code builds it. From one box to full control, in three steps.
public sealed partial class MiniToolsPage
{
    // folder, message, send it right away
    public event Action<string, string, bool>? Build;

    static readonly string[] Ideas = ["Turn a photo into pixel art", "Write five captions for a picture", "Make a QR code from a link", "Make my text sound friendly"];

    static readonly (string Kind, string Name, string About, string How)[] Levels =
    [
        ("simple", "Easy", "Say what it does. That is all.",
            "Your tool gets a text box, a place for a picture and a Run button by itself. The work is done by a small script inside the app, so there is nothing to install. It can also ask the AI you chose on the Code page. You can share it with others and sell it."),
        ("page", "My own design", "Its own page, with your buttons and colors.",
            "Your tool is a page you design: games, editors, dashboards, anything a web page can do. It runs inside the app, can ask the AI, and can hand its results to Code. You can share it with others and sell it."),
        ("program", "Full control", "Any language, any library, your own server.",
            "Your tool is a program in any language. It gets the text and picture as JSON and prints its answer as JSON. Programs stay on your PC. Only a web service can be shared with others."),
    ];

    // The message somebody typed is kept while they look at the other levels, or go back.
    MyTools.Wish _wish = new("");

    void ShowMaker()
    {
        var form = new StackPanel { Spacing = 6, Width = 620, MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 14, 24) };
        var back = Press("Back", "QuietButton", () => _front.Content = _scroll, "Back to the list");
        back.HorizontalAlignment = HorizontalAlignment.Left;
        back.Margin = new Thickness(0, 0, 0, 6);
        form.Children.Add(back);
        form.Children.Add(Text("Make a tool", size: 20, bold: true));
        form.Children.Add(Text("You say what it should do. Code builds it and tries it out. Then it is under Mini-tools, ready to use, and Code can use it too.", "MutedBrush"));

        TextBox Box(string label, string hint, string text, int max, bool tall, Panel into)
        {
            var words = Text(label, "SoftBrush", 13);
            words.Margin = new Thickness(0, 8, 0, 0);
            var box = Named(new TextBox { PlaceholderText = hint, Text = text, MaxLength = max, AcceptsReturn = tall, TextWrapping = TextWrapping.Wrap, MinHeight = tall ? 90 : 0, MaxHeight = 260 }, label);
            into.Children.Add(words);
            into.Children.Add(box);
            return box;
        }
        ComboBox Pick(string label, int first, Panel into, params string[] options)
        {
            var words = Text(label, "SoftBrush", 13);
            words.Margin = new Thickness(0, 8, 0, 0);
            var box = Named(new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch }, label);
            foreach (var option in options)
                box.Items.Add(new ComboBoxItem { Content = option });
            box.SelectedIndex = first;
            into.Children.Add(words);
            into.Children.Add(box);
            return box;
        }

        var what = Box("What should it do?", "Turn a photo into pixel art with 32 colors", _wish.What, 4000, true, form);
        var ideas = new Controls.WrapRow { Margin = new Thickness(0, 2, 0, 0) };
        foreach (var idea in Ideas)
        {
            var chip = Press(idea, "QuietButton", () => what.Text = idea, "Idea: " + idea);
            chip.FontSize = 12.5;
            chip.Padding = new Thickness(10, 5, 10, 5);
            ideas.Children.Add(chip);
        }
        form.Children.Add(ideas);

        var levels = Named(new RadioButtons { MaxColumns = 1, Margin = new Thickness(0, 10, 0, 0) }, "How much do you want to decide?");
        foreach (var level in Levels)
        {
            var words = new StackPanel { Margin = new Thickness(4, 0, 0, 6) };
            words.Children.Add(Text(level.Name, bold: true));
            words.Children.Add(Text(level.About, "MutedBrush", 12.5));
            levels.Items.Add(Named(new RadioButton { Content = words }, level.Name));
        }
        form.Children.Add(levels);

        var look = new StackPanel { Spacing = 6 };
        var design = Box("How should it look? (optional)", "Dark, big buttons, a slider for the size", _wish.Look, 2000, true, look);
        var full = new StackPanel { Spacing = 6 };
        var runs = Pick("What is it?", _wish.Kind == "service" ? 1 : 0, full, "A program on my PC", "A web service, which can be put online");
        var language = Box("Language (optional)", "Python, Node, C#, Go or anything else", _wish.Language, 200, false, full);
        var name = Box("Name (optional)", "Pixel maker", _wish.Name, 60, false, full);
        var input = Pick("What goes in?", _wish.Input switch { "text" => 1, "picture" => 2, "both" => 3, _ => 0 }, full, "Code decides", "Text", "A picture", "Text, a picture or both");
        var more = Box("Anything else Code should know (optional)", "Use the Pillow library. Keep the size of the photo.", _wish.More, 4000, true, full);
        form.Children.Add(look);
        form.Children.Add(full);

        var how = Text("", "SoftBrush", 13);
        var rules = Code("", "The rules for Code");
        var inside = new StackPanel { Spacing = 10 };
        inside.Children.Add(how);
        inside.Children.Add(Text("These are the rules Code follows. They are also in the tool's folder.", "MutedBrush", 12.5));
        inside.Children.Add(rules);

        var note = Text("", "AccentBrush");
        Button build = null!;
        string Kind() => levels.SelectedIndex switch { 1 => "page", 2 => runs.SelectedIndex == 1 ? "service" : "program", _ => "simple" };
        MyTools.Wish Wish()
        {
            var kind = Kind();
            var all = kind is "program" or "service";
            return new(what.Text, kind, all ? name.Text : "", all ? input.SelectedIndex switch { 1 => "text", 2 => "picture", 3 => "both", _ => "" } : "", kind == "page" ? design.Text : "", all ? language.Text : "", all ? more.Text : "");
        }
        void Fit()
        {
            var kind = Kind();
            look.Visibility = kind == "page" ? Visibility.Visible : Visibility.Collapsed;
            full.Visibility = levels.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
            how.Text = Levels[Math.Max(0, levels.SelectedIndex)].How;
            rules.Text = MyTools.Rules(kind);
            build.IsEnabled = what.Text.Trim().Length > 0;
            _wish = Wish() with { Name = name.Text, Look = design.Text, Language = language.Text, More = more.Text };
        }
        build = Press("Build it with Code", "PrimaryButton", () =>
        {
            try
            {
                var wish = Wish();
                var folder = AgentPage.NewProjectFolder(wish.Name.Trim().Length > 0 ? wish.Name : wish.What.Split('\n')[0]);
                var message = MyTools.Create(folder, wish);
                _wish = new("");
                _front.Content = _scroll;
                Build?.Invoke(folder, message, true);
            }
            catch (Exception ex) { note.Text = "The folder for the tool could not be made: " + ex.Message; }
        });
        build.HorizontalAlignment = HorizontalAlignment.Left;
        build.Margin = new Thickness(0, 10, 0, 0);
        form.Children.Add(build);
        form.Children.Add(note);
        form.Children.Add(new Expander
        {
            Header = "How it works", Content = inside, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
        });
        if (_seen?.CanSubmit == true)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 14, 0, 0) };
            row.Children.Add(Text("Is your web service online already?", "MutedBrush", 13));
            row.Children.Add(Press("Share it", "QuietButton", ShowShare));
            form.Children.Add(row);
        }

        levels.SelectedIndex = _wish.Kind switch { "page" => 1, "program" or "service" => 2, _ => 0 };
        Fit();
        levels.SelectionChanged += (_, _) => Fit();
        runs.SelectionChanged += (_, _) => Fit();
        input.SelectionChanged += (_, _) => Fit();
        foreach (var box in new[] { what, design, language, name, more })
            box.TextChanged += (_, _) => Fit();
        _front.Content = new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    // ------------------------------------------------------------------ the ones that are there

    readonly Dictionary<string, (MyTools.Tool Tool, OwnToolView View)> _pages = new(StringComparer.OrdinalIgnoreCase);

    public void OpenMine(string folder)
    {
        var tool = MyTools.Read(folder);
        if (tool.Problem.Length > 0 || MyTools.Untouched(tool))
        {
            ShowUnready(tool);
            return;
        }
        if (tool.Page)
        {
            // Opened anew each time, so it shows what Code changed. What the page keeps for itself stays.
            ClosePage(folder);
            var page = new OwnToolView(tool, OwnButtons(tool, () => ClosePage(folder)));
            page.UseInCode += (file, text) => UseInCode?.Invoke(file, text);
            _pages[folder] = (tool, page);
            _front.Content = page;
            return;
        }
        if (_views.TryGetValue(tool.Id, out var view) && !view.Working && view.Own != tool)
        {
            _views.Remove(tool.Id);
            view = null;
        }
        if (view == null)
        {
            _views[tool.Id] = view = new MiniToolView(tool, OwnButtons(tool, null));
            view.UseInCode += (file, text) => UseInCode?.Invoke(file, text);
            view.ShowChat(tool.Example.Length > 0 ? tool.Example : Example(tool.Id, tool.Name, tool.Input), words => AskInCode(tool.Id, words));
            view.Fix += why => Build?.Invoke(tool.Folder, "My mini-tool in this folder stopped with this message:\n\n" + why + "\n\nRead HOW-IT-WORKS.md, find the cause, fix it and try it again.", true);
        }
        _front.Content = view;
    }

    void ClosePage(string folder)
    {
        if (_pages.Remove(folder, out var open))
            open.View.Close();
    }

    FrameworkElement OwnButtons(MyTools.Tool tool, Action? left)
    {
        var row = new Controls.WrapRow();
        row.Children.Add(Press("Back", "QuietButton", () =>
        {
            left?.Invoke();
            _front.Content = _scroll;
            Load();
        }, "Back to the list"));
        row.Children.Add(Press("Change it with Code", "QuietButton", () =>
        {
            left?.Invoke();
            _front.Content = _scroll;
            Build?.Invoke(tool.Folder, "Change my mini-tool in this folder (HOW-IT-WORKS.md says how it works): ", false);
        }));
        if (_seen?.CanSubmit == true && tool.Problem.Length == 0 && !MyTools.Untouched(tool))
            row.Children.Add(Press(Shared(tool) is { Status: "live" } ? "Share the new version" : "Share it", "PrimaryButton", () =>
            {
                left?.Invoke();
                Share(tool);
            }));
        var more = new Button { Content = "More", Style = Look("QuietButton"), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(more, "More for " + tool.Name);
        var menu = new MenuFlyout();
        void Item(string label, Action click)
        {
            var item = new MenuFlyoutItem { Text = label };
            item.Click += (_, _) => click();
            menu.Items.Add(item);
        }
        if (tool.Problem.Length == 0)
            Item("Change its card", () => ChangeCard(tool, left));
        Item("Open its folder", () =>
        {
            if (!OneCopy.TestCopy)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe") { ArgumentList = { tool.Folder }, UseShellExecute = false });
        });
        Item("Take it off the list", () => TakeOff(tool, left));
        more.Flyout = menu;
        row.Children.Add(more);
        return row;
    }

    // What the catalog shows of it.
    async void ChangeCard(MyTools.Tool tool, Action? left)
    {
        var body = new StackPanel { Spacing = 6, Width = 420 };
        TextBox Box(string label, string text, int max)
        {
            var box = Named(new TextBox { Text = text, MaxLength = max, TextWrapping = TextWrapping.Wrap }, label);
            body.Children.Add(Text(label, "SoftBrush", 13));
            body.Children.Add(box);
            return box;
        }
        MiniTools.Picture? thumb = null;
        var cover = new Border { Height = 150, CornerRadius = new CornerRadius(8) };
        var had = MyTools.Thumb(tool.Folder);
        cover.Child = Cover(tool.Id, "\uE943", had == null ? null : () => FromFile(had), 150);
        var note = Text("", "AccentBrush");
        body.Children.Add(cover);
        body.Children.Add(Press("Choose a picture", "QuietButton", async () =>
        {
            try
            {
                if (await ChoosePicture() is not { Length: > 0 } path)
                    return;
                var chosen = thumb = await MiniTools.ReadFile(path, 640, redraw: true);
                cover.Child = Cover(tool.Id, "\uE943", () => Read(chosen.Bytes, false), 150);
            }
            catch (MiniTools.Refused ex) { note.Text = ex.Message; }
            catch (Exception) { note.Text = "That picture could not be opened."; }
        }));
        var name = Box("Name", tool.Name, 60);
        var about = Box("What it does", tool.About, 300);
        var author = Box("Made by", tool.Author, 40);
        var example = Box("How to ask for it in chat", tool.Example, 200);
        body.Children.Add(note);
        var dialog = new ContentDialog { Title = "Change its card", Content = new ScrollViewer { Content = body }, PrimaryButtonText = "Save", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary, XamlRoot = XamlRoot };
        dialog.PrimaryButtonClick += (_, e) =>
        {
            try { MyTools.Card(tool.Folder, name.Text, about.Text, author.Text, example.Text, thumb); }
            catch (Exception ex)
            {
                note.Text = "It could not be saved: " + ex.Message;
                e.Cancel = true;
            }
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;
        left?.Invoke();
        _front.Content = _scroll;
        FillCards();
    }

    async void TakeOff(MyTools.Tool tool, Action? left)
    {
        var sure = new ContentDialog
        {
            Title = "Take " + tool.Name + " off the list?", Content = Text("Its folder and files stay on your PC:\n" + tool.Folder, "SoftBrush"), PrimaryButtonText = "Take it off", CloseButtonText = "Keep it", XamlRoot = XamlRoot,
        };
        if (await sure.ShowAsync() != ContentDialogResult.Primary)
            return;
        left?.Invoke();
        if (_views.Remove(tool.Id, out var view))
            view.Stop();
        ToolRunner.Restart(tool.Folder);
        MyTools.Forget(tool.Folder);
        _front.Content = _scroll;
        Load();
    }

    void ShowUnready(MyTools.Tool tool)
    {
        var box = new StackPanel { Spacing = 10, MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Left };
        box.Children.Add(OwnButtons(tool, null));
        box.Children.Add(Text(tool.Name, size: 20, bold: true));
        box.Children.Add(Text(tool.Problem.Length > 0 ? tool.Problem : "Code has not built this one yet.", "SoftBrush"));
        var go = Press("Build it with Code", "PrimaryButton", () =>
        {
            _front.Content = _scroll;
            Build?.Invoke(tool.Folder, (tool.Problem.Length > 0 ? "My mini-tool in this folder is not ready: " + tool.Problem : "Build the mini-tool in this folder: " + tool.About)
                + "\n\nRead HOW-IT-WORKS.md first and keep to it. Then try the tool and fix what is wrong.", true);
        });
        go.HorizontalAlignment = HorizontalAlignment.Left;
        box.Children.Add(go);
        _front.Content = box;
    }
}
