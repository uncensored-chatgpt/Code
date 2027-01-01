using System.Net;
using System.Text;
using System.Text.Json;
using NoFilterGPT.Code.Services;

// run-tests.ps1 open_count : what OpenCount really sends, caught by a server of our own on this PC. Nothing reaches the real one.
static class OpenCountTests
{
    public static async Task<int> Run()
    {
        var failed = 0;
        void Check(string what, bool ok, string more = "") { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}{(ok ? "" : "  " + more)}"); if (!ok) failed++; }

        var port = Random.Shared.Next(20000, 40000);
        using var web = new HttpListener();
        web.Prefixes.Add($"http://127.0.0.1:{port}/");
        web.Start();
        var got = new List<(string Line, string Headers, string Body)>();
        var status = 204;
        var agent = "";
        var slow = TimeSpan.Zero;
        _ = Task.Run(async () =>
        {
            while (true)
            {
                var c = await web.GetContextAsync();
                var body = await new StreamReader(c.Request.InputStream, Encoding.UTF8).ReadToEndAsync();
                if (c.Request.RawUrl == "/api/code/me") agent = c.Request.UserAgent ?? "";
                lock (got) got.Add((c.Request.HttpMethod + " " + c.Request.RawUrl, string.Join(", ", c.Request.Headers.AllKeys.Order()), body));
                _ = Task.Run(async () =>
                {
                    await Task.Delay(slow);
                    try
                    {
                        c.Response.StatusCode = status;
                        c.Response.Headers["Set-Cookie"] = "follow=me";
                        if (status == 302) c.Response.Headers["Location"] = $"http://127.0.0.1:{port}/elsewhere";
                        c.Response.Close();
                    }
                    catch (Exception) { }
                });
            }
        });
        Environment.SetEnvironmentVariable("NOFILTERGPT_API", $"http://127.0.0.1:{port}");
        var data = Environment.GetEnvironmentVariable("NOFILTERGPT_DATA")!;
        Directory.CreateDirectory(data);
        var settings = new UiSettings();
        Offline.Start(settings);

        var noon = new DateTime(2031, 5, 9, 12, 0, 0, DateTimeKind.Utc);
        async Task<JsonElement> Sent(DateTime at)
        {
            await OpenCount.Say(at);
            lock (got) return JsonDocument.Parse(got[^1].Body).RootElement;
        }
        string Id(JsonElement e) => e.GetProperty("id").GetString()!;

        var one = await Sent(noon);
        Check("goes to the one address", got[0].Line == "POST /api/code/alive", got[0].Line);
        Check("four things and no more", string.Join(",", one.EnumerateObject().Select(p => p.Name).Order()) == "coding,id,os,version", got[0].Body);
        Check("the server's own rules take it", one.GetProperty("os").GetString() == "windows" && Version.TryParse(one.GetProperty("version").GetString(), out _)
            && System.Text.RegularExpressions.Regex.IsMatch(Id(one), "^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$"), got[0].Body);
        Check("nothing extra in the headers", got[0].Headers == "Content-Length, Content-Type, Host", got[0].Headers);
        Check("not coding when nothing was done", one.GetProperty("coding").ValueKind == JsonValueKind.False);
        OpenCount.Worked();
        var two = await Sent(noon.AddMinutes(5));
        Check("coding after a step of the agent", two.GetProperty("coding").ValueKind == JsonValueKind.True);
        Check("the same number all day", Id(one) == Id(two) && Id(await Sent(noon.AddHours(11.9))) == Id(one));
        Check("no cookie comes back", got.All(g => !g.Headers.Contains("Cookie")), got[^1].Headers);
        var kept = File.ReadAllText(Path.Combine(data, "open-today.txt"));
        Check("kept for a restart on the same day", kept == "2031-05-09 " + Id(one), kept);
        var next = Id(await Sent(noon.AddDays(1)));
        Check("a new number the next day, the old one is gone", next != Id(one) && !File.ReadAllText(Path.Combine(data, "open-today.txt")).Contains(Id(one)));
        File.WriteAllText(Path.Combine(data, "open-today.txt"), "2031-06-05 someone@example.com");
        Check("a file somebody changed is not sent on", Guid.TryParse(Id(await Sent(new DateTime(2031, 6, 5, 1, 0, 0, DateTimeKind.Utc))), out _));

        var before = got.Count;
        status = 302;
        await OpenCount.Say(noon.AddDays(5));
        Check("does not follow the server somewhere else", got.Count == before + 1 && got.All(g => !g.Line.Contains("elsewhere")));
        status = 500;
        await OpenCount.Say(noon.AddDays(5));
        Check("an error is not tried again and not shown", got.Count == before + 2);
        (status, slow) = (204, TimeSpan.FromSeconds(9));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await OpenCount.Say(noon.AddDays(5));
        Check("gives up after five seconds", clock.Elapsed.TotalSeconds is > 4 and < 7, clock.Elapsed.TotalSeconds.ToString("0.0") + " s");
        slow = TimeSpan.Zero;
        before = got.Count;
        Offline.Switch(true);
        await OpenCount.Say(noon.AddDays(5));
        Check("offline mode sends nothing", got.Count == before);
        Offline.Switch(false);
        await OpenCount.Say(noon.AddDays(5));
        Check("and again after it", got.Count == before + 1);
        // Signed in, the app says its version when it asks for the account. The signal above still says nothing about the account.
        var saved = typeof(Account).GetField("_saved", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var someone = Activator.CreateInstance(Nullable.GetUnderlyingType(saved.FieldType) ?? saved.FieldType, true)!;
        before = got.Count;
        await Account.Refresh();
        Check("signed out: the account is not asked for", got.Count == before);
        someone.GetType().GetProperty("Key")!.SetValue(someone, "nfc_" + new string('0', 64));
        saved.SetValue(null, someone);
        await Account.Refresh();
        Check("signed in: says its version, the way the server reads it", System.Text.RegularExpressions.Regex.IsMatch(agent, @"^NoFilterGPT-Code/\d{1,3}(\.\d{1,4}){1,3} \((windows|mac)\)$"), agent);
        await OpenCount.Say(noon.AddDays(5));
        Check("the signal still has no account in it", got[^1].Headers == "Content-Length, Content-Type, Host" && !got[^1].Body.Contains("nfc_"), got[^1].Headers);
        OpenCount.Start();
        Check("a build from the source never starts it", !Updater.Installed);
        web.Stop();
        await OpenCount.Say(noon.AddDays(6));
        Check("no server: nothing happens", true);
        return failed;
    }
}
