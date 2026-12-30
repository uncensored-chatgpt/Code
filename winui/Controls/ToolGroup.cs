using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace NoFilterGPT.Code.Controls;

// A run of tool calls shown as one line: "12 actions · Read 4 · Edit 6 · Run 2    Edit app.js".
// Click it to see the individual rows (and the model's thinking between them). A single call is shown as itself.
public sealed class ToolGroup : StackPanel
{
    readonly Grid _header = new() { ColumnSpacing = 8, Padding = new Thickness(4, 4, 8, 4), CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
    readonly FontIcon _chevron = new() { Glyph = "\uE76C", FontSize = 9, VerticalAlignment = VerticalAlignment.Center };
    readonly ProgressRing _spinner = new() { Width = 12, Height = 12, MinWidth = 0, MinHeight = 0, IsActive = false, Visibility = Visibility.Collapsed };
    readonly Ellipse _dot = new() { Width = 7, Height = 7, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _title = new() { FontSize = 12.5, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock _latest = new() { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, HorizontalAlignment = HorizontalAlignment.Right };
    readonly StackPanel _body = new() { Spacing = 2 };
    readonly List<Step> _steps = [];

    // A step of a chat that was opened again. Its row is only made when somebody opens the group or searches for something in it.
    sealed class Step
    {
        public ToolCard? Card;
        public string Name = "", Output = "", Diff = "";
        public System.Text.Json.JsonElement Arguments;
        string? _args;
        public string Args => _args ??= Services.JsonOpts.Pretty(Arguments);
        public string Verb => Card?.VerbText ?? ToolCard.Verb(Name);
        public bool Running => Card?.IsRunning == true;
        public bool Failed => Card?.Failed ?? ToolCard.LooksFailed(Output);
        public string Target => Card?.Target ?? ToolCard.PrimaryArg(Name, Args);
    }
    bool _open;

    public ToolGroup()
    {
        var res = Application.Current.Resources;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        _chevron.Foreground = (Brush)res["MutedBrush"];
        _spinner.Foreground = (Brush)res["AccentBrush"];
        _title.Foreground = (Brush)res["SoftBrush"];
        _title.FontFamily = (FontFamily)res["MonoFont"];
        _latest.Foreground = (Brush)res["MutedBrush"];
        _latest.FontFamily = (FontFamily)res["MonoFont"];
        _header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        _header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        _header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var status = new Grid { Width = 12, Height = 12, VerticalAlignment = VerticalAlignment.Center };
        status.Children.Add(_spinner);
        status.Children.Add(_dot);
        Grid.SetColumn(status, 1);
        Grid.SetColumn(_title, 2);
        Grid.SetColumn(_latest, 3);
        _header.Children.Add(_chevron);
        _header.Children.Add(status);
        _header.Children.Add(_title);
        _header.Children.Add(_latest);
        _header.Tapped += (_, _) =>
        {
            _open = !_open;
            Refresh();
        };
        _header.PointerEntered += (_, _) => _header.Background = (Brush)Application.Current.Resources["CardBrush"];
        _header.PointerExited += (_, _) => _header.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        Children.Add(_header);
        Children.Add(_body);
        Refresh();
    }

    public void Add(ToolCard card)
    {
        MakeRows();         // stored steps come first
        _steps.Add(new Step { Card = card });
        _made = _steps.Count;
        _body.Children.Add(card);
        card.Changed += Refresh;
        Refresh();
    }

    public void AddStored(string name, System.Text.Json.JsonElement arguments, string output, string diff) =>
        _steps.Add(new Step { Name = name, Arguments = arguments, Output = output, Diff = diff });

    // Call once all stored steps are in.
    public void Settle() => Refresh();

    void MakeRows() => MakeRows(double.MaxValue);

    // Makes rows for that many milliseconds. True = all of them are there.
    public bool MakeRows(double ms)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var made = false;
        for (var i = _made; i < _steps.Count; i++)
        {
            if (made && clock.Elapsed.TotalMilliseconds >= ms)
                return false;
            _made = i + 1;
            var step = _steps[i];
            if (step.Card != null)
                continue;
            made = true;
            var card = new ToolCard();
            card.Set(step.Name, step.Args, step.Output, ToolCard.ShouldOpen(step.Output));
            if (step.Diff.Length > 0)
                card.SetDiff(step.Diff);
            card.Changed += Refresh;
            step.Card = card;
            _body.Children.Add(card);
        }
        if (made)
            RowsMade?.Invoke(this);
        return true;
    }

    int _made;      // up to here every step has its row

    // ---- for searching the chat ----

    public event Action<ToolGroup>? RowsMade;
    public int Count => _steps.Count;
    public bool Drawn => _made >= _steps.Count;
    public IEnumerable<UIElement> Rows => _body.Children;

    // The texts of a step whose row may not be made yet.
    public IEnumerable<(int Part, string Text)> PartsWith(int step, string words, string escaped) =>
        _steps[step].Card?.PartsWith(words, escaped) ?? ToolCard.PartsWith(_steps[step].Name, _steps[step].Args, _steps[step].Output, _steps[step].Diff, words, escaped);

    public ToolCard? MadeRow(int step) => _steps[step].Card;

    public ToolCard RowAt(int step)
    {
        MakeRows();
        return _steps[step].Card!;
    }

    public void Reveal()
    {
        if (_open)
            return;
        _open = true;
        Refresh();
    }

    // The model's thinking between two calls belongs with them, not in the main flow.
    public void AddNote(UIElement note)
    {
        MakeRows();
        _body.Children.Add(note);
    }

    void Refresh()
    {
        var res = Application.Current.Resources;
        var grouped = _steps.Count >= 2;
        if (!grouped || _open)
            MakeRows();
        _header.Visibility = grouped ? Visibility.Visible : Visibility.Collapsed;
        _body.Visibility = !grouped || _open ? Visibility.Visible : Visibility.Collapsed;
        _body.Margin = grouped ? new Thickness(14, 0, 0, 4) : new Thickness(0);
        if (!grouped)
            return;
        _chevron.Glyph = _open ? "\uE70D" : "\uE76C";
        var running = _steps.Any(c => c.Running);
        var failed = _steps.Count(c => c.Failed);
        _spinner.IsActive = running;
        _spinner.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        _dot.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        _dot.Fill = (Brush)res[failed > 0 ? "AccentBrush" : "OkBrush"];
        var kinds = _steps.GroupBy(c => c.Verb).OrderByDescending(g => g.Count()).Select(g => g.Key + " " + g.Count());
        _title.Text = _steps.Count + " actions \u00b7 " + string.Join(" \u00b7 ", kinds) + (failed > 0 ? " \u00b7 " + failed + " failed" : "");
        var last = _steps[^1];
        _latest.Text = _open ? "" : last.Verb + " " + last.Target;
    }
}
