using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace NoFilterGPT.Code.Services;

// Keeps an installed copy up to date on its own.
//
// The feed is one small JSON file (latest.json) next to the setup exe:
//   { "version": "1.2.0", "url": "NoFilterGPT-Code-Setup-1.2.0.exe", "sha256": "...", "size": 123, "notes": "...", "signature": "..." }
// The app looks at it shortly after start and every six hours. A newer version is downloaded in the background,
// checked (size, SHA-256, and a signature made with the release key whose public half ships in Assets\update-key.pub),
// and installed when the app closes, or right away from the "Restart and update" button.
// A file that fails any check is deleted and never run.
public static class Updater
{
    public static string CurrentVersion => Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";

    // Only a copy put there by the installer updates itself. A build run from the source folder is left alone.
    public static bool Installed => File.Exists(Path.Combine(AppContext.BaseDirectory, "installed.json"));

    public static string? ReadyVersion { get; private set; }
    public static string Notes { get; private set; } = "";
    static string? _readySetup;
    public static event Action? Ready;

    static string Folder => Path.Combine(UiSettings.DirectoryPath, "updates");

    // NOFILTERGPT_UPDATE_FEED, then update-feed.txt in the data folder, then the one shipped next to the app.
    public static string FeedUrl
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("NOFILTERGPT_UPDATE_FEED");
            if (!string.IsNullOrWhiteSpace(env))
                return env.Trim();
            foreach (var file in new[] { Path.Combine(UiSettings.DirectoryPath, "update-feed.txt"), Path.Combine(AppContext.BaseDirectory, "update-feed.txt") })
            {
                try
                {
                    if (File.Exists(file) && File.ReadAllText(file).Trim() is { Length: > 0 } url)
                        return url;
                }
                catch (Exception) { }
            }
            return "";
        }
    }

    // For a feed behind a password. It is typed once (in Settings) and kept in update-password.txt in the data folder.
    static string PasswordFile => Path.Combine(UiSettings.DirectoryPath, "update-password.txt");

    public static string Password
    {
        get
        {
            try { return File.Exists(PasswordFile) ? File.ReadAllText(PasswordFile).Trim() : ""; }
            catch (Exception) { return ""; }
        }
        set
        {
            try
            {
                Directory.CreateDirectory(UiSettings.DirectoryPath);
                if (value.Trim().Length == 0)
                    File.Delete(PasswordFile);
                else
                    File.WriteAllText(PasswordFile, value.Trim());
            }
            catch (Exception) { }
        }
    }

    static HttpClient Client(TimeSpan timeout)
    {
        var http = Offline.Client(timeout);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("NoFilterGPT-Code/" + CurrentVersion);
        if (Password is { Length: > 0 } password)
            http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", password);
        return http;
    }

    // True when the last look was turned away for want of the right password.
    public static bool PasswordRefused { get; private set; }
    // What the check is doing right now, for the window that asked for it. Comes from any thread.
    public static event Action<string>? Doing;

    static int _started;
    static readonly object Gate = new();
    static Task<string>? _check;

    // Returns a sentence for the person who pressed "Check for updates". A check that is already going on is joined, not doubled.
    public static Task<string> Check()
    {
        lock (Gate)
            return _check is { IsCompleted: false } ? _check : _check = Task.Run(() => Look(default));
    }

    public static void Start()
    {
        if (!Installed || FeedUrl.Length == 0 || Interlocked.Exchange(ref _started, 1) == 1)
            return;
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(20));
            while (true)
            {
                try { await Check(); }
                catch (Exception ex) { Note("check failed: " + ex.Message); }
                await Task.Delay(TimeSpan.FromHours(6));      // also with one waiting: an app left open for days gets the newest, not the first it saw
            }
        });
    }

    static async Task<string> Look(CancellationToken cancel)
    {
        var feed = FeedUrl;
        if (feed.Length == 0)
            return "No update address is set for this copy.";
        if (Offline.On)
            return Offline.Sorry("Looking for updates");
        using var http = Client(TimeSpan.FromSeconds(30));
        using var first = await http.GetAsync(feed, cancel);
        PasswordRefused = first.StatusCode == System.Net.HttpStatusCode.Unauthorized;
        if (PasswordRefused)
            return Password.Length == 0
                ? "Updates need the download password. Type it here and check again."
                : "The download password was not accepted. Type it again.";
        first.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await first.Content.ReadAsStringAsync(cancel));
        var root = doc.RootElement;
        string S(string k) => root.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        var version = S("version");
        var sha = S("sha256").ToLowerInvariant();
        var size = root.TryGetProperty("size", out var n) && n.TryGetInt64(out var bytes) ? bytes : 0;
        if (!Version.TryParse(version, out var latest) || !Version.TryParse(CurrentVersion, out var mine))
            return "The update address did not return a version.";
        if (latest <= mine)
            return "You have the newest version (" + CurrentVersion + ").";
        if (Version.TryParse(ReadyVersion, out var waiting) && latest <= waiting)
            return "Version " + ReadyVersion + " is downloaded and ready.";
        if (!SignatureOk(version, sha, size, S("signature")))
        {
            Note("refused " + version + ": signature did not match");
            return "Version " + version + " was offered, but it is not signed with our release key, so it was not downloaded.";
        }

        Directory.CreateDirectory(Folder);
        foreach (var stale in Directory.GetFiles(Folder))
        {
            if (stale == _readySetup)
                continue;       // stays until the newer one is complete
            try { File.Delete(stale); } catch (Exception) { }
        }
        var target = Path.Combine(Folder, "NoFilterGPT-Code-Setup-" + latest.ToString(3) + ".exe");
        var part = target + ".part";
        var url = new Uri(new Uri(feed), S("url"));
        using var big = Client(TimeSpan.FromMinutes(30));
        using (var res = await big.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel))
        {
            res.EnsureSuccessStatusCode();
            await using var file = File.Create(part);
            await using var body = await res.Content.ReadAsStreamAsync(cancel);
            var buffer = new byte[131072];
            long have = 0;
            int read, told = -1;
            while ((read = await body.ReadAsync(buffer, cancel)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, read), cancel);
                have += read;
                if (size > 0 && (int)(have * 100 / size) is var percent && percent != told && percent <= 100)
                    Doing?.Invoke("Downloading version " + latest.ToString(3) + "\u2026 " + (told = percent) + "%");
            }
        }
        string actual;
        await using (var check = File.OpenRead(part))
            actual = Convert.ToHexString(await SHA256.HashDataAsync(check, cancel)).ToLowerInvariant();
        if (new FileInfo(part).Length != size || actual != sha)
        {
            File.Delete(part);
            Note("refused " + version + ": the downloaded file did not match the feed");
            return "The download of version " + version + " was damaged. It will be tried again later.";
        }
        File.Move(part, target, overwrite: true);
        var before = _readySetup;
        _readySetup = target;
        if (before != null)
            try { File.Delete(before); } catch (Exception) { }
        Notes = S("notes");
        ReadyVersion = latest.ToString(3);
        Note("downloaded " + ReadyVersion);
        Ready?.Invoke();
        return "Version " + ReadyVersion + " is downloaded and ready.";
    }

    static bool SignatureOk(string version, string sha, long size, string signature)
    {
        try
        {
            var pem = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", "update-key.pub"));
            using var key = ECDsa.Create();
            key.ImportFromPem(pem);
            return key.VerifyData(Encoding.UTF8.GetBytes(version + "\n" + sha + "\n" + size), Convert.FromBase64String(signature), HashAlgorithmName.SHA256);
        }
        catch (Exception)
        {
            return false;   // no key shipped, or a broken signature: never install
        }
    }

    // Starts the downloaded installer. It waits for this app to close, swaps the files, and (if asked) starts the app again.
    public static bool Install(bool relaunch)
    {
        if (_readySetup == null || !File.Exists(_readySetup))
            return false;
        try
        {
            var psi = new ProcessStartInfo(_readySetup)
            {
                UseShellExecute = false,
                // Not the app's own folder: the setup has to be able to replace it.
                WorkingDirectory = Path.GetTempPath(),
            };
            psi.ArgumentList.Add("/silent");
            if (relaunch)
                psi.ArgumentList.Add("/relaunch");
            psi.ArgumentList.Add("/waitpid");
            psi.ArgumentList.Add(Environment.ProcessId.ToString());
            psi.ArgumentList.Add("/dir");
            psi.ArgumentList.Add(AppContext.BaseDirectory.TrimEnd('\\'));
            Process.Start(psi);
            _readySetup = null;
            Note("installing " + ReadyVersion);
            return true;
        }
        catch (Exception ex)
        {
            Note("could not start the installer: " + ex.Message);
            return false;
        }
    }

    static void Note(string line)
    {
        try
        {
            Directory.CreateDirectory(ProblemLog.Folder);
            File.AppendAllText(Path.Combine(ProblemLog.Folder, "update.log"), DateTime.Now.ToString("s") + "  " + line + Environment.NewLine);
        }
        catch (Exception) { }
    }
}
