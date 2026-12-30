using System.Text.Json;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

// A mini-tool the user made that has a page of its own.
public sealed partial class OwnToolView : UserControl
{
    readonly MyTools.Tool _tool;
    readonly Border _place = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
    readonly StackPanel _under = new() { Margin = new Thickness(0, 0, 14, 16) };
    readonly TextBlock _note;
    readonly CancellationTokenSource _closed = new();
    WebView2? _web;
    public event Action<string, string>? UseInCode;
    public bool Shared => _tool.Shared;

    public OwnToolView(MyTools.Tool tool, FrameworkElement buttons)
    {
        _tool = tool;
        _note = new TextBlock { FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["AccentBrush"] };
        _place.BorderBrush = (Brush)Application.Current.Resources["LineBrush"];
        _place.Margin = new Thickness(0, 0, 14, 12);
        var top = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 14, 12) };
        top.Children.Add(buttons);
        top.Children.Add(new TextBlock { Text = tool.Name, FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (tool.Shared)
            top.Children.Add(new TextBlock { Text = "by " + (tool.Author.Length > 0 ? tool.Author : "a user") + ". " + tool.Where, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["AccentBrush"] });
        top.Children.Add(new TextBlock { Text = tool.About, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["MutedBrush"] });
        _under.Children.Add(_note);
        var page = new Grid();
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(_place, 1);
        Grid.SetRow(_under, 2);
        page.Children.Add(top);
        page.Children.Add(_place);
        page.Children.Add(_under);
        Content = page;
        _ = Open();
    }

    async Task Open()
    {
        try
        {
            var web = _web = new WebView2 { DefaultBackgroundColor = Windows.UI.Color.FromArgb(255, 17, 17, 17) };
            AutomationProperties.SetName(web, _tool.Name);
            _place.Child = web;
            await AgentBrowser.InPlace(web);
            await web.EnsureCoreWebView2Async(await ToolRunner.Environment(_tool));
            if (_closed.IsCancellationRequested)
                return;
            await ToolRunner.Connect(web.CoreWebView2, _tool, Got, _closed.Token);
            web.CoreWebView2.Navigate(ToolRunner.Address(_tool));
        }
        catch (Exception ex) when (!_closed.IsCancellationRequested) { _note.Text = "The page could not be opened: " + ex.Message; }
        catch (Exception) { }
    }

    // The page says it has a result: the same buttons as under every other mini-tool.
    void Got(JsonElement m)
    {
        if (!m.TryGetProperty("result", out var body))
            return;
        _under.Children.Clear();
        _under.Children.Add(_note);
        _note.Text = "";
        try
        {
            var made = ToolRunner.Answer(body);
            if (made.Text.Length > 0 || made.Picture != null)
                _under.Children.Add(new ResultBar(made, "", _tool.Name, (file, text) => UseInCode?.Invoke(file, text)));
        }
        catch (MiniTools.Refused ex) { _note.Text = ex.Message; }
    }

    public void Close()
    {
        _closed.Cancel();
        try { _web?.Close(); }
        catch (Exception) { }
    }
}
