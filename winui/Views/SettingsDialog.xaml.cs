using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NoFilterGPT.Code.Models;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

public sealed partial class SettingsDialog : ContentDialog
{
    public SettingsDialog(PublicConfig config)
    {
        InitializeComponent();
        Resources["ContentDialogMaxWidth"] = 780.0;      // the stock one is too narrow for two columns
        SetUpUpdates();
        OfflineSwitch.IsOn = Offline.On;
        foreach (var ep in config.Endpoints)
            AddRow(ep, open: false);
        PaintAccount();
        PaintParts(AccountPart);
        Opened += (_, _) => Fit();
    }

    // ---------- the parts ----------

    void PaintParts(FrameworkElement open)
    {
        Parts.Items.Clear();
        var parts = new List<(string Name, string Glyph, FrameworkElement Part)> { ("Account", "\uE77B", AccountPart), ("Offline mode", "\uF384", OfflinePart) };
        // Only for accounts that may use other clouds. What is saved stays saved.
        if (Account.Others)
            parts.Add(("Own models", "\uE753", ModelsPart));
        parts.Add(("Updates", "\uE777", UpdatesPart));
        parts.Add(("Help", "\uE897", HelpPart));
        foreach (var (name, glyph, part) in parts)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            row.Children.Add(new FontIcon { Glyph = glyph, FontSize = 15 });
            row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            var item = new ListViewItem { Content = row, Tag = part, MinHeight = 40, Padding = new Thickness(12, 0, 8, 0) };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(item, name);
            Parts.Items.Add(item);
        }
        Show(open);
    }

    void Show(FrameworkElement part) =>
        Parts.SelectedItem = Parts.Items.OfType<ListViewItem>().FirstOrDefault(i => i.Tag == part) ?? Parts.Items[0];

    void Parts_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if ((Parts.SelectedItem as ListViewItem)?.Tag is not FrameworkElement open)
            return;
        foreach (var part in new FrameworkElement[] { AccountPart, OfflinePart, ModelsPart, UpdatesPart, HelpPart })
            part.Visibility = part == open ? Visibility.Visible : Visibility.Collapsed;
        Scroll.ChangeView(null, 0, null, disableAnimation: true);
    }

    // A small window: the names on the left go, their pictures stay.
    void Fit()
    {
        var room = XamlRoot.Size;
        Box.Width = Math.Clamp(room.Width - 100, 300, 680);
        Box.Height = Math.Clamp(room.Height - 230, 200, 400);
        if (Box.Width >= 560)
            return;
        Side.Width = new GridLength(44);
        Box.ColumnSpacing = 10;
        foreach (var item in Parts.Items.OfType<ListViewItem>())
            if (item.Content is StackPanel { Children: [_, TextBlock name] })
            {
                name.Visibility = Visibility.Collapsed;
                ToolTipService.SetToolTip(item, name.Text);
            }
    }

    // Only the switch and the own models are saved with a button, so it is there once one of them was changed.
    void Changed()
    {
        PrimaryButtonText = "Save";
        CloseButtonText = "Cancel";
    }

    void Offline_Toggled(object sender, RoutedEventArgs e)
    {
        if (OfflineSwitch.IsOn != Offline.On)
            Changed();
    }

    // What the switch says when they press Save.
    public bool OfflineWanted => OfflineSwitch.IsOn;

    // ---------- account ----------

    // They pressed Sign in or Switch account: the window does it once this one is closed, where the sign-in reports.
    public bool SignInAsked { get; private set; }

    void PaintAccount()
    {
        var on = Account.SignedIn;
        AccountText.Text = !on ? "Not signed in" : Account.Email.Length > 0 ? Account.Email : "Signed in";
        PlanText.Text = !on ? "Models on your PC work without an account." : Account.Pro ? "Pro plan" : "Free plan";
        SignButton.Content = on ? "Sign out" : "Sign in";
        SwitchButton.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    async void Sign_Click(object sender, RoutedEventArgs e)
    {
        if (!Account.SignedIn)
        {
            SignInAsked = true;
            Hide();
            return;
        }
        SignButton.IsEnabled = SwitchButton.IsEnabled = false;
        await Account.SignOut();
        SignButton.IsEnabled = SwitchButton.IsEnabled = true;
        PaintAccount();
        PaintParts(AccountPart);
        Fit();
    }

    void Switch_Click(object sender, RoutedEventArgs e)
    {
        SignInAsked = true;
        Hide();
    }

    // They pressed Send feedback: the window opens the form once this one is closed (one dialog at a time).
    public bool FeedbackAsked { get; private set; }

    void Feedback_Click(object sender, RoutedEventArgs e)
    {
        FeedbackAsked = true;
        Hide();
    }

    // ---------- version and updates ----------

    // They pressed "Restart and update": the window does it once this one is closed.
    public bool RestartAsked { get; private set; }
    // They pressed Reset: the window asks once this one is closed.
    public bool ResetAsked { get; private set; }
    void Reset_Click(object sender, RoutedEventArgs e)
    {
        ResetAsked = true;
        Hide();
    }
    bool _checking;

    void SetUpUpdates()
    {
        VersionText.Text = "Version " + Updater.CurrentVersion;
        NewsLink.NavigateUri = new Uri(Account.NewsUrl);
        // A copy that was not installed has nothing that could be replaced.
        UpdateButton.Visibility = Updater.Installed ? Visibility.Visible : Visibility.Collapsed;
        if (Updater.ReadyVersion != null)
            PaintReady();
        void Doing(string what) => DispatcherQueue.TryEnqueue(() =>
        {
            if (_checking)
                Say(what);
        });
        Opened += (_, _) => Updater.Doing += Doing;
        Closed += (_, _) => Updater.Doing -= Doing;
    }

    void Say(string text)
    {
        UpdateState.Text = text;
        UpdateState.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void PaintReady()
    {
        UpdateButton.Content = "Restart and update";
        UpdateButton.Style = (Style)Application.Current.Resources["PrimaryButton"];
        Say("Version " + Updater.ReadyVersion + " is ready. It installs when you close the app, or restart now."
            + (Updater.Notes.Length > 0 ? "\nNew: " + Updater.Notes : ""));
    }

    void Update_Click(object sender, RoutedEventArgs e)
    {
        if (Updater.ReadyVersion == null)
        {
            _ = CheckUpdates();
            return;
        }
        RestartAsked = true;
        Hide();
    }

    void UpdatePassword_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter)
            return;
        e.Handled = true;       // Enter would press Save
        _ = CheckUpdates();
    }

    public async Task CheckUpdates()
    {
        if (_checking)
            return;
        _checking = true;
        Show(UpdatesPart);
        if (UpdatePassword.Visibility == Visibility.Visible && UpdatePassword.Password.Trim().Length > 0)
            Updater.Password = UpdatePassword.Password;
        UpdateButton.IsEnabled = false;
        Say("Looking for a newer version\u2026");
        string answer;
        try { answer = await Updater.Check(); }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or OperationCanceledException)
        {
            answer = "The update server could not be reached. Check your internet connection and try again.";
        }
        catch (Exception ex) { answer = "The check did not work: " + ex.Message; }
        _checking = false;
        UpdateButton.IsEnabled = true;
        UpdatePassword.Visibility = Updater.PasswordRefused ? Visibility.Visible : Visibility.Collapsed;
        if (Updater.ReadyVersion != null)
            PaintReady();
        else
            Say(answer);
    }

    sealed class Row
    {
        public string Id = "";
        public bool Removed;
        public double PriceIn, PriceOut;
        public TextBox Name = new(), Url = new(), Model = new(), Context = new();
        public PasswordBox Key = new();
        public CheckBox Json = new();
    }

    readonly List<Row> _rows = new();

    void AddEndpoint_Click(object sender, RoutedEventArgs e)
    {
        AddRow(new EndpointInfo { Id = "ep-" + Guid.NewGuid().ToString("N")[..8], ContextLength = 32768 }, open: true);
        Changed();
    }

    void AddRow(EndpointInfo ep, bool open)
    {
        var res = Application.Current.Resources;
        var row = new Row { Id = ep.Id, PriceIn = ep.PriceIn, PriceOut = ep.PriceOut };
        row.Name.Text = ep.Name;
        row.Name.PlaceholderText = "Name shown in the model list";
        row.Url.Text = ep.BaseUrl;
        row.Url.PlaceholderText = "Address, e.g. https://host/v1";
        row.Model.Text = ep.Model;
        row.Model.PlaceholderText = "Model id the server expects";
        row.Context.Text = ep.ContextLength > 0 ? ep.ContextLength.ToString() : "";
        row.Context.PlaceholderText = "Context length in tokens";
        row.Key.PlaceholderText = ep.KeySet ? "API key (saved; leave empty to keep it)" : "API key (optional)";
        row.Json.Content = "This model has no tool calling (describe the tools in the prompt instead)";
        row.Json.IsChecked = ep.JsonTools;
        row.Json.Foreground = (Microsoft.UI.Xaml.Media.Brush)res["SoftBrush"];

        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = (Microsoft.UI.Xaml.Media.Brush)res["MutedBrush"] };
        var test = new Button { Content = "Test", Style = (Style)res["QuietButton"] };
        var remove = new Button { Content = "Remove", Style = (Style)res["QuietButton"] };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(test);
        buttons.Children.Add(remove);
        var body = new StackPanel { Spacing = 6 };
        foreach (var child in new UIElement[] { row.Name, row.Url, row.Model, row.Key, row.Context, row.Json, buttons, status })
            body.Children.Add(child);
        var expander = new Expander
        {
            Header = ep.Name.Length > 0 ? ep.Name : "New model",
            Content = body,
            IsExpanded = open,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        row.Name.TextChanged += (_, _) => expander.Header = row.Name.Text.Trim().Length > 0 ? row.Name.Text.Trim() : "New model";
        remove.Click += (_, _) =>
        {
            row.Removed = true;
            Changed();
            EndpointRows.Children.Remove(expander);
        };
        test.Click += async (_, _) =>
        {
            status.Text = "Asking the server\u2026";
            status.Text = await TestEndpoint(row);
        };
        foreach (var box in new[] { row.Name, row.Url, row.Model, row.Context })
        {
            var was = box.Text;
            box.TextChanged += (_, _) => { if (box.Text != was) Changed(); };
        }
        row.Key.PasswordChanged += (_, _) => Changed();
        row.Json.Click += (_, _) => Changed();
        _rows.Add(row);
        // The ones that come with the app cannot be changed, so they are not listed here. They are
        // saved again as they were.
        if (!Account.IsOurs(ep.BaseUrl))
            EndpointRows.Children.Add(expander);
    }

    // Sends one tiny request to the endpoint, with the key typed here or the one already saved for it.
    static async Task<string> TestEndpoint(Row row)
    {
        var url = row.Url.Text.Trim().TrimEnd('/');
        var model = row.Model.Text.Trim();
        if (url.Length == 0 || model.Length == 0)
            return "Fill in the address and the model id first.";
        var key = row.Key.Password.Length > 0 ? row.Key.Password : LocalEndpoint.Find(row.Id, null) is { } saved && saved.BaseUrl != Account.ModelsUrl ? saved.ApiKey : "";
        try
        {
            using var http = Offline.Client(TimeSpan.FromSeconds(90));
            using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Post, url + "/chat/completions")
            {
                Content = new System.Net.Http.StringContent(JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    ["model"] = model,
                    ["max_tokens"] = 16,
                    ["messages"] = new[] { new Dictionary<string, string> { ["role"] = "user", ["content"] = "Reply with the single word: ready" } },
                }), System.Text.Encoding.UTF8, "application/json"),
            };
            if (key.Length > 0)
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);
            req.Headers.UserAgent.ParseAdd("NoFilterGPT-Code/1.1");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            using var res = await http.SendAsync(req);
            var text = await res.Content.ReadAsStringAsync();
            if (!res.IsSuccessStatusCode)
                return "\u2717 The server answered HTTP " + (int)res.StatusCode + ": " + AppConfig.ExtractError(text.Length > 300 ? text[..300] : text, (int)res.StatusCode);
            return "\u2713 Works. The model answered in " + (watch.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s.";
        }
        catch (Exception ex)
        {
            return "\u2717 Could not reach it: " + ex.Message;
        }
    }

    public string ToJson()
    {
        var endpoints = _rows.Where(r => !r.Removed && r.Url.Text.Trim().Length > 0 && r.Model.Text.Trim().Length > 0).Select(r => new Dictionary<string, object?>
        {
            ["id"] = r.Id,
            ["name"] = r.Name.Text.Trim().Length > 0 ? r.Name.Text.Trim() : r.Model.Text.Trim(),
            ["base_url"] = r.Url.Text.Trim().TrimEnd('/'),
            ["api_key"] = r.Key.Password,          // empty keeps the key already saved for this id
            ["model"] = r.Model.Text.Trim(),
            ["context_length"] = int.TryParse(r.Context.Text.Trim(), out var ctx) && ctx > 0 ? ctx : 32768,
            ["price_per_mtok_in"] = r.PriceIn,
            ["price_per_mtok_out"] = r.PriceOut,
            ["json_tools"] = r.Json.IsChecked == true,
        }).ToList();
        // Only what this window shows. Everything else in the settings file stays as it is.
        var body = new Dictionary<string, object?> { ["endpoints"] = endpoints };
        return JsonSerializer.Serialize(body);
    }
}
