using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

// Speaking instead of typing, as on nofiltergpt.com: press the microphone, talk, press it again. The recording goes
// to our voice service, and what you said lands in the message box to check before sending; it never sends itself.
// The bar above the box says where the sound goes and has the way out: Cancel while recording or writing out, and
// Try again when writing out failed, so nobody has to say it all twice.
public sealed partial class AgentPage
{
    MicRecorder? _mic;
    bool _micTest;                      // a test copy "recording" a made-up file
    bool _micComing;                    // asked for, not open yet
    CancellationTokenSource? _writingOut;  // writing out what was said
    byte[]? _unwritten;                 // a recording that could not be written out; in memory only
    DateTime _micSince;
    DispatcherTimer? _micClock;

    // Leaving the page drops a recording that's still going; nothing is sent.
    void SetUpVoice()
    {
        Unloaded += async (_, _) => await DropVoice();
        VoiceLook();
    }

    async void Voice_Click(object sender, RoutedEventArgs e)
    {
        if (_writingOut != null || _micComing)
            return;
        if (_mic != null || _micTest)
        {
            await VoiceStop();
            return;
        }
        if (Offline.On)
        {
            NeedsInternet("Voice typing");
            return;
        }
        if (!Account.SignedIn)
        {
            ShowBanner("Voice typing uses NoFilterGPT's server. Sign in to use it.", InfoBarSeverity.Informational, "Sign in", () => { Banner.IsOpen = false; _ = SignIn(); });
            return;
        }
        _micComing = true;
        try
        {
            if (Voice.TestRecording != null)
                _micTest = true;
            else
                _mic = await MicRecorder.Start();
        }
        catch (VoiceException ex)
        {
            ShowBanner(ex.Message, InfoBarSeverity.Warning, ex.Settings ? "Open settings" : null, ex.Settings ? () => OpenInBrowser(MicRecorder.SettingsLink) : null);
            return;
        }
        finally { _micComing = false; }
        _unwritten = null;
        _micSince = DateTime.UtcNow;
        _micClock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _micClock.Tick += async (_, _) =>
        {
            var took = DateTime.UtcNow - _micSince;
            VoiceTime.Text = took.ToString(@"m\:ss");
            if (took >= Voice.Longest)
                await VoiceStop();
        };
        _micClock.Start();
        VoiceLook();
    }

    async Task VoiceStop()
    {
        StopMicClock();
        var (mic, test) = (_mic, _micTest);
        (_mic, _micTest) = (null, false);
        if (mic == null && !test)
            return;
        await WriteOut(async () => test ? await File.ReadAllBytesAsync(Voice.TestRecording!) : await mic!.Stop());
    }

    async void VoiceAgain_Click(object sender, RoutedEventArgs e)
    {
        if (_unwritten is { } again && _writingOut == null)
            await WriteOut(() => Task.FromResult(again));
    }

    async void VoiceDrop_Click(object sender, RoutedEventArgs e)
    {
        await DropVoice();
        Prompt.Focus(FocusState.Programmatic);
    }

    // Throws away what was said, whether it is still being recorded, being written out, or waiting for another try.
    async Task DropVoice()
    {
        StopMicClock();
        var mic = _mic;
        (_mic, _micTest, _unwritten) = (null, false, null);
        _writingOut?.Cancel();
        _writingOut = null;
        VoiceLook();
        if (mic != null)
            await mic.Cancel();
    }

    async Task WriteOut(Func<Task<byte[]>> sound)
    {
        var mine = _writingOut = new CancellationTokenSource();
        _unwritten = null;
        VoiceLook();
        byte[]? wav = null;
        var problem = "";
        try
        {
            wav = await sound();
            var said = Voice.Silent(wav) ? "" : await Voice.Transcribe(wav, mine.Token);
            if (_writingOut != mine)
                return;                 // cancelled meanwhile: what comes back is not wanted any more
            if (said.Length == 0)
                ShowBanner("Didn't hear anything. Check that the microphone isn't muted, then try again.", InfoBarSeverity.Informational);
            else
                PutInPrompt(said);
        }
        catch (VoiceException ex) { problem = ex.Message; }
        catch (OfflineException) { problem = Offline.Sorry("Writing out what you said"); }
        catch (HttpRequestException) { problem = Backup.InUse ? Backup.OnlyCoding : "Couldn't reach the voice service. Check the internet connection."; }
        catch (OperationCanceledException) { problem = "The voice service took too long."; }
        catch (Exception ex) { problem = "Couldn't write out what you said: " + ex.Message; }
        finally
        {
            if (_writingOut == mine)
            {
                _writingOut = null;
                _unwritten = problem.Length > 0 ? wav : null;
                VoiceLook(problem);
                if (problem.Length > 0 && wav == null)
                    ShowBanner(problem, InfoBarSeverity.Warning);
            }
            mine.Dispose();
        }
    }

    // After what's already there, so a sentence can be spoken in pieces.
    void PutInPrompt(string said)
    {
        var before = Prompt.Text;
        if (before.Length > 0 && !char.IsWhiteSpace(before[^1]))
            said = " " + said;
        Prompt.Text = before + said;
        Prompt.Focus(FocusState.Programmatic);
        Prompt.SelectionStart = Prompt.Text.Length;
    }

    void StopMicClock()
    {
        _micClock?.Stop();
        _micClock = null;
    }

    void VoiceLook(string problem = "")
    {
        bool recording = _mic != null || _micTest, busy = _writingOut != null, failed = _unwritten != null;
        VoiceIcon.Glyph = recording ? "\uE71A" : "\uE720";      // stop, microphone
        if (recording)
            VoiceIcon.Foreground = (Brush)Application.Current.Resources["AccentBrush"];
        else
            VoiceIcon.ClearValue(IconElement.ForegroundProperty);
        VoiceIcon.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
        VoiceBusy.IsActive = busy;
        VoiceBusy.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        VoiceTime.Text = "0:00";
        VoiceTime.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
        var (name, tip) = busy ? ("Writing out what you said", "Writing out what you said…")
            : recording ? ("Stop and write out what you said", "Press again when you're done")
            : Offline.On ? ("Speak your message, needs internet", "Speaking needs the internet. Offline mode is on.")
            : ("Speak your message", "Speak instead of typing. " + Voice.Where);
        AutomationProperties.SetName(VoiceButton, name);
        ToolTipService.SetToolTip(VoiceButton, tip);
        VoiceButton.Opacity = Offline.On && !recording && !busy ? 0.45 : 1;

        VoiceBar.Visibility = recording || busy || failed ? Visibility.Visible : Visibility.Collapsed;
        VoiceSays.Text = recording ? "Recording. Press stop when you're done. " + Voice.Where
            : busy ? "Writing out what you said on NoFilterGPT's server…"
            : failed ? problem + " Your recording is still here." : "";
        VoiceAgain.Visibility = failed ? Visibility.Visible : Visibility.Collapsed;
        VoiceDrop.Content = failed ? "Delete it" : "Cancel";
        AutomationProperties.SetName(VoiceDrop, failed ? "Delete the recording" : recording ? "Cancel the recording" : "Cancel writing it out");
    }
}
