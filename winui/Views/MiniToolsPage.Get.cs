using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

// Getting a tool that another user shared, opening it, and what the reviewer needs to decide about one.
public sealed partial class MiniToolsPage
{
    FrameworkElement? _offerPage;
    string _offered = "";

    async void OpenShared(MiniTools.Service s, bool trying = false)
    {
        if (!trying && !s.Has && !s.Mine)
        {
            ShowOffer(s);
            return;
        }
        try
        {
            var tool = await SharedTools.Ready(s, trying);
            var row = new Controls.WrapRow();
            void Home()
            {
                ClosePage(tool.Folder);
                _front.Content = _scroll;
                Load();
            }
            row.Children.Add(Press("Back", "QuietButton", Home, "Back to the list"));
            if (trying)
            {
                row.Children.Add(Press("Approve", "PrimaryButton", () =>
                {
                    Home();
                    Decide(s, "approve");
                }, "Approve " + s.Name));
                row.Children.Add(Press("Look at the code", "QuietButton", () => ShowCode(s)));
                row.Children.Add(Press("Decline", "QuietButton", () => Decline(s, Home), "Decline " + s.Name));
            }
            else if (!s.Mine)
                row.Children.Add(Press("Report", "QuietButton", () => Report(s), "Report a problem with " + s.Name));
            if (tool.Page)
            {
                ClosePage(tool.Folder);
                var page = new OwnToolView(tool, row);
                page.UseInCode += (file, text) => UseInCode?.Invoke(file, text);
                _pages[tool.Folder] = (tool, page);
                _front.Content = page;
                return;
            }
            if (_views.Remove(s.Id, out var before))
                before.Stop();
            var view = _views[s.Id] = new MiniToolView(tool, row);
            view.UseInCode += (file, text) => UseInCode?.Invoke(file, text);
            if (!trying)
                view.ShowChat(s.Example.Length > 0 ? s.Example : Example(s.Id, s.Name, s.Input), words => AskInCode(s.Id, words));
            _front.Content = view;
            FillCards();        // its card can be switched on for the chat now
        }
        catch (MiniTools.Refused ex) { await Tell(s.Name, ex.Message); }
        catch (Exception ex) { await Tell(s.Name, "It could not be opened: " + ex.Message); }
    }

    async Task Tell(string title, string text)
    {
        try { await new ContentDialog { Title = title, Content = Text(text, "SoftBrush"), CloseButtonText = "Close", XamlRoot = XamlRoot }.ShowAsync(); }
        catch (Exception) { }       // another window of the app is open already
    }

    void ShowOffer(MiniTools.Service s)
    {
        var poor = s.PriceCents > 0 && (_seen?.Balance ?? 0) < s.PriceCents;
        var main = new StackPanel { Spacing = 10 };
        main.Children.Add(BackHome());
        main.Children.Add(new Border { CornerRadius = new CornerRadius(10), Child = Cover(s.Id, s.Kind == "page" ? "\uE7C3" : "\uE943", s.HasThumb ? () => FromServer(s.Id) : null, 190) });
        main.Children.Add(Text(s.Name, size: 24, bold: true));
        main.Children.Add(Text("by " + (s.Author.Length > 0 ? s.Author : "a user") + (s.Uses > 0 ? " · " + s.Uses + (s.Uses == 1 ? " person has it" : " people have it") : ""), "AccentBrush", 13));
        main.Children.Add(Text(s.About, size: 15));
        if (s.Kind == "simple" && s.Example.Length > 0)
            main.Children.Add(Text("In chat: \u201C" + s.Example + "\u201D", "SoftBrush", 13));

        var box = new StackPanel { Spacing = 10 };
        box.Children.Add(Text(s.PriceCents == 0 ? "Free" : MiniTools.Money(s.PriceCents), size: 26, bold: true));
        box.Children.Add(Text(s.PriceCents == 0 ? "Yours to keep." : "Pay once. Yours to keep, with every new version.", "MutedBrush", 12.5));
        var note = Text("", "AccentBrush", 13);
        note.Visibility = Visibility.Collapsed;
        Button get = null!;
        get = Press(poor ? "Add credits" : "Get it", "PrimaryButton", async () =>
        {
            if (poor)
            {
                Buy("balance");
                return;
            }
            (get.IsEnabled, note.Visibility) = (false, Visibility.Collapsed);
            try
            {
                await MiniTools.Get(s);
                _offerPage = null;
                OpenShared(s with { Has = true });
                Load();
                return;
            }
            catch (MiniTools.Refused ex) { (note.Text, note.Visibility) = (ex.Message, Visibility.Visible); }
            get.IsEnabled = true;
        }, poor ? "Add credits" : "Get " + s.Name + (s.PriceCents > 0 ? " for " + MiniTools.Money(s.PriceCents) : " for free"));
        get.HorizontalAlignment = HorizontalAlignment.Stretch;
        box.Children.Add(get);
        if (s.PriceCents > 0 && _seen?.Balance is { } have)
            box.Children.Add(Text("Your balance: " + MiniTools.Money(have) + (poor ? ". That is not enough yet." : ""), "MutedBrush", 12.5));
        box.Children.Add(note);

        var side = new StackPanel { Spacing = 10, VerticalAlignment = VerticalAlignment.Top };
        side.Children.Add(new Border { Style = Look("StatCard"), Padding = new Thickness(16, 14, 16, 14), Child = box });
        side.Children.Add(Fact("\uE72E", "SoftBrush", Text("Runs on your PC, inside the app. It has no internet and cannot see your files.", "SoftBrush", 13)));
        side.Children.Add(Fact("\uE73E", "SoftBrush", Text("We looked at it before it came here.", "SoftBrush", 13)));
        if (s.UsesAi)
            side.Children.Add(Fact("\uE99A", "SoftBrush", Text("It can ask the AI you chose on the Code page. That counts like asking it yourself.", "SoftBrush", 13)));
        var report = Press("Report a problem", "GhostButton", () => Report(s), "Report a problem with " + s.Name);
        report.HorizontalAlignment = HorizontalAlignment.Left;
        side.Children.Add(report);
        _offered = s.Id;
        _front.Content = _offerPage = TwoSides(main, side);
    }

    // After buying credits the button changes.
    void FreshOffer()
    {
        if (_offerPage != null && ReferenceEquals(_front.Content, _offerPage) && _seen?.Services.FirstOrDefault(s => s.Id == _offered) is { Has: false } now)
            ShowOffer(now);
    }

    async Task<string?> AskWhy(string title, string hint, string button)
    {
        var why = Named(new TextBox { PlaceholderText = hint, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 90, MaxHeight = 220, MaxLength = 300, Width = 400 }, title);
        var dialog = new ContentDialog { Title = title, Content = why, PrimaryButtonText = button, CloseButtonText = "Cancel", IsPrimaryButtonEnabled = false, XamlRoot = XamlRoot };
        why.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = why.Text.Trim().Length >= 3;
        try { return await dialog.ShowAsync() == ContentDialogResult.Primary ? why.Text.Trim() : null; }
        catch (Exception) { return null; }
    }

    async void Report(MiniTools.Service s)
    {
        if (await AskWhy("What is wrong with " + s.Name + "?", "It does not work, or does something it should not", "Send to NoFilterGPT") is not { } why)
            return;
        try
        {
            await MiniTools.Report(s, why);
            await Tell("Thank you", "We will look at it.");
        }
        catch (MiniTools.Refused ex) { await Tell("Report a problem", ex.Message); }
    }

    // ------------------------------------------------------------------ for the reviewer

    async void Decline(MiniTools.Service s, Action? after = null)
    {
        if (await AskWhy("Why is " + s.Name + " not approved?", "The maker reads this", "Decline it") is not { } why)
            return;
        after?.Invoke();
        Decide(s, "decline", why);
    }

    // Every file as text, before others get the tool.
    async void ShowCode(MiniTools.Service s)
    {
        try
        {
            await SharedTools.Ready(s, trying: true);
            var files = await Task.Run(() => SharedTools.Texts(SharedTools.Folder(s.Id)));
            var text = Code("", "Code of " + s.Name);
            text.Height = 420;
            var pick = Named(new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch }, "File");
            foreach (var f in files)
                pick.Items.Add(f.Name);
            pick.SelectionChanged += (_, _) => text.Text = pick.SelectedIndex >= 0 ? files[pick.SelectedIndex].Text : "";
            pick.SelectedIndex = files.Count > 0 ? 0 : -1;
            var body = new StackPanel { Spacing = 8, Width = 460 };
            body.Children.Add(pick);
            body.Children.Add(text);
            await new ContentDialog { Title = "The code of " + s.Name, Content = body, CloseButtonText = "Close", XamlRoot = XamlRoot }.ShowAsync();
        }
        catch (MiniTools.Refused ex) { await Tell(s.Name, ex.Message); }
        catch (Exception) { }       // another window of the app is open already
    }
}
