using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Models;
using NoFilterGPT.Code.Services;
using Windows.System;
using Windows.UI;

namespace NoFilterGPT.Code.Views;

// The public chat. The app joins the lobby by itself when it opens and stays connected while it runs.
public sealed partial class ChatPage : UserControl
{
    static readonly (string Id, string Title, string About)[] Known =
    [
        ("lobby", "Lobby", "Everyone starts here"),
        ("coding", "Coding", "Projects, bugs, code"),
        ("models", "Models", "Which model for what"),
        ("help", "Help", "Questions about the app"),
    ];

    readonly Microsoft.UI.Dispatching.DispatcherQueue _queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
    readonly HashSet<string> _hidden = [];              // people this user does not want to read, until the app closes
    readonly Dictionary<long, (FrameworkElement Row, string Uid)> _rows = [];
    readonly Dictionary<string, (string Name, DateTime At)> _typing = [];
    readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _clock;
    readonly SemaphoreSlim _sending = new(1, 1);
    UiSettings? _settings;
    CancellationTokenSource? _life;
    ClientWebSocket? _socket;
    string _room = "lobby";
    string _me = "";
    string _lastUid = "";
    DateTime _lastAt, _typedAt, _noticeUntil;
    StackPanel? _group;
    bool _stick = true, _filling;
    int _unread;

    public event Action<string>? UseInAgent;
    // Messages that arrived while the page was not on screen.
    public event Action<int>? UnreadChanged;
    public bool OnScreen { get; private set; }

    public ChatPage()
    {
        InitializeComponent();
        _clock = _queue.CreateTimer();
        _clock.Interval = TimeSpan.FromSeconds(1);
        _clock.Tick += (_, _) => PaintNotice();
        SizeChanged += (_, e) =>
        {
            var roomy = e.NewSize.Width > 900;
            PeopleColumn.Width = new GridLength(roomy ? 220 : 0);
            PeoplePane.Visibility = roomy ? Visibility.Visible : Visibility.Collapsed;
            RoomsColumn.Width = new GridLength(e.NewSize.Width > 640 ? 210 : 170);
        };
    }

    // The address of a chat server (wss://...). Builds from source have none, so the page stays out of the menu.
    static string Server => Environment.GetEnvironmentVariable("NOFILTERGPT_CHAT") ?? "";
    public static bool Available => Server.Length > 0;
    static Brush Res(string key) => (Brush)Application.Current.Resources[key];
    static Style ButtonStyle(string key) => (Style)Application.Current.Resources[key];

    public void Start(UiSettings settings)
    {
        if (!Available)
            return;
        _settings = settings;
        var changed = false;
        if (settings.ChatToken.Length < 32)
        {
            // Who you are to the server. Others only ever see a fingerprint of it, so nobody can pose as you.
            settings.ChatToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            changed = true;
        }
        if (settings.ChatName.Trim().Length == 0)
        {
            string[] a = ["quiet", "lucky", "neon", "cosmic", "rapid", "clever", "wild", "golden", "silent", "brave"];
            string[] b = ["otter", "falcon", "panda", "tiger", "raven", "fox", "wolf", "koala", "lynx", "gecko"];
            settings.ChatName = a[Random.Shared.Next(a.Length)] + "-" + b[Random.Shared.Next(b.Length)] + "-" + Random.Shared.Next(10, 99);
            changed = true;
        }
        if (changed)
            settings.Save();
        _room = Tidy(settings.ChatRoom) is { Length: > 0 } saved ? saved : "lobby";
        FillRooms();
        PaintMe(settings.ChatName);
        Welcome();
        _clock.Start();
        Offline.Changed += () => _queue.TryEnqueue(ByMode);
        ByMode();
    }

    // Joins, unless the user left the chat or works in offline mode.
    void ByMode()
    {
        OnlineButton.IsEnabled = !Offline.On;
        if (_settings!.ChatOnline && !Offline.On)
        {
            Connect();
            return;
        }
        Stop();
        OnlineButton.Content = "Go online";
        SetState(Offline.On ? "Offline mode" : "Offline", false);
    }

    public void Shown()
    {
        OnScreen = true;
        Move(true);
        _unread = 0;
        UnreadChanged?.Invoke(0);
        ToEnd();
        _queue.TryEnqueue(() => MessageBox.Focus(FocusState.Programmatic));
    }

    public void Left()
    {
        OnScreen = false;
        Move(false);
    }

    // ------------------------------------------------------------------ connection

    void Connect()
    {
        _life?.Cancel();
        _life = new CancellationTokenSource();
        OnlineButton.Content = "Go offline";
        _ = Live(_room, _life.Token);
    }

    public void Stop()
    {
        _life?.Cancel();
        _life = null;
        _socket = null;
    }

    // Keeps one connection alive for as long as it is wanted, and comes back by itself after a drop.
    async Task Live(string room, CancellationToken cancel)
    {
        var wait = 1;
        while (!cancel.IsCancellationRequested)
        {
            SetState("Connecting…", false);
            using var socket = new ClientWebSocket();
            socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(30);
            var final = false;
            try
            {
                using (var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel))
                {
                    limit.CancelAfter(TimeSpan.FromSeconds(15));
                    await socket.ConnectAsync(new Uri(Server + "/ws?room=" + Uri.EscapeDataString(room)), limit.Token);
                }
                _socket = socket;
                await SendJson(new() { ["type"] = "hello", ["name"] = _settings!.ChatName, ["token"] = _settings.ChatToken });
                var buffer = new byte[32 * 1024];
                using var message = new System.IO.MemoryStream();
                while (socket.State == WebSocketState.Open)
                {
                    message.SetLength(0);
                    WebSocketReceiveResult part;
                    do
                    {
                        part = await socket.ReceiveAsync(buffer, cancel);
                        if (part.MessageType == WebSocketMessageType.Close)
                            break;
                        message.Write(buffer, 0, part.Count);
                    }
                    while (!part.EndOfMessage);
                    if (part.MessageType == WebSocketMessageType.Close)
                        break;
                    RoomMessage? m = null;
                    try { m = JsonSerializer.Deserialize<RoomMessage>(Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length), JsonOpts.Read); }
                    catch (JsonException) { }
                    if (m == null || cancel.IsCancellationRequested)
                        continue;
                    if (m.Type == "welcome")
                        wait = 1;
                    final |= m.Final;
                    Apply(m);
                }
            }
            catch (Exception)
            {
                // Dropped or not reachable: try again below.
            }
            if (cancel.IsCancellationRequested)
                return;
            _socket = null;
            if (final)
            {
                SetState("Not in this room", false);
                return;
            }
            SetState("Reconnecting…", false);
            try { await Task.Delay(TimeSpan.FromSeconds(wait), cancel); }
            catch (OperationCanceledException) { return; }
            wait = Math.Min(wait * 2, 60);
        }
    }

    async Task<bool> SendJson(Dictionary<string, object> m)
    {
        var socket = _socket;
        if (socket is not { State: WebSocketState.Open })
            return false;
        await _sending.WaitAsync();
        try
        {
            await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(m), WebSocketMessageType.Text, true, CancellationToken.None);
            return true;
        }
        catch (Exception) { return false; }
        finally { _sending.Release(); }
    }

    void SetState(string text, bool online)
    {
        StateText.Text = text;
        StateDot.Fill = online ? Res("OkBrush") : Res("MutedBrush");
        MessageBox.PlaceholderText = online ? "Message " + Title(_room) : text;
        SendButton.IsEnabled = GifButton.IsEnabled = online;
        if (!online)
        {
            People.Children.Clear();
            PeopleTitle.Text = "Online";
        }
    }

    void Online_Click(object sender, RoutedEventArgs e)
    {
        if (_settings == null || Offline.On)
            return;
        _settings.ChatOnline = !_settings.ChatOnline;
        _settings.Save();
        if (_settings.ChatOnline)
        {
            Connect();
            return;
        }
        Stop();
        OnlineButton.Content = "Go online";
        SetState("Offline", false);
    }

    // ------------------------------------------------------------------ rooms and name

    static string Tidy(string room)
    {
        var s = new string(room.Trim().ToLowerInvariant().Select(c => c is ' ' or '_' ? '-' : c).Where(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-').ToArray()).Trim('-');
        return s.Length > 40 ? s[..40] : s;
    }

    static string Title(string room) => Known.FirstOrDefault(k => k.Id == room).Title ?? "#" + room;

    void FillRooms()
    {
        _filling = true;
        Rooms.Items.Clear();
        var all = Known.ToList();
        if (all.All(k => k.Id != _room))
            all.Add((_room, "#" + _room, "Joined by name"));
        foreach (var (id, title, about) in all)
        {
            var text = new StackPanel { Padding = new Thickness(0, 7, 0, 7) };
            text.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            text.Children.Add(new TextBlock { Text = about, FontSize = 12, Foreground = Res("MutedBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
            var item = new ListViewItem { Content = text, Tag = id };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(item, "Room " + title);
            Rooms.Items.Add(item);
            if (id == _room)
                Rooms.SelectedItem = item;
        }
        RoomTitle.Text = Title(_room);
        _filling = false;
    }

    void Rooms_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_filling && (Rooms.SelectedItem as ListViewItem)?.Tag is string id && id != _room)
            Enter(id);
    }

    void OtherRoom_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter || Tidy(OtherRoom.Text) is not { Length: > 0 } id)
            return;
        e.Handled = true;
        OtherRoom.Text = "";
        Enter(id);
    }

    void Enter(string room)
    {
        if (_settings == null)
            return;
        _room = room;
        _settings.ChatRoom = room;
        _settings.ChatOnline = true;
        _settings.Save();
        _queue.TryEnqueue(FillRooms);
        RoomTitle.Text = Title(room);
        Welcome();
        Connect();
    }

    void NameFlyout_Opening(object sender, object e) => NameBox.Text = _settings?.ChatName ?? "";

    void SaveName_Click(object sender, RoutedEventArgs e) => SaveName();

    void NameBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
            return;
        e.Handled = true;
        SaveName();
    }

    void SaveName()
    {
        var name = NameBox.Text.Trim();
        if (_settings == null || name.Length == 0)
            return;
        _settings.ChatName = name;
        _settings.Save();
        NameFlyout.Hide();
        PaintMe(name);
        // The same hello again: the server renames you and answers with a fresh copy of the room.
        _ = SendJson(new() { ["type"] = "hello", ["name"] = name, ["token"] = _settings.ChatToken });
    }

    void PaintMe(string name)
    {
        MyName.Text = name;
        var face = Avatar(name, _me, 32);
        var letter = face.Child;
        face.Child = null;
        MyAvatar.Background = face.Background;
        MyAvatar.Child = letter;
    }

    // ------------------------------------------------------------------ what arrives

    void Apply(RoomMessage m)
    {
        switch (m.Type)
        {
            case "welcome":
                _me = m.You?.Uid ?? "";
                PaintMe(m.You?.Name ?? _settings!.ChatName);
                Welcome();
                foreach (var old in m.Messages ?? [])
                    AddMessage(old);
                PaintPeople(m.Users ?? []);
                _stick = true;
                ToEnd();
                break;
            case "chat":
                _typing.Remove(m.Uid);
                PaintNotice();
                AddMessage(m);
                if (m.Uid == _me || _stick)
                    ToEnd();
                else
                    NewMessages.Visibility = Visibility.Visible;
                if (!OnScreen && m.Uid != _me && !_hidden.Contains(m.Uid))
                    UnreadChanged?.Invoke(++_unread);
                break;
            case "presence":
                PaintPeople(m.Users ?? []);
                break;
            case "typing":
                if (!_hidden.Contains(m.Uid))
                    _typing[m.Uid] = (m.Name, DateTime.UtcNow);
                PaintNotice();
                break;
            case "react":
                _feelings[m.Id] = m.Reactions ?? [];
                PaintFeelings(m.Id);
                break;
            case "gifs":
                ShowGifs(m);
                break;
            case "delete":
                if (_rows.Remove(m.Id, out var gone))
                    TakeOut(gone.Row);
                break;
            case "error":
                Say(m.Error);
                break;
        }
    }

    // Takes a message off the screen. When it was the last one under its name, the name and time go too, and so does a day
    // with nothing left in it.
    void TakeOut(FrameworkElement row)
    {
        if (row.Parent is not StackPanel group)
            return;
        group.Children.Remove(row);
        if (group.Children.Count > 1 || group.Parent is not Grid block)
            return;
        Log.Children.Remove(block);
        if (_group == group)
            _group = null;
        for (var i = Log.Children.Count - 1; i > 0; i--)
        {
            if (Log.Children[i] is not TextBlock || i + 1 < Log.Children.Count && Log.Children[i + 1] is not TextBlock)
                continue;
            if (i + 1 == Log.Children.Count)
                _lastAt = default;      // the next message brings its day along again
            Log.Children.RemoveAt(i);
        }
    }

    void Say(string text)
    {
        _noticeUntil = DateTime.UtcNow.AddSeconds(5);
        Notice.Text = text;
        Notice.Foreground = Res("AccentBrush");
    }

    void PaintNotice()
    {
        if (DateTime.UtcNow < _noticeUntil)
            return;
        foreach (var old in _typing.Where(t => DateTime.UtcNow - t.Value.At > TimeSpan.FromSeconds(4)).Select(t => t.Key).ToList())
            _typing.Remove(old);
        var names = _typing.Values.Select(t => t.Name).Take(3).ToList();
        var text = names.Count switch
        {
            0 => "",
            1 => names[0] + " is typing…",
            2 => names[0] + " and " + names[1] + " are typing…",
            _ => "Several people are typing…",
        };
        if (Notice.Text == text)
            return;
        Notice.Foreground = Res("MutedBrush");
        Notice.Text = text;
    }

    void Welcome()
    {
        Log.Children.Clear();
        _rows.Clear();
        _feelings.Clear();
        _under.Clear();
        _moving.Clear();
        _typing.Clear();
        _group = null;
        _lastUid = "";
        NewMessages.Visibility = Visibility.Collapsed;
        var about = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 0, 18) };
        about.Children.Add(new TextBlock { Text = "Welcome to " + Title(_room), FontSize = 17, FontWeight = FontWeights.SemiBold });
        about.Children.Add(new TextBlock
        {
            Text = "Anyone using the app can read this room. Keep passwords, keys and private code out of it.",
            Foreground = Res("MutedBrush"),
            TextWrapping = TextWrapping.Wrap,
        });
        Log.Children.Add(about);
    }

    static Color Tint(string seed)
    {
        Color[] colors =
        [
            Color.FromArgb(255, 244, 114, 182), Color.FromArgb(255, 96, 165, 250), Color.FromArgb(255, 74, 222, 128), Color.FromArgb(255, 251, 191, 36),
            Color.FromArgb(255, 192, 132, 252), Color.FromArgb(255, 45, 212, 191), Color.FromArgb(255, 251, 146, 60), Color.FromArgb(255, 163, 230, 53),
        ];
        var n = 0;
        foreach (var c in seed)
            n = unchecked(n * 31 + c);
        return colors[(n & 0x7fffffff) % colors.Length];
    }

    static Border Avatar(string name, string uid, double size)
    {
        var tint = Tint(uid.Length > 0 ? uid : name);
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = new SolidColorBrush(Color.FromArgb(60, tint.R, tint.G, tint.B)),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock
            {
                Text = name.Length > 0 ? System.Globalization.StringInfo.GetNextTextElement(name).ToUpperInvariant() : "?",
                FontWeight = FontWeights.SemiBold,
                FontSize = size * 0.42,
                Foreground = new SolidColorBrush(tint),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }

    void AddMessage(RoomMessage m)
    {
        if (_hidden.Contains(m.Uid) || _rows.ContainsKey(m.Id))
            return;
        var at = DateTimeOffset.FromUnixTimeMilliseconds(m.Time).LocalDateTime;
        var mine = m.Uid == _me;
        if (_lastAt.Date != at.Date || _rows.Count == 0)
        {
            Log.Children.Add(new TextBlock
            {
                Text = at.Date == DateTime.Today ? "Today" : at.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : at.ToString("d MMMM"),
                FontSize = 12,
                Foreground = Res("MutedBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 10),
            });
            _group = null;
        }
        // Messages one person sends in a row sit together under one name.
        if (_group == null || _lastUid != m.Uid || at - _lastAt > TimeSpan.FromMinutes(5))
        {
            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            head.Children.Add(new TextBlock { Text = m.Name, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Tint(m.Uid)) });
            if (mine)
                head.Children.Add(new TextBlock { Text = "you", FontSize = 12, Foreground = Res("MutedBrush"), VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(new TextBlock { Text = at.ToString("t"), FontSize = 12, Foreground = Res("MutedBrush"), VerticalAlignment = VerticalAlignment.Center });
            _group = new StackPanel { Spacing = 2 };
            _group.Children.Add(head);
            var block = new Grid { ColumnSpacing = 12, Margin = new Thickness(0, 0, 0, 14) };
            block.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            block.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            block.Children.Add(Avatar(m.Name, m.Uid, 36));
            Grid.SetColumn(_group, 1);
            block.Children.Add(_group);
            Log.Children.Add(block);
        }
        _lastUid = m.Uid;
        _lastAt = at;
        // The answers sit below the message they belong to.
        var row = new StackPanel();
        row.Children.Add(Line(m, mine));
        row.Children.Add(_under[m.Id] = new Controls.WrapRow { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 3, 0, 6) });
        if (m.Reactions is { Count: > 0 } felt)
            _feelings[m.Id] = felt;
        PaintFeelings(m.Id);
        _group.Children.Add(row);
        _rows[m.Id] = (row, m.Uid);
        // A room left open for days stays light.
        while (Log.Children.Count > 400)
            Log.Children.RemoveAt(1);
    }

    FrameworkElement Line(RoomMessage m, bool mine)
    {
        var trimmed = m.Text.Trim();
        var code = trimmed.Length > 6 && trimmed.StartsWith("```", StringComparison.Ordinal) && trimmed.EndsWith("```", StringComparison.Ordinal);
        var text = new TextBlock
        {
            Text = code ? trimmed.Trim('`').Trim('\n', '\r') : m.Text,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            Foreground = Res("SoftBrush"),
            LineHeight = 21,
        };
        if (!code && OnlyEmoji(trimmed))
            (text.FontSize, text.LineHeight) = (38, 50);
        if (code)
            text.FontFamily = (FontFamily)Application.Current.Resources["MonoFont"];
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Opacity = 0, VerticalAlignment = VerticalAlignment.Top };
        Button Tool(string glyph, string tip, Action act)
        {
            var b = new Button { Content = new FontIcon { Glyph = glyph, FontSize = 12 }, Style = ButtonStyle("QuietButton"), BorderThickness = new Thickness(0), Padding = new Thickness(6, 3, 6, 3) };
            ToolTipService.SetToolTip(b, tip);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => act();
            b.GotFocus += (_, _) => tools.Opacity = 1;
            b.LostFocus += (_, _) => tools.Opacity = 0;
            return b;
        }
        tools.Children.Add(FeelButton(m.Id, Tool));
        if (m.Gif == null)
            tools.Children.Add(Tool("", "Put this in the Code page", () => UseInAgent?.Invoke(m.Text)));
        tools.Children.Add(Tool("", "Copy", () =>
        {
            var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
            data.SetText(m.Gif != null ? "https://giphy.com/gifs/" + m.Gif.Id : m.Text);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
        }));
        if (mine)
            tools.Children.Add(Tool("", "Delete for everyone", () => _ = SendJson(new() { ["type"] = "delete", ["id"] = m.Id })));
        else
            tools.Children.Add(Tool("", "Hide " + m.Name, () => Hide(m.Uid, m.Name)));
        var row = new Grid { ColumnSpacing = 8, Background = new SolidColorBrush(Colors.Transparent), MinHeight = 26 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (m.Gif != null)
            row.Children.Add(Moving(m.Gif, m.Text));
        else if (code)
            row.Children.Add(new Border
            {
                Background = Res("CodeBrush"),
                BorderBrush = Res("LineBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 8, 12, 8),
                Child = text,
            });
        else
            row.Children.Add(text);
        Grid.SetColumn(tools, 1);
        row.Children.Add(tools);
        row.PointerEntered += (_, _) => tools.Opacity = 1;
        row.PointerExited += (_, _) => tools.Opacity = 0;
        return row;
    }

    void Hide(string uid, string name)
    {
        _hidden.Add(uid);
        foreach (var (id, (row, _)) in _rows.Where(r => r.Value.Uid == uid).ToList())
        {
            _rows.Remove(id);
            TakeOut(row);
        }
        Say("You will not see messages from " + name + " until you restart the app.");
    }

    void PaintPeople(List<RoomPerson> users)
    {
        SetState(users.Count <= 1 ? "Connected · just you right now" : "Connected · " + users.Count + " people here", true);
        PeopleTitle.Text = "Online · " + users.Count;
        People.Children.Clear();
        foreach (var u in users.OrderByDescending(u => u.Uid == _me).Take(200))
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            row.Children.Add(Avatar(u.Name, u.Uid, 28));
            row.Children.Add(new TextBlock
            {
                Text = u.Name + (u.Uid == _me ? " (you)" : ""),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 140,
                Foreground = Res("SoftBrush"),
            });
            People.Children.Add(row);
        }
    }

    // ------------------------------------------------------------------ writing and scrolling

    void ToEnd()
    {
        NewMessages.Visibility = Visibility.Collapsed;
        _queue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            Scroll.UpdateLayout();      // the new message has to be measured first, or the view stops just above it
            Scroll.ChangeView(null, Scroll.ScrollableHeight, null, true);
        });
    }

    void Scroll_ViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        _stick = Scroll.VerticalOffset >= Scroll.ScrollableHeight - 60;
        if (_stick)
            NewMessages.Visibility = Visibility.Collapsed;
    }

    void NewMessages_Click(object sender, RoutedEventArgs e) => ToEnd();

    void Message_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (MessageBox.Text.Length == 0 || DateTime.UtcNow - _typedAt < TimeSpan.FromSeconds(2))
            return;
        _typedAt = DateTime.UtcNow;
        _ = SendJson(new() { ["type"] = "typing" });
    }

    async void Send_Click(object sender, RoutedEventArgs e) => await Send();

    async void Message_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        var shift = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (e.Key != VirtualKey.Enter || shift)
            return;
        e.Handled = true;
        await Send();
    }

    async Task Send()
    {
        var text = MessageBox.Text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        if (text.Length == 0)
            return;
        MessageBox.Text = "";
        if (await SendJson(new() { ["type"] = "chat", ["text"] = text }))
            return;
        if (MessageBox.Text.Length == 0)
            MessageBox.Text = text;     // not sent: give it back
        Say("Not connected, so that was not sent.");
    }
}
