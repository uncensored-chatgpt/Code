using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

// "My tools": what the user made and shares, how it does, and what it earns.
public sealed partial class MiniToolsPage
{
    int _earnAsked;

    async void ShowEarnings()
    {
        var list = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 14, 24), MaxWidth = 980 };
        var page = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        _front.Content = page;
        await FillEarnings(list, page);
    }

    async Task FillEarnings(StackPanel list, ScrollViewer page, string said = "")
    {
        var mine = ++_earnAsked;
        void Top()
        {
            list.Children.Clear();
            list.Children.Add(BackHome());
            var top = Columns(Star, Fit);
            Put(top, 0, Text("My tools", size: 20, bold: true));
            Put(top, 1, Press("Make a tool", "PrimaryButton", ShowMaker));
            list.Children.Add(top);
        }
        if (list.Children.Count == 0)
        {
            Top();
            list.Children.Add(Text("Loading", "MutedBrush"));
        }
        MiniTools.Earnings? got = null;
        var error = "";
        try { got = await MiniTools.Maker(); }
        catch (MiniTools.Refused ex) { error = ex.Message; }
        if (mine != _earnAsked || !ReferenceEquals(_front.Content, page))
            return;
        Top();
        void Again(string words = "") => _ = FillEarnings(list, page, words);
        if (got == null)
        {
            list.Children.Add(Text(error, "SoftBrush"));
            var again = Press("Try again", "PrimaryButton", () => Again());
            again.HorizontalAlignment = HorizontalAlignment.Left;
            list.Children.Add(again);
            return;
        }
        if (said.Length > 0)
            list.Children.Add(Text(said, "OkBrush", bold: true));
        if (got.Tools.Count == 0 && got.Sales == 0)
            list.Children.Add(HowItGoes(got.Share));
        else if (got.Share > 0 || got.Earned > 0)
            Money(list, got, Again);

        // ---- the tools
        var local = MyTools.All();
        if (got.Tools.Count > 0)
            list.Children.Add(Head("Shared by you"));
        foreach (var tool in got.Tools)
        {
            var id = tool.Service.Replaces.Length > 0 ? tool.Service.Replaces : tool.Service.Id;
            var folder = _settings.SharedAs.FirstOrDefault(p => p.Value == id).Key;
            list.Children.Add(MadeRow(tool, local.FirstOrDefault(t => t.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase)), () => Again()));
        }
        var there = got.Tools.Where(t => t.Service.Status is "live" or "waiting").Select(t => t.Service.Id).ToHashSet();
        var rest = local.Where(t => t.Problem.Length == 0 && !MyTools.Untouched(t) && !(_settings.SharedAs.TryGetValue(t.Folder, out var id) && there.Contains(id))).ToList();
        if (rest.Count > 0 && _seen?.CanSubmit == true)
        {
            list.Children.Add(Head("Only on this PC"));
            foreach (var tool in rest)
            {
                var row = Row(Cover(tool.Id, tool.Page ? "\uE7C3" : "\uE943", MyTools.Thumb(tool.Folder) is { } file ? () => FromFile(file) : null, 54), out var words);
                words.Children.Add(Text(tool.Name, bold: true));
                words.Children.Add(Text(tool.About, "MutedBrush", 12.5));
                Put(row, 2, Press("Share it", "PrimaryButton", () => Share(tool), "Share " + tool.Name));
                list.Children.Add(new Border { Style = Look("StatCard"), Padding = new Thickness(12, 10, 12, 10), Child = row });
            }
        }

        if (got.Recent.Count == 0)
            return;
        list.Children.Add(Head("Last sales"));
        var sales = new StackPanel { Spacing = 8 };
        foreach (var sale in got.Recent)
        {
            var row = Columns(Star, Fit);
            var when = DateTime.TryParse(sale.At, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? " · " + at.ToString("d MMM, HH:mm", CultureInfo.InvariantCulture) : "";
            Put(row, 0, Text(sale.Name + (sale.Bought ? ", bought" : ", used") + " for " + MiniTools.Money(sale.Cents) + when, "SoftBrush", 13));
            Put(row, 1, Text("+" + MiniTools.Money(sale.Yours), size: 13, bold: true));
            sales.Children.Add(row);
        }
        list.Children.Add(new Border { Style = Look("StatCard"), Padding = new Thickness(16, 12, 16, 12), Child = sales });
    }

    void Money(StackPanel list, MiniTools.Earnings got, Action<string> again)
    {
        var cells = new Controls.CardGrid { Least = 190 };
        void Cell(string label, string value, string below, FrameworkElement? button = null)
        {
            var box = new StackPanel { Spacing = 3 };
            box.Children.Add(Text(label, "MutedBrush", 12.5));
            box.Children.Add(Text(value, size: 24, bold: true));
            box.Children.Add(Text(below, "MutedBrush", 12.5));
            if (button != null)
                box.Children.Add(button);
            cells.Children.Add(new Border { Style = Look("StatCard"), Padding = new Thickness(16, 12, 16, 14), Child = box });
        }
        Button? move = null;
        if (got.Ready > 0)
        {
            move = Press("Move to my balance", "PrimaryButton", async () =>
            {
                move!.IsEnabled = false;
                try
                {
                    again(MiniTools.Money(await MiniTools.Claim()) + " is now on your balance.");
                    Load();
                }
                catch (MiniTools.Refused ex) { again(ex.Message); }
            });
            move.Margin = new Thickness(0, 6, 0, 0);
        }
        Cell("Ready for you", MiniTools.Money(got.Ready), got.Ready > 0 ? "Yours to use" : "Nothing to move yet", move);
        Cell("On its way", MiniTools.Money(got.Held), "Ready " + got.HoldDays + (got.HoldDays == 1 ? " day" : " days") + " after each sale");
        Cell("Earned in all", MiniTools.Money(got.Earned), got.Sales + (got.Sales == 1 ? " sale" : " sales") + ", " + got.Share + "% of each is yours");
        list.Children.Add(cells);
        if (got.Days.Count > 0)
            list.Children.Add(Chart(got));
        list.Children.Add(Text(NoCash, "MutedBrush", 12.5));
    }

    // Make, share, earn.
    static Border HowItGoes(int share)
    {
        var steps = new Controls.CardGrid { Least = 200, Gap = 20 };
        foreach (var (glyph, name, about) in new[]
        {
            ("\uE90F", "Make", "Say what your tool should do. Code builds it for you, and you try it here."),
            ("\uE72D", "Share", "Give it a picture and a price, or make it free. We look at it, then everybody finds it."),
            ("\uE8C7", "Earn", share > 0 ? "You get " + share + "% each time somebody buys it. This page shows how it goes." : "This page shows how many people have it. " + Personal),
        })
        {
            var box = new StackPanel { Spacing = 6 };
            var sign = new FontIcon { Glyph = glyph, FontSize = 24, Foreground = Res("AccentBrush"), HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetAccessibilityView(sign, AccessibilityView.Raw);
            box.Children.Add(sign);
            box.Children.Add(Text(name, size: 16, bold: true));
            box.Children.Add(Text(about, "MutedBrush", 13));
            steps.Children.Add(box);
        }
        var all = new StackPanel { Spacing = 14 };
        all.Children.Add(steps);
        if (share > 0)
            all.Children.Add(Text(NoCash, "MutedBrush", 12.5));
        return new Border { Style = Look("StatCard"), Padding = new Thickness(18, 16, 18, 16), Child = all };
    }

    static Grid Row(FrameworkElement cover, out StackPanel words)
    {
        var row = Columns(Fit, Star, Fit);
        cover.Width = 96;
        Put(row, 0, new Border { CornerRadius = new CornerRadius(6), Child = cover, VerticalAlignment = VerticalAlignment.Center });
        words = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        Put(row, 1, words);
        return row;
    }

    Border MadeRow(MiniTools.MadeTool made, MyTools.Tool? local, Action again)
    {
        var s = made.Service;
        var row = Row(Cover(s.Id, s.Kind == "page" ? "\uE7C3" : "\uE943", s.HasThumb ? () => FromServer(s.Id) : null, 54), out var words);
        words.Children.Add(Text(s.Name + " · " + Price(s), bold: true));
        var (state, brush) = s.Status switch
        {
            "live" => ("Live", "OkBrush"),
            "waiting" => (s.Replaces.Length > 0 ? "New version, waiting for approval" : "Waiting for approval", "SoftBrush"),
            "declined" => ("Not approved", "AccentBrush"),
            "removed" => ("Taken off by NoFilterGPT", "AccentBrush"),
            _ => ("Not on the list any more", "MutedBrush"),
        };
        words.Children.Add(Text("\u25CF " + state, brush, 12.5));
        if (s.Status is "live" or "off")
            words.Children.Add(Text((s.Shared ? made.People + (made.People == 1 ? " person has it" : " people have it") : "Used " + s.Uses + (s.Uses == 1 ? " time" : " times"))
                + (made.Earned > 0 ? " · " + MiniTools.Money(made.Earned) + " earned" : made.Paid > 0 ? " · " + MiniTools.Money(made.Paid) + " paid by users" : ""), "MutedBrush", 12.5));
        if (s.Note.Length > 0)
            words.Children.Add(Text("We said: " + s.Note, "SoftBrush", 13));
        var buttons = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        if (local != null && s.Status is "live" or "declined" && local != null && _seen?.CanSubmit == true)
            buttons.Children.Add(Press(s.Status == "live" ? "New version" : "Send it again", "QuietButton", () => Share(local), (s.Status == "live" ? "New version of " : "Send again ") + s.Name));
        if (s.Status is "live" or "waiting")
            buttons.Children.Add(TakeOff(s, again));
        Put(row, 2, buttons);
        return new Border { Style = Look("StatCard"), Padding = new Thickness(12, 10, 12, 10), Child = row };
    }

    // The last 30 days, one thin column a day.
    static Border Chart(MiniTools.Earnings got)
    {
        const int Days = 30;
        const double Tall = 84;
        static string Date(DateOnly d) => d.ToString("d MMM", CultureInfo.InvariantCulture);
        var first = got.Today.AddDays(1 - Days);
        var values = Enumerable.Range(0, Days).Select(i => (Day: first.AddDays(i), Cents: got.Days.GetValueOrDefault(first.AddDays(i)))).ToList();
        var best = values.MaxBy(v => v.Cents);
        var sum = values.Sum(v => v.Cents);
        var bars = new Grid { Height = Tall };
        foreach (var (v, i) in values.Select((v, i) => (v, i)))
        {
            bars.ColumnDefinitions.Add(new ColumnDefinition { Width = Star });
            // The whole height answers the mouse, not only the column.
            var spot = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Padding = new Thickness(1, 0, 1, 0) };
            spot.Children.Add(new Border
            {
                Height = v.Cents > 0 ? Math.Max(5, Tall * v.Cents / best.Cents) : 1, MaxWidth = v.Cents > 0 ? 20 : double.PositiveInfinity, VerticalAlignment = VerticalAlignment.Bottom,
                CornerRadius = v.Cents > 0 ? new CornerRadius(4, 4, 0, 0) : new CornerRadius(0), Background = Res(v.Cents > 0 ? "AccentBrush" : "LineBrush"),
            });
            ToolTipService.SetToolTip(spot, Date(v.Day) + ": " + MiniTools.Money(v.Cents));
            Grid.SetColumn(spot, i);
            bars.Children.Add(spot);
        }
        var box = new StackPanel { Spacing = 8 };
        var head = Columns(Star, Fit);
        Put(head, 0, Text("Last 30 days: " + MiniTools.Money(sum), bold: true));
        if (sum > 0)
            Put(head, 1, Text("Best day: " + MiniTools.Money(best.Cents) + " on " + Date(best.Day), "MutedBrush", 12.5));
        box.Children.Add(head);
        box.Children.Add(Named(bars, "Earned each day in the last 30 days, " + MiniTools.Money(sum) + " in all"));
        var foot = Columns(Star, Fit);
        Put(foot, 0, Text(Date(first), "MutedBrush", 12));
        Put(foot, 1, Text(Date(got.Today), "MutedBrush", 12));
        box.Children.Add(foot);
        return new Border { Style = Look("StatCard"), Padding = new Thickness(16, 12, 16, 12), Child = box };
    }
}
