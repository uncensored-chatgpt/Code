namespace NoFilterGPT.Code.Services;

// The Mac's own version of winui/Services/MicRecorder.cs: the microphone through native/nfg.m, as a WAV, 16 kHz mono.
// macOS asks the person once whether the app may listen; the sound goes to a temporary file that is deleted right away.
public sealed class MicRecorder
{
    public const string SettingsLink = "x-apple.systempreferences:com.apple.preference.security?Privacy_Microphone";

    readonly string _file;

    MicRecorder(string file) => _file = file;

    public static async Task<MicRecorder> Start()
    {
        var allowed = Native.MicAllowed();
        if (allowed == 0)
        {
            Native.MicAsk();
            for (var i = 0; i < 480 && (allowed = Native.MicAllowed()) == 0; i++)       // up to two minutes to answer
                await Task.Delay(250);
        }
        if (allowed != 1)
            throw new VoiceException("macOS is keeping the microphone from NoFilterGPT Code. Turn it on in System Settings › Privacy & Security › Microphone, then try again.", true);
        var file = Path.Combine(Path.GetTempPath(), "nofiltergpt-voice-" + Guid.NewGuid().ToString("N") + ".wav");
        if (!Native.RecordStart(file))
            throw new VoiceException("The microphone didn't start. Check that one is connected, then try again.");
        return new MicRecorder(file);
    }

    public async Task<byte[]> Stop()
    {
        Native.RecordStop();
        try { return await File.ReadAllBytesAsync(_file); }
        finally { Forget(); }
    }

    public Task Cancel()
    {
        Native.RecordStop();
        Forget();
        return Task.CompletedTask;
    }

    void Forget()
    {
        try { File.Delete(_file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
