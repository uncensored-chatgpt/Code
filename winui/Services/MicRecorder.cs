using Windows.Devices.Enumeration;
using Windows.Media.Capture;
using Windows.Media.MediaProperties;
using Windows.Storage.Streams;

namespace NoFilterGPT.Code.Services;

// Records the microphone as a WAV, 16 kHz mono: what the voice service reads best, and small (about 2 MB a minute).
// It stays in memory and is never saved. The Mac has its own version (mac/Core/Mac/MicRecorder.cs).
public sealed class MicRecorder
{
    public const string SettingsLink = "ms-settings:privacy-microphone";

    readonly MediaCapture _capture;
    readonly InMemoryRandomAccessStream _stream;

    MicRecorder(MediaCapture capture, InMemoryRandomAccessStream stream) => (_capture, _stream) = (capture, stream);

    public static async Task<MicRecorder> Start()
    {
        var mics = await DeviceInformation.FindAllAsync(DeviceClass.AudioCapture);
        if (mics.Count == 0)
            throw new VoiceException("No microphone found. Plug one in (or a headset), then try again.");
        var capture = new MediaCapture();
        var stream = new InMemoryRandomAccessStream();
        try
        {
            await capture.InitializeAsync(new MediaCaptureInitializationSettings
            {
                StreamingCaptureMode = StreamingCaptureMode.Audio,
                MediaCategory = MediaCategory.Speech,
            });
            var profile = MediaEncodingProfile.CreateWav(AudioEncodingQuality.Low);
            profile.Audio = AudioEncodingProperties.CreatePcm(16000, 1, 16);
            await capture.StartRecordToStreamAsync(profile, stream);
            return new MicRecorder(capture, stream);
        }
        catch (Exception ex)
        {
            capture.Dispose();
            stream.Dispose();
            if (ex is UnauthorizedAccessException)
                throw new VoiceException("Windows is keeping the microphone from apps. Turn on \"Let desktop apps access your microphone\" in Settings, then try again.", true);
            throw new VoiceException("The microphone didn't start: " + ex.Message);
        }
    }

    public async Task<byte[]> Stop()
    {
        try
        {
            await _capture.StopRecordAsync();
            var size = (uint)_stream.Size;
            using var reader = new DataReader(_stream.GetInputStreamAt(0));
            await reader.LoadAsync(size);
            var wav = new byte[size];
            reader.ReadBytes(wav);
            return wav;
        }
        finally
        {
            _capture.Dispose();
            _stream.Dispose();
        }
    }

    public async Task Cancel()
    {
        try { await _capture.StopRecordAsync(); }
        catch (Exception) { }
        finally
        {
            _capture.Dispose();
            _stream.Dispose();
        }
    }
}
