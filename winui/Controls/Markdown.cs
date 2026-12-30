using System.Text.RegularExpressions;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace NoFilterGPT.Code.Controls;

// Small markdown renderer for finished assistant messages: fenced code blocks, headings,
// bullets, **bold** and `inline code`. Streaming text stays plain and is swapped for this once complete.
public static partial class Markdown
{
    [GeneratedRegex(@"(\*\*[^*\n]+\*\*|`[^`\n]+`)")]
    private static partial Regex InlineRx();

    [GeneratedRegex(@"^(#{1,6})\s+(.*)$")]
    private static partial Regex HeadingRx();

    [GeneratedRegex(@"^(\s*)[-*+]\s+(.*)$")]
    private static partial Regex BulletRx();

    public static bool LooksLikeMarkdown(string text) =>
        text.Contains("```", StringComparison.Ordinal)
        || text.Contains("**", StringComparison.Ordinal)
        || text.Contains('`')
        || text.StartsWith('#')
        || text.Contains("\n#", StringComparison.Ordinal)
        || text.Contains("\n- ", StringComparison.Ordinal)
        || text.Contains("\n* ", StringComparison.Ordinal)
        || MathText.Plain(text) != text;

    public const double Gap = 6;

    // Where the last finished paragraph ends: behind the last empty line that is not inside a code block. 0 = nowhere yet.
    public static int LastBreak(string text)
    {
        var inCode = false;
        var found = 0;
        for (var at = 0; at < text.Length;)
        {
            var end = text.IndexOfAny(['\n', '\r'], at);
            if (end < 0)
                break;      // this line is still being written
            var line = text.AsSpan(at, end - at).Trim();
            at = end + 1;
            if (text[end] == '\r' && at < text.Length && text[at] == '\n')
                at++;
            if (line.StartsWith("```"))
                inCode = !inCode;
            else if (!inCode && line.Length == 0)
                found = at;
        }
        return found;
    }

    public static UIElement Render(string text, Brush foreground)
    {
        var res = Application.Current.Resources;
        var panel = new StackPanel { Spacing = Gap };
        TextBlock? para = null;
        var inCode = false;
        var code = new List<string>();

        void FlushCode()
        {
            panel.Children.Add(new Border
            {
                Background = (Brush)res["CodeBrush"],
                BorderBrush = (Brush)res["LineBrush"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8, 10, 8),
                Child = new TextBlock
                {
                    Text = string.Join("\n", code),
                    FontFamily = (FontFamily)res["MonoFont"],
                    FontSize = 12.5,
                    Foreground = (Brush)res["SoftBrush"],
                    TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = true,
                },
            });
            code.Clear();
        }

        foreach (var raw in MathText.Plain(text).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            if (raw.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                if (inCode)
                    FlushCode();
                inCode = !inCode;
                para = null;
                continue;
            }
            if (inCode)
            {
                code.Add(raw);
                continue;
            }
            if (raw.Trim().Length == 0)
            {
                para = null;
                continue;
            }
            if (para == null)
            {
                para = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = true,
                    Foreground = foreground,
                    LineHeight = 21,
                };
                panel.Children.Add(para);
            }
            else
            {
                para.Inlines.Add(new LineBreak());
            }
            var heading = HeadingRx().Match(raw);
            if (heading.Success)
            {
                para.Inlines.Add(new Run
                {
                    Text = heading.Groups[2].Value.Replace("**", ""),
                    FontWeight = FontWeights.SemiBold,
                    FontSize = heading.Groups[1].Length <= 2 ? 17 : 15,
                });
                continue;
            }
            var line = raw;
            var bullet = BulletRx().Match(raw);
            if (bullet.Success)
                line = bullet.Groups[1].Value + "•  " + bullet.Groups[2].Value;
            AddInlines(para, line, res);
        }
        if (inCode && code.Count > 0)
            FlushCode();
        return panel;
    }

    static void AddInlines(TextBlock block, string line, ResourceDictionary res)
    {
        foreach (var part in InlineRx().Split(line))
        {
            if (part.Length == 0)
                continue;
            if (part.Length > 4 && part.StartsWith("**", StringComparison.Ordinal) && part.EndsWith("**", StringComparison.Ordinal))
                block.Inlines.Add(new Run { Text = part[2..^2], FontWeight = FontWeights.SemiBold });
            else if (part.Length > 2 && part[0] == '`' && part[^1] == '`')
                block.Inlines.Add(new Run
                {
                    Text = part[1..^1],
                    FontFamily = (FontFamily)res["MonoFont"],
                    Foreground = (Brush)res["HoverBrush"],
                });
            else
                block.Inlines.Add(new Run { Text = part });
        }
    }
}
