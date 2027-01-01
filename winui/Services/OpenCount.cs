using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace NoFilterGPT.Code.Services;

// Tells our server that the app is open, so we know how many people use it and can run enough servers. This is all of it:
//
//   POST /api/code/alive   { "id": "<random number>", "os": "windows" or "mac", "version": "1.4.28", "coding": true or false }
//
//   id       made at random and new every day (UTC). Not made from the account, the computer or anything else.
//   coding   whether the agent did something in the last five minutes. Never what.
//
// No account, no code, no chats, no file or project names, no model, no errors. Nothing is sent in offline mode, and nothing
// by a copy that was built from the source: only the downloaded app has the address it looks for updates at.
// What we say about it: README "What it connects to", nofiltercode.com and the privacy page. A change here changes those too.
public static class OpenCount
{
    const int Recent = 5 * 60_000;
    static long _worked = -Recent;
    static int _started;

    // The agent did a step, used a tool or wrote something.
    public static void Worked() => Volatile.Write(ref _worked, Environment.TickCount64);
    static bool Coding => Environment.TickCount64 - Volatile.Read(ref _worked) < Recent;

    static bool Allowed => Updater.Installed && Updater.FeedUrl.Length > 0
        && (!Set("NOFILTERGPT_DATA") || Set("NOFILTERGPT_API"));      // tests are not people
    static bool Set(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 };

    public static void Start()
    {
        if (!Allowed || Interlocked.Exchange(ref _started, 1) == 1)
            return;
        _ = Task.Run(async () =>
        {
            await Task.Delay(Random.Shared.Next(60_000, 90_000)).ConfigureAwait(false);
            while (true)
            {
                await Say(DateTime.UtcNow).ConfigureAwait(false);
                await Task.Delay(Random.Shared.Next(280_000, 320_000)).ConfigureAwait(false);       // not all of them at once
            }
        });
    }

    static readonly Lazy<HttpClient> Http = new(() => Offline.Client(TimeSpan.FromSeconds(5), new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }));

    // One try. Whether it arrives makes no difference to the app, so nobody hears about it when it does not.
    public static async Task Say(DateTime now)
    {
        if (Offline.On)
            return;
        try
        {
            var text = JsonSerializer.Serialize(new { id = Today(now), os = OperatingSystem.IsMacOS() ? "mac" : "windows", version = Updater.CurrentVersion, coding = Coding });
            using var body = new StringContent(text, Encoding.UTF8, "application/json");
            using var _ = await Http.Value.PostAsync(Account.Server + "/api/code/alive", body).ConfigureAwait(false);
        }
        catch (Exception) { }
    }

    static string _day = "", _id = "";

    // Kept in a file, so that somebody who opens the app three times in a day is still one person.
    static string Today(DateTime now)
    {
        var day = now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        if (_day == day)
            return _id;
        var file = Path.Combine(UiSettings.DirectoryPath, "open-today.txt");
        try
        {
            if (File.Exists(file) && File.ReadAllText(file).Trim().Split(' ') is [var kept, var known] && kept == day && Guid.TryParseExact(known, "D", out _))
            {
                (_day, _id) = (day, known);
                return _id;
            }
        }
        catch (Exception) { }
        (_day, _id) = (day, Guid.NewGuid().ToString("D"));
        try { File.WriteAllText(file, _day + " " + _id); }
        catch (Exception) { }
        return _id;
    }
}
