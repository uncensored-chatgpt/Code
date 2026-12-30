using System.Net.Http.Headers;
using System.Text.Json;

namespace NoFilterGPT.Code.Services;

// Speaking instead of typing, the way nofiltergpt.com does it: the app records the microphone (MicRecorder) and our
// server writes it out as text, through the same /api/media/audio the site's microphone button uses. For people
// who are signed in; the server allows 200 recordings an hour per person.
public static class Voice
{
    // About 6 MB of sound: long enough for any instruction, short enough to send quickly.
    public static readonly TimeSpan Longest = TimeSpan.FromMinutes(3);

    static readonly HttpClient Http = Client();

    static HttpClient Client()
    {
        var http = Offline.Client(TimeSpan.FromSeconds(60));
        http.DefaultRequestHeaders.UserAgent.ParseAdd("NoFilterGPT-Code/" + Updater.CurrentVersion);
        return http;
    }

    // Said wherever a recording is made: the sound does not stay on this PC.
    public const string Where = "The sound is sent to NoFilterGPT's server, which writes it out as text.";

    // A connection that drops or a server that stumbles gets one more try by itself; after that the person decides.
    public static async Task<string> Transcribe(byte[] wav, CancellationToken cancel = default)
    {
        try { return await Once(wav, cancel).ConfigureAwait(false); }
        catch (Exception ex) when (ex is HttpRequestException and not OfflineException or VoiceException { Passing: true } && !cancel.IsCancellationRequested)
        {
            await Task.Delay(1500, cancel).ConfigureAwait(false);
            return await Once(wav, cancel).ConfigureAwait(false);
        }
    }

    static async Task<string> Once(byte[] wav, CancellationToken cancel)
    {
        // Names in quotes, as a browser sends them: the server reads no part without them (.NET leaves them off).
        using var form = new MultipartFormDataContent();
        var action = new StringContent("transcribeAudio");
        action.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = "\"action\"" };
        form.Add(action);
        var audio = new ByteArrayContent(wav);
        audio.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        audio.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = "\"audio\"", FileName = "\"recording.wav\"" };
        form.Add(audio);
        using var req = new HttpRequestMessage(HttpMethod.Post, Account.Server + "/api/media/audio") { Content = form };
        if (Account.SignedIn)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Account.Key);
        using var res = await Http.SendAsync(req, cancel).ConfigureAwait(false);
        if ((int)res.StatusCode == 401)
            throw new VoiceException("Sign in to use voice typing.");
        if ((int)res.StatusCode == 429)
            throw new VoiceException("You've used voice a lot in the last hour. Wait a little, then try again.");
        if (!res.IsSuccessStatusCode)
            throw new VoiceException("The voice service didn't answer.", passing: (int)res.StatusCode >= 500);
        var body = await res.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String ? (text.GetString() ?? "").Trim() : "";
        }
        catch (JsonException)
        {
            throw new VoiceException("The voice service gave an answer the app couldn't read.", passing: true);
        }
    }

    // Whether there is no sound in it at all (a muted microphone). The service writes "Thank you." for silence, so such a
    // recording is not sent. Set low on purpose: a quiet voice must always get through.
    public static bool Silent(byte[] wav)
    {
        var at = wav.AsSpan().IndexOf("data"u8);
        if (at < 0)
            return true;
        const int Window = 1600;                        // a tenth of a second at 16 kHz
        var sound = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(wav.AsSpan(Math.Min(at + 8, wav.Length)));
        for (var from = 0; from + Window <= sound.Length; from += Window)
        {
            double sum = 0;
            foreach (var one in sound.Slice(from, Window))
                sum += (double)one * one;
            if (Math.Sqrt(sum / Window) > 40)           // of 32768
                return false;
        }
        return true;
    }

    // A made-up recording in place of the microphone, for test copies only, so tests never hear the room.
    public static string? TestRecording =>
        OneCopy.TestCopy && Environment.GetEnvironmentVariable("NOFILTERGPT_VOICE_FILE") is { Length: > 0 } file ? file : null;
}

// Something the person can act on; Settings = the system keeps the microphone from the app, Passing = may work a moment later.
public sealed class VoiceException(string message, bool settings = false, bool passing = false) : Exception(message)
{
    public bool Settings { get; } = settings;
    public bool Passing { get; } = passing;
}
