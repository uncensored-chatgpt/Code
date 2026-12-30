using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace NoFilterGPT.Code.Controls;

// One compact transcript row per tool call: chevron, status, verb, main argument, short result.
// Output stays collapsed under the row until the chevron/row is clicked.
public sealed partial class ToolCard : UserControl
{
    const int MaxShown = Services.ChatIndex.MaxShown;
    const int MaxKept = 80000;
    const int MaxArgsShown = Services.ChatIndex.MaxArgsShown;
    string _out = "";
    int _lines;
    string _name = "", _args = "", _diff = "";
    bool _empty = true;     // what is under the row is only drawn once somebody opens it, or searches for something in it
    bool _open;
    bool _ok = true;

    public ToolCard()
    {
        InitializeComponent();
    }

    public void Set(string name, string args, string output, bool open, bool running = false)
    {
        _name = name;
        NameText.Text = Verb(name);
        ToolTipService.SetToolTip(NameText, name);
        ArgText.Text = PrimaryArg(name, args);
        _args = args;
        _empty = true;
        _out = output;
        _ok = !LooksFailed(output);
        SetRunning(running);
        Paint();
        SetOpen(open);
    }

    public void AppendOutput(string chunk, bool open)
    {
        if (chunk.Length == 0)
            return;
        // Streaming output: keep it cheap. No rescans of everything received so far; the full summary is built once, in Finish.
        if (_out.Length < MaxKept)
            _out += chunk;
        foreach (var c in chunk)
            if (c == '\n')
                _lines++;
        SumText.Text = "running\u2026 " + _lines + " lines";
        if (_open || open)
        {
            OutText.Text = _out.Length > MaxShown ? "\u2026\n" + _out[^MaxShown..] : _out;
            OutText.Visibility = Visibility.Visible;
        }
        if (open)
            SetOpen(true);
    }

    public void Finish(string output, bool ok, bool open)
    {
        if (output.Length > 0)
            _out = output;
        _ok = ok;
        SetRunning(false);
        Paint();
        if (open)
            SetOpen(true);
        Changed?.Invoke();
    }

    // ---- for searching the chat ----

    // The texts of a step, as they are shown. The line at the top repeats the arguments, so it only counts when those are hidden.
    const int ArgsPart = 0, LinePart = 1, DiffPart = 2, OutPart = 3;

    public static IEnumerable<(int Part, string Text)> PartsWith(string name, string args, string output, string diff, string words, string escaped)
    {
        var hidden = ArgsHidden(args, diff);
        var line = hidden ? PrimaryArg(name, args) : "";
        if (!Has(args, output, diff, words, escaped) && !line.Contains(words, StringComparison.OrdinalIgnoreCase))
            yield break;
        yield return hidden ? (LinePart, line) : (ArgsPart, ShownArgs(args));
        if (diff.Length > 0)
            yield return (DiffPart, string.Concat(DiffLines(diff).Select(l => l + "\n")));
        if (output.Length > 0)
            yield return (OutPart, ShownOut(output));
    }

    public IEnumerable<(int Part, string Text)> PartsWith(string words, string escaped) => PartsWith(_name, _args, _out, _diff, words, escaped);

    // What is drawn already. Null = nothing under the row yet.
    public List<TextBlock>? DrawnParts => _empty ? null
        : new[] { ArgsText.Visibility == Visibility.Visible ? ArgsText : ArgText, DiffBlock, OutText }.Where(t => t.Visibility == Visibility.Visible).ToList();

    TextBlock PartBlock(int part) => part switch { ArgsPart => ArgsText, LinePart => ArgText, DiffPart => DiffBlock, _ => OutText };

    public TextBlock? DrawnPart(int part) => _empty && part != LinePart ? null : PartBlock(part);

    public TextBlock DrawPart(int part)
    {
        if (part != LinePart)
            FillBody();
        return PartBlock(part);
    }

    public void Reveal(int part) => Reveal(DrawPart(part));

    // What is under the row was just drawn.
    public event Action<ToolCard>? Filled;

    static bool ArgsHidden(string args, string diff) => diff.Length > 0 || args.Trim() is "" or "{}";

    // A write_file call carries the whole file; laying out tens of thousands of characters stalls the window.
    static string ShownArgs(string args) => args.Length > MaxArgsShown ? args[..MaxArgsShown] + "\n\u2026 (" + (args.Length - MaxArgsShown) + " more characters)" : args;
    static string ShownOut(string output) => output.Length > MaxShown ? output[..MaxShown] + "\n\u2026 (" + (output.Length - MaxShown) + " more chars)" : output;
    static IEnumerable<string> DiffLines(string diff) => diff.TrimEnd('\n').Split('\n').Take(140).Select(l => l.Length > 300 ? l[..300] + "\u2026" : l);

    static bool Has(string args, string output, string diff, string words, string escaped)
    {
        foreach (var text in new[] { args, output, diff })
            if (text.Contains(words, StringComparison.OrdinalIgnoreCase) || (escaped != words && text.Contains(escaped, StringComparison.OrdinalIgnoreCase)))
                return true;
        return "more characters chars \u2026".Contains(words.Trim(), StringComparison.OrdinalIgnoreCase);       // the words the cut adds
    }

    void FillBody()
    {
        if (!_empty)
            return;
        _empty = false;
        ArgsText.Text = ShownArgs(_args);
        ArgsText.Visibility = ArgsHidden(_args, _diff) ? Visibility.Collapsed : Visibility.Visible;
        FillDiff();
        OutText.Text = ShownOut(_out);
        OutText.Visibility = _out.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Filled?.Invoke(this);
    }

    public void Reveal(TextBlock text)
    {
        if (text == ArgText)
            return;
        ArgsText.MaxLines = text == ArgsText ? 0 : ArgsText.MaxLines;      // the place may be below the cut
        if (!_open)
            SetOpen(true);
    }

    public bool IsRunning => Spinner.IsActive;
    public bool Failed => !_ok && !Spinner.IsActive;
    public string VerbText => NameText.Text;
    public string Target => ArgText.Text;
    public event Action? Changed;

    // Shows what an edit changed: removed lines red, added lines green. The raw arguments are hidden, the diff says it better.
    public void SetDiff(string diff)
    {
        if (diff.Length == 0)
            return;
        _diff = diff;
        _diffSummary = Counted(diff);
        Paint();
    }

    static string Counted(string diff)
    {
        int added = 0, removed = 0;
        foreach (var line in diff.TrimEnd('\n').Split('\n'))
            if (line.StartsWith('+')) added++;
            else if (line.StartsWith('-')) removed++;
        return "+" + added + " \u2212" + removed;
    }

    void FillDiff()
    {
        DiffBlock.Inlines.Clear();
        DiffBlock.Visibility = _diff.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_diff.Length == 0)
            return;
        var res = Application.Current.Resources;
        foreach (var line in DiffLines(_diff))
        {
            var brush = line.StartsWith('+') ? "OkBrush" : line.StartsWith('-') ? "AccentBrush" : line.StartsWith('@') || line.StartsWith('\u2026') ? "MutedBrush" : "SoftBrush";
            DiffBlock.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = line, Foreground = (Brush)res[brush] });
            DiffBlock.Inlines.Add(new Microsoft.UI.Xaml.Documents.LineBreak());
        }
    }

    string _diffSummary = "";

    void SetRunning(bool running)
    {
        Spinner.IsActive = running;
        Spinner.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        Dot.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
    }

    void SetOpen(bool open)
    {
        _open = open;
        if (open)
            FillBody();
        if (open && Spinner.IsActive && _out.Length > 0)
        {
            OutText.Text = _out.Length > MaxShown ? "\u2026\n" + _out[^MaxShown..] : _out;
            OutText.Visibility = Visibility.Visible;
        }
        Body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        Chevron.Glyph = open ? "\uE70D" : "\uE76C";
    }

    void Paint()
    {
        _empty = true;
        if (_open)
            FillBody();
        Dot.Fill = (Brush)Application.Current.Resources[_ok ? "OkBrush" : "AccentBrush"];
        SumText.Text = Spinner.IsActive && _out.Length == 0 ? "running\u2026"
            : _ok && _diffSummary.Length > 0 ? _diffSummary : Summary(_out, _ok);
        var via = _out.StartsWith("via proxy ", StringComparison.Ordinal);
        SumHost.Background = via ? (Brush)Application.Current.Resources["AccentBrush"] : null;
        SumText.Foreground = via
            ? (Brush)Application.Current.Resources["TextBrush"]
            : (Brush)Application.Current.Resources[_ok ? "MutedBrush" : "AccentBrush"];
    }

    void Row_Tapped(object sender, TappedRoutedEventArgs e) => SetOpen(!_open);

    void Row_PointerEntered(object sender, PointerRoutedEventArgs e) =>
        Row.Background = (Brush)Application.Current.Resources["CardBrush"];

    void Row_PointerExited(object sender, PointerRoutedEventArgs e) =>
        Row.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

    public static string Verb(string name) => name switch
    {
        "list_files" or "list_dir" or "ls" => "List",
        "read_file" => "Read",
        "write_file" or "create_file" => "Write",
        "edit_file" or "replace_in_file" or "apply_patch" => "Edit",
        "delete_file" => "Delete",
        "run_command" or "shell" or "bash" => "Run",
        "fetch_url" or "web_fetch" or "http_get" or "fetch" => "Fetch",
        "web_search" or "search" => "Search",
        "find_media" => "Find media",
        "browser" => "Browser",
        "mini_tool" => "Mini-tool",
        "screenshot_page" or "screenshot" or "screenshot_app" => "Screenshot",
        "page_action" => "Page",
        "grep" or "search_files" => "Grep",
        _ => name,
    };

    public static string PrimaryArg(string name, string args)
    {
        try
        {
            using var doc = JsonDocument.Parse(args.Length == 0 ? "{}" : args);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return FirstLine(args);
            if (name == "page_action")
            {
                string P(string k) => root.TryGetProperty(k, out var pv) ? (pv.ValueKind == JsonValueKind.String ? pv.GetString() ?? "" : pv.ToString()) : "";
                return (P("action") + " " + (P("selector") + " " + P("key") + " " + FirstLine(P("text")) + " " + FirstLine(P("script"))).Trim()).Trim();
            }
            foreach (var key in new[] { "command", "cmd", "path", "file", "file_path", "url", "query", "pattern", "dir", "directory", "name" })
            {
                if (!root.TryGetProperty(key, out var v) || v.ValueKind != JsonValueKind.String)
                    continue;
                var s = v.GetString() ?? "";
                if (key is "path" or "file" or "file_path" && root.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String)
                {
                    var lines = (c.GetString() ?? "").Split('\n').Length;
                    return s + "  \u00b7 " + lines + " lines";
                }
                return FirstLine(s);
            }
            foreach (var p in root.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.String)
                    return FirstLine(p.Value.GetString() ?? "");
            return "";
        }
        catch (JsonException)
        {
            return FirstLine(args);
        }
    }

    public static bool LooksFailed(string output) =>
        output.StartsWith("error", StringComparison.OrdinalIgnoreCase)
        || output.StartsWith("denied", StringComparison.OrdinalIgnoreCase);

    static string Summary(string output, bool ok)
    {
        if (output.Length == 0)
            return ok ? "" : "failed";
        if (output.Length > 8000)
            output = output[..4000] + "\n" + output[^4000..];
        var lines = output.Split('\n').Where(l => l.Trim().Length > 0).ToList();
        if (lines.Count == 0)
            return ok ? "(empty)" : "failed";
        var first = lines[0].Trim();
        if (first.Length > 90)
            first = first[..90] + "\u2026";
        var exit = Regex.Matches(output, @"exit(?:ed with)?(?: code)?[:= ]+(-?\d+)", RegexOptions.IgnoreCase);
        var prefix = exit.Count > 0 ? "exit " + exit[^1].Groups[1].Value + " \u00b7 " : "";
        var more = lines.Count > 1 ? "  +" + (lines.Count - 1) + " lines" : "";
        return (ok ? "" : "\u2717 ") + prefix + first + more;
    }

    public static string FirstLine(string text)
    {
        var line = text.Split('\n').FirstOrDefault(l => l.Trim().Length > 0) ?? "";
        return line.Length > 180 ? line[..180] + "\u2026" : line;
    }

    public static bool ShouldOpen(string text)
    {
        var line = text.Split('\n').FirstOrDefault() ?? "";
        return line.StartsWith("via proxy ", StringComparison.Ordinal)
            || line.StartsWith("direct ", StringComparison.Ordinal)
            || line.Contains("syntax error", StringComparison.OrdinalIgnoreCase);
    }
}
