using System.Globalization;
using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using NoFilterGPT.Code.Models;

namespace NoFilterGPT.Code.Views;

// What makes the community chat livelier: GIFs, emoji, and answering a message with a feeling.
public sealed partial class ChatPage
{
    // The room's server knows the same eight.
    static readonly string[] Feelings = ["👍", "❤️", "😂", "😮", "😢", "🔥", "🎉", "💀"];
    const string Emoji = "😀 😁 😂 🤣 😊 😇 🙂 😉 😍 🥰 😘 😜 🤪 😎 🤓 🥳 😏 🤔 🤨 😐 🙄 😬 😴 🤯 😮 😱 😢 😭 😤 😡 🤬 🥶 🥵 🤢 🤡 👻 💀 🤖 👽 😈 "
        + "👍 👎 👏 🙌 🙏 🤝 💪 👀 👋 🤙 ✌️ 🤞 👌 🖖 🤷 🤦 ❤️ 🧡 💛 💚 💙 💜 🖤 💔 💯 🔥 ✨ ⭐ 🎉 🎁 🏆 🚀 "
        + "💻 🖥️ ⌨️ 🐛 🔧 ⚙️ 🧠 💡 📦 🔒 ✅ ❌ ⚠️ ❓ ☕ 🍕 🍺 🎮 🎵 🌙 ☀️ 🌈 🐱 🐶";

    readonly Dictionary<long, List<RoomFeeling>> _feelings = [];
    readonly Dictionary<long, Controls.WrapRow> _under = [];
    readonly List<BitmapImage> _moving = [];

    // ------------------------------------------------------------------ emoji

    // For test copies.
    public void ShowEmoji() => EmojiFlyout.ShowAt(EmojiButton);

    void EmojiFlyout_Opening(object sender, object e)
    {
        if (EmojiScroll.Content != null)
            return;
        var all = new Controls.CardGrid { Least = 36, Gap = 2, Margin = new Thickness(0, 0, 12, 0) };
        foreach (var one in Emoji.Split(' '))
        {
            var button = new Button { Content = new TextBlock { Text = one, FontSize = 21 }, Style = ButtonStyle("QuietButton"), BorderThickness = new Thickness(0), Padding = new Thickness(0, 4, 0, 5), HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(button, one);
            button.Click += (_, _) =>
            {
                // The window stays open, so several can be picked. They go where the cursor is.
                var at = Math.Min(MessageBox.SelectionStart, MessageBox.Text.Length);
                if (MessageBox.Text.Length + one.Length > MessageBox.MaxLength)
                    return;
                MessageBox.Text = MessageBox.Text.Insert(at, one);
                MessageBox.SelectionStart = at + one.Length;
            };
            all.Children.Add(button);
        }
        EmojiScroll.Content = all;
    }

    // Up to six emoji and nothing else are shown big.
    static bool OnlyEmoji(string text)
    {
        var count = 0;
        var parts = StringInfo.GetTextElementEnumerator(text);
        while (parts.MoveNext())
        {
            var part = parts.GetTextElement();
            if (string.IsNullOrWhiteSpace(part))
                continue;
            var first = part.EnumerateRunes().First().Value;
            if (++count > 6 || !(first is >= 0x1F000 and <= 0x1FAFF or >= 0x2600 and <= 0x27BF or 0x2B50 or 0x2328))
                return false;
        }
        return count > 0;
    }

    // ------------------------------------------------------------------ answering with a feeling

    Button FeelButton(long id, Func<string, string, Action, Button> tool)
    {
        var button = tool("\uE76E", "React", () => { });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        var flyout = new Flyout { Content = row, Placement = FlyoutPlacementMode.Top };
        foreach (var one in Feelings)
        {
            var pick = new Button { Content = new TextBlock { Text = one, FontSize = 20 }, Style = ButtonStyle("QuietButton"), BorderThickness = new Thickness(0), Padding = new Thickness(7, 4, 7, 5) };
            AutomationProperties.SetName(pick, "React with " + one);
            pick.Click += (_, _) =>
            {
                flyout.Hide();
                Feel(id, one);
            };
            row.Children.Add(pick);
        }
        button.Flyout = flyout;
        return button;
    }

    async void Feel(long id, string emoji)
    {
        if (!await SendJson(new() { ["type"] = "react", ["id"] = id, ["e"] = emoji }))
            Say("Not connected, so that was not sent.");
    }

    void PaintFeelings(long id)
    {
        if (!_under.TryGetValue(id, out var row))
            return;
        row.Children.Clear();
        foreach (var f in _feelings.GetValueOrDefault(id) ?? [])
        {
            var mine = f.Who.Contains(_me);
            var chip = new Button
            {
                Content = new TextBlock { Text = f.Emoji + "  " + f.Who.Count, FontSize = 13 }, Style = ButtonStyle("QuietButton"), CornerRadius = new CornerRadius(12), Padding = new Thickness(9, 2, 9, 3),
                BorderBrush = Res(mine ? "AccentBrush" : "LineBrush"),
            };
            AutomationProperties.SetName(chip, f.Emoji + " " + f.Who.Count + (mine ? ", also from you" : ""));
            ToolTipService.SetToolTip(chip, mine ? "Take yours back" : "Add yours");
            chip.Click += (_, _) => Feel(id, f.Emoji);
            row.Children.Add(chip);
        }
        row.Visibility = row.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // The room grew by a line: stay at the end if that is where the reader is.
        if (_stick && row.Children.Count > 0)
            ToEnd();
    }

    // ------------------------------------------------------------------ GIFs

    // The address is made here from the GIF's id, so a message can never make the app load anything else.
    static Uri? GifAt(string id, string size) => id.Length is > 3 and < 41 && id.All(char.IsAsciiLetterOrDigit) ? new Uri("https://media.giphy.com/media/" + id + "/" + size + ".gif") : null;

    FrameworkElement Moving(RoomGif gif, string title)
    {
        if (GifAt(gif.Id, "200") is not { } at)
            return new TextBlock { Text = title, Foreground = Res("SoftBrush") };
        var picture = new BitmapImage { AutoPlay = OnScreen };
        picture.UriSource = at;
        _moving.Add(picture);
        var high = 200.0;
        var wide = Math.Clamp(gif.Height > 0 ? gif.Width / gif.Height * high : high, 80, 420);
        var image = new Image { Source = picture, Stretch = Stretch.Uniform };
        AutomationProperties.SetName(image, title);
        ToolTipService.SetToolTip(image, title.StartsWith("GIF: ", StringComparison.Ordinal) ? title[5..] : title);
        // Its place is kept while it loads, so the text around it does not jump. In a narrow window it gets smaller.
        return new Viewbox
        {
            Child = new Border { Child = image, Width = wide, Height = high, CornerRadius = new CornerRadius(8), Background = Res("FieldBrush") },
            StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 4),
        };
    }

    // Nothing moves while the page is not looked at.
    void Move(bool on)
    {
        foreach (var picture in _moving)
        {
            picture.AutoPlay = on;
            if (on)
                picture.Play();
            else
                picture.Stop();
        }
    }

    readonly Controls.CardGrid _gifs = new() { Least = 108, Gap = 6, Margin = new Thickness(0, 0, 12, 0) };
    DispatcherTimer? _gifWait;
    string _gifAsked = "";
    int _gifNext;
    bool _gifBusy;

    void GifFlyout_Opening(object sender, object e)
    {
        GifScroll.Content ??= _gifs;
        if (_gifs.Children.Count == 0)
            Look("", 0);
    }

    void GifFlyout_Closed(object sender, object e)
    {
        _gifWait?.Stop();
        _gifBusy = false;
        _gifs.Children.Clear();     // small moving pictures cost work, also when nobody sees them
        GifSearch.Text = "";
    }

    void GifSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!GifFlyout.IsOpen)
            return;
        // Asked once the typing pauses, not for every letter.
        _gifWait?.Stop();
        _gifWait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _gifWait.Tick += (_, _) =>
        {
            _gifWait.Stop();
            Look(GifSearch.Text.Trim(), 0);
        };
        _gifWait.Start();
    }

    void GifScroll_ViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        if (!_gifBusy && _gifNext > 0 && GifScroll.ScrollableHeight > 0 && GifScroll.VerticalOffset > GifScroll.ScrollableHeight - 200)
            Look(_gifAsked, _gifNext);
    }

    async void Look(string words, int offset)
    {
        _gifAsked = words;
        _gifBusy = true;
        if (offset == 0)
        {
            _gifs.Children.Clear();
            _gifNext = 0;
            GifNote.Text = "Looking for GIFs";
        }
        var sent = await SendJson(new() { ["type"] = "gifs", ["q"] = words, ["offset"] = offset });
        if (sent)
            await Task.Delay(12000);
        if (_gifBusy && _gifAsked == words && _gifs.Children.Count == 0)
        {
            _gifBusy = false;
            GifNote.Text = sent ? "GIFs are not available right now." : "Not connected.";
        }
    }

    void ShowGifs(RoomMessage m)
    {
        if (!GifFlyout.IsOpen || !m.Search.Equals(_gifAsked, StringComparison.OrdinalIgnoreCase))
            return;
        _gifBusy = false;
        if (m.Offset == 0)
            _gifs.Children.Clear();
        foreach (var gif in m.Items ?? [])
        {
            if (GifAt(gif.Id, "200w_d") is not { } at)
                continue;
            var button = new Button
            {
                Content = new Image { Source = new BitmapImage(at) { DecodePixelWidth = 160 }, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                Height = 92, Padding = new Thickness(0), BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(6), HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            AutomationProperties.SetName(button, "Send " + (gif.Title.Length > 0 ? gif.Title : "this GIF"));
            ToolTipService.SetToolTip(button, gif.Title);
            button.Click += async (_, _) =>
            {
                GifFlyout.Hide();
                if (!await SendJson(new() { ["type"] = "chat", ["text"] = "", ["gif"] = gif.Id }))
                    Say("Not connected, so that was not sent.");
            };
            _gifs.Children.Add(button);
        }
        _gifNext = m.Items is { Count: > 0 } && m.Offset < 200 ? m.Offset + m.Items.Count : 0;
        GifNote.Text = _gifs.Children.Count > 0 ? "" : m.Error.Length > 0 ? m.Error : "Nothing found. Try other words.";
    }
}
