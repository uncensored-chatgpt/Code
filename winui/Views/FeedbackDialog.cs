using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

// "Feedback & support": goes to the website's feedback form (/api/feedback), which keeps it and emails the team.
// The app version and the system go along, nothing else: no chats, files or logs.
public static class FeedbackDialog
{
    static readonly HttpClient Http = Offline.Client(TimeSpan.FromSeconds(30));
    static readonly string[] Kinds = ["Something isn't working", "An idea", "A question", "Other"];

    static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    public static async Task Show(XamlRoot over)
    {
        var kind = new ComboBox { ItemsSource = Kinds, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(kind, "What is it about");
        var message = new TextBox
        {
            PlaceholderText = "Tell us what happened, or what you'd like", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            MaxLength = 3800, Height = 150,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(message, ScrollBarVisibility.Auto);
        AutomationProperties.SetName(message, "Your message");
        var email = new TextBox { Text = Account.Email, PlaceholderText = "Your email, so we can write back (optional)", MaxLength = 254 };
        AutomationProperties.SetName(email, "Your email");
        var problem = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Res("ErrorBrush"), Visibility = Visibility.Collapsed };
        var body = new StackPanel
        {
            Spacing = 10, Width = 440,
            Children =
            {
                new TextBlock { Text = "Found a problem, have an idea or need help? We read every message.", TextWrapping = TextWrapping.Wrap, Foreground = Res("SoftBrush") },
                kind, message, email,
                new TextBlock { Text = "Your app version and Windows version are sent with it. Nothing from your chats or files.", TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Res("SoftBrush") },
                problem,
            },
        };
        var dialog = new ContentDialog
        {
            Title = "Feedback & support", Content = body, PrimaryButtonText = "Send", CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = over, IsPrimaryButtonEnabled = false,
        };
        message.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = message.Text.Trim().Length > 0;
        var sent = false;
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var wait = args.GetDeferral();
            args.Cancel = true;      // stays open until it went through
            dialog.IsPrimaryButtonEnabled = false;
            dialog.PrimaryButtonText = "Sending…";
            problem.Visibility = Visibility.Collapsed;
            var why = await Send(Kinds[Math.Max(0, kind.SelectedIndex)], message.Text.Trim(), email.Text.Trim());
            if (why == null)
            {
                sent = true;
                args.Cancel = false;
            }
            else
            {
                problem.Text = why;
                problem.Visibility = Visibility.Visible;
                dialog.PrimaryButtonText = "Send";
                dialog.IsPrimaryButtonEnabled = true;
            }
            wait.Complete();
        };
        try
        {
            await dialog.ShowAsync();
            if (sent)
                await new ContentDialog
                {
                    Title = "Thanks!", CloseButtonText = "Close", XamlRoot = over,
                    Content = new TextBlock
                    {
                        TextWrapping = TextWrapping.Wrap, Foreground = Res("SoftBrush"),
                        Text = email.Text.Trim().Length > 0 ? "We got your message and will write back to " + email.Text.Trim() + " if we need to." : "We got your message.",
                    },
                }.ShowAsync();
        }
        catch (Exception) { }       // another window of the app is open already
    }

    // Null when it went through, otherwise what to tell them.
    public static async Task<string?> Send(string kind, string message, string email)
    {
        var text = "[NoFilterGPT Code " + Updater.CurrentVersion + " · " + System.Runtime.InteropServices.RuntimeInformation.OSDescription.Trim()
            + " · " + kind + (Account.SignedIn ? " · " + (Account.Pro ? "Pro" : "Free") : " · not signed in") + "]\n\n" + message;
        var json = JsonSerializer.Serialize(new { message = text, rating = 0, email = email.Length > 0 ? email : null });
        try
        {
            using var res = await Http.PostAsync(Account.Server + "/api/feedback", new StringContent(json, Encoding.UTF8, "application/json"));
            if (res.IsSuccessStatusCode)
                return null;
            var said = await res.Content.ReadAsStringAsync();
            if ((int)res.StatusCode == 429)
            {
                try { return JsonDocument.Parse(said).RootElement.GetProperty("message").GetString() ?? "You've sent a lot of messages recently. Please try again later."; }
                catch (Exception) { return "You've sent a lot of messages recently. Please try again later."; }
            }
            return "Your message couldn't be sent right now. Please try again soon.";
        }
        catch (OfflineException) { return Offline.Sorry("Sending your message"); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            return Backup.InUse ? Backup.OnlyCoding : System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable()
                ? "Your message couldn't be sent right now. Please try again soon."
                : "You're not connected to the internet. Please check your connection and try again.";
        }
    }
}
