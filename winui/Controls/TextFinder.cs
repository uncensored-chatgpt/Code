using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace NoFilterGPT.Code.Controls;

// Finds words in the messages on screen, marks them, and says where one is. Steps that are folded up are searched too,
// in their text: their rows are only drawn when somebody goes there. Drawing all of them froze long chats for seconds.
public sealed class TextFinder
{
    // One text that was found to have the words in it. Block is null while it is not drawn.
    public sealed class Piece
    {
        public required string Text;
        public required string Look;
        public TextBlock? Block;
        public ToolCard? Card;
        public ToolGroup? Group;
        public int Step, Part;
        public Action Open = () => { };
        public readonly List<Match> Places = [];

        // Draws it if need be.
        public TextBlock Draw()
        {
            if (Block != null)
                return Block;
            Card ??= Group!.RowAt(Step);
            return Settle(Card.DrawPart(Part));
        }

        // Takes the block if it happens to be drawn already.
        public bool IsDrawn()
        {
            Card ??= Group?.MadeRow(Step);
            if (Block == null && Card?.DrawnPart(Part) is { } t)
                Settle(t);
            return Block != null;
        }

        TextBlock Settle(TextBlock block)
        {
            Block = block;
            // Windows may count line ends differently from the plain text.
            var shown = TextOf(block);
            if (shown != Text)
            {
                var at = -Look.Length;
                foreach (var place in Places)
                    if ((at = shown.IndexOf(Look, at + Look.Length, StringComparison.OrdinalIgnoreCase)) >= 0)
                        place.At = at;
                    else
                        break;
            }
            return block;
        }
    }

    public sealed class Match(Piece piece, int at, int length)
    {
        public Piece Piece => piece;
        public int At { get; set; } = at;
        public int Length => length;
    }

    public const int Most = 5000;
    List<Match> _matches = [];
    List<Piece> _pieces = [];
    readonly HashSet<TextBlock> _marked = [];
    readonly List<ToolCard> _cards = [];
    readonly List<ToolGroup> _groups = [];
    Match? _current;
    static readonly SolidColorBrush White = new(Microsoft.UI.Colors.White);
    static readonly SolidColorBrush Soft = new(Windows.UI.Color.FromArgb(255, 0x6B, 0x55, 0x12));
    static readonly SolidColorBrush Strong = new(Windows.UI.Color.FromArgb(255, 0xFF, 0x38, 0x60));

    public IReadOnlyList<Match> Matches => _matches;

    // Comes back after every little piece of work, so the caller can let the window breathe. What was found before stays
    // until the new result is complete.
    public IEnumerable<bool> Look(Panel transcript, string words)
    {
        var found = new List<Match>();
        var pieces = new List<Piece>();
        // The arguments of a step are shown as JSON, where class="menu" reads class=\"menu\".
        var escaped = Services.JsonOpts.Inside(words);
        if (words.Trim().Length > 0)
            foreach (var child in transcript.Children.ToList())
            {
                foreach (var piece in Pieces(child, () => { }, words, escaped))
                {
                    if (piece != null)
                    {
                        for (var at = piece.Text.IndexOf(piece.Look, StringComparison.OrdinalIgnoreCase); at >= 0 && found.Count < Most; at = piece.Text.IndexOf(piece.Look, at + piece.Look.Length, StringComparison.OrdinalIgnoreCase))
                        {
                            var match = new Match(piece, at, piece.Look.Length);
                            piece.Places.Add(match);
                            found.Add(match);
                        }
                        pieces.Add(piece);
                    }
                    yield return true;
                    if (found.Count >= Most)
                        break;
                }
                if (found.Count >= Most)
                    break;
            }
        Clear();
        _matches = found;
        _pieces = pieces;
        // Rows that are drawn later, because somebody opens them, get their marks then.
        foreach (var piece in pieces)
        {
            if (piece.Group is { } group && (_groups.Count == 0 || _groups[^1] != group))
            {
                group.RowsMade += MarkDrawn;
                _groups.Add(group);
            }
            if (piece.Card is { } card && (_cards.Count == 0 || _cards[^1] != card))
            {
                card.Filled += MarkDrawn;
                _cards.Add(card);
            }
        }
        foreach (var piece in pieces)
        {
            if (piece.IsDrawn())
                Paint(piece);
            yield return true;
        }
    }

    // The place somebody is at, in pink; all others stay amber. Draws it if need be.
    public void Go(Match? match)
    {
        var before = _current;
        _current = match;
        if (before != null && before.Piece != match?.Piece && before.Piece.Block != null && _matches.Count > 0)
            Paint(before.Piece);
        if (match == null)
            return;
        match.Piece.Draw();
        Paint(match.Piece);
    }

    void Paint(Piece piece)
    {
        var block = piece.Block!;
        block.TextHighlighters.Clear();
        var all = new TextHighlighter { Background = Soft, Foreground = White };
        foreach (var m in piece.Places)
        {
            var range = new TextRange { StartIndex = m.At, Length = m.Length };
            if (m != _current)
                all.Ranges.Add(range);
            else
            {
                var one = new TextHighlighter { Background = Strong, Foreground = White };
                one.Ranges.Add(range);
                block.TextHighlighters.Add(one);
            }
        }
        if (all.Ranges.Count > 0)
            block.TextHighlighters.Insert(0, all);
        _marked.Add(block);
    }

    void MarkDrawn(ToolGroup group)
    {
        foreach (var piece in _pieces.Where(p => p.Group == group))
        {
            if (piece.IsDrawn())
                Paint(piece);
            if (piece.Card is { } card && !_cards.Contains(card))
            {
                card.Filled += MarkDrawn;
                _cards.Add(card);
            }
        }
    }

    void MarkDrawn(ToolCard card)
    {
        foreach (var piece in _pieces.Where(p => p.Card == card))
            if (piece.IsDrawn())
                Paint(piece);
    }

    public void Clear()
    {
        _matches = [];
        _pieces = [];
        _current = null;
        foreach (var card in _cards)
            card.Filled -= MarkDrawn;
        _cards.Clear();
        foreach (var group in _groups)
            group.RowsMade -= MarkDrawn;
        _groups.Clear();
        foreach (var block in _marked)
            block.TextHighlighters.Clear();
        _marked.Clear();
    }

    // Where a match is, measured from the top of `within`. Call after it was opened and laid out.
    public static double Top(Match m, UIElement within)
    {
        var block = m.Piece.Draw();
        var y = 0.0;
        var left = m.At;
        foreach (var run in Runs(block.Inlines))
        {
            var length = run is Run r ? r.Text.Length : 1;
            if (left < length)
            {
                if (run is Run hit && hit.ContentStart.GetPositionAtOffset(left, LogicalDirection.Forward) is { } p)
                    y = p.GetCharacterRect(LogicalDirection.Forward).Y;
                break;
            }
            left -= length;
        }
        return block.TransformToVisual(within).TransformPoint(new Point(0, y)).Y;
    }

    static string Wanted(string text, string words, string escaped) =>
        escaped != words && text.Contains(escaped, StringComparison.OrdinalIgnoreCase) ? escaped : words;

    static bool Has(string text, string words, string escaped) =>
        text.Contains(words, StringComparison.OrdinalIgnoreCase) || escaped != words && text.Contains(escaped, StringComparison.OrdinalIgnoreCase);

    // The texts with the words in them, from top to bottom. Null = nothing here, but it took a moment.
    static IEnumerable<Piece?> Pieces(object? element, Action open, string words, string escaped)
    {
        switch (element)
        {
            case TextBlock { Visibility: Visibility.Visible } t:
                var text = TextOf(t);
                yield return Has(text, words, escaped) ? new Piece { Text = text, Look = Wanted(text, words, escaped), Block = t, Open = open } : null;
                break;
            case ToolCard card:
                if (card.DrawnParts is { } drawn)
                {
                    foreach (var t in drawn)
                        foreach (var piece in Pieces(t, () => { open(); card.Reveal(t); }, words, escaped))
                            yield return piece;
                    break;
                }
                foreach (var (part, shown) in card.PartsWith(words, escaped))
                    if (Has(shown, words, escaped))
                        yield return new Piece { Text = shown, Look = Wanted(shown, words, escaped), Card = card, Part = part, Open = () => { open(); card.Reveal(part); } };
                yield return null;
                break;
            case ToolGroup group when group.Drawn:
                foreach (var child in group.Rows.ToList())
                    foreach (var piece in Pieces(child, () => { open(); group.Reveal(); }, words, escaped))
                        yield return piece;
                break;
            case ToolGroup group:
                for (var i = 0; i < group.Count; i++)
                {
                    var step = i;
                    foreach (var (part, shown) in group.PartsWith(i, words, escaped))
                        if (Has(shown, words, escaped))
                            yield return new Piece { Text = shown, Look = Wanted(shown, words, escaped), Group = group, Step = i, Part = part, Open = () => { open(); group.Reveal(); group.RowAt(step).Reveal(part); } };
                    yield return null;
                }
                break;
            case Border { Visibility: Visibility.Visible } b:
                foreach (var piece in Pieces(b.Child, open, words, escaped))
                    yield return piece;
                break;
            case Panel p:
                foreach (var child in p.Children.ToList())
                    foreach (var piece in Pieces(child, open, words, escaped))
                        yield return piece;
                break;
        }
    }

    static IEnumerable<Inline> Runs(InlineCollection inlines)
    {
        foreach (var inline in inlines)
            if (inline is Span span)
                foreach (var inner in Runs(span.Inlines))
                    yield return inner;
            else
                yield return inline;
    }

    static string TextOf(TextBlock block) => string.Concat(Runs(block.Inlines).Select(i => i is Run r ? r.Text : "\n"));
}
