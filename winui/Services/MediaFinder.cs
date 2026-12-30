using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NoFilterGPT.Code.Services;

// Finds free videos and pictures on sites that let programs in: Mixkit, Wikimedia Commons and Openverse. No keys, no sign-up.
public static class MediaFinder
{
    sealed record Hit(string Source, string Title, string Download, string Page, string Size, string License);

    static readonly HttpClient Http = Make();

    static HttpClient Make()
    {
        var http = Offline.Client(TimeSpan.FromSeconds(20));
        http.DefaultRequestHeaders.UserAgent.ParseAdd("NoFilterGPT-Code/1.2 (desktop app)");
        return http;
    }

    static string Str(JsonElement e, params string[] path)
    {
        foreach (var p in path)
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out e))
                return "";
        return e.ValueKind == JsonValueKind.String ? e.GetString() ?? "" : e.ValueKind == JsonValueKind.Number ? e.ToString() : "";
    }

    static string Plain(string html) => Regex.Replace(System.Net.WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " ")), @"\s+", " ").Trim();

    static async Task<JsonDocument> Get(string url, CancellationToken cancel)
    {
        using var res = await Http.GetAsync(url, cancel).ConfigureAwait(false);
        res.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await res.Content.ReadAsStringAsync(cancel).ConfigureAwait(false));
    }

    // Mixkit has a page per subject, and every page describes its videos in a form made for programs (schema.org).
    static async Task<List<Hit>> Mixkit(string query, int count, CancellationToken cancel)
    {
        var words = Regex.Matches(query.ToLowerInvariant(), "[a-z0-9]+").Select(m => m.Value).Where(w => w.Length > 2).Distinct().Take(4).ToList();
        var pages = new List<string> { string.Join("-", words) };
        if (words.Count > 1)
            pages.AddRange(words);
        var found = new Dictionary<string, (Hit Hit, int Score)>();
        foreach (var page in pages.Where(p => p.Length > 0).Distinct())
        {
            using var res = await Http.GetAsync("https://mixkit.co/free-stock-video/" + page + "/", cancel).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
                continue;
            var html = await res.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
            foreach (Match block in Regex.Matches(html, @"<script[^>]*application/ld\+json[^>]*>(.*?)</script>", RegexOptions.Singleline))
            {
                JsonDocument doc;
                try { doc = JsonDocument.Parse(block.Groups[1].Value); }
                catch (JsonException) { continue; }
                using (doc)
                    foreach (var v in Videos(doc.RootElement))
                    {
                        var url = Str(v, "contentUrl");
                        var about = (Str(v, "name") + " " + Str(v, "description")).ToLowerInvariant();
                        if (url.Length > 0)
                            found.TryAdd(url, (new("Mixkit", Str(v, "name").Trim(), url, Str(v, "@id").Split('#')[0], Regex.Match(url, @"-(\d+)\.mp4").Groups[1].Value + "p", "Mixkit licence, free to use"),
                                words.Count(w => about.Contains(w.TrimEnd('s'), StringComparison.Ordinal))));
                    }
            }
        }
        return found.Values.OrderByDescending(f => f.Score).Select(f => f.Hit).Take(count).ToList();

        static IEnumerable<JsonElement> Videos(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.Array)
                foreach (var v in e.EnumerateArray().SelectMany(Videos))
                    yield return v;
            else if (e.ValueKind == JsonValueKind.Object)
            {
                if (Str(e, "@type") == "VideoObject")
                    yield return e;
                else
                    foreach (var v in e.EnumerateObject().SelectMany(p => Videos(p.Value)))
                        yield return v;
            }
        }
    }

    public static async Task<string> Find(string query, bool video, int count, CancellationToken cancel)
    {
        query = query.Trim();
        if (query.Length == 0)
            return "error: query is required";
        count = Math.Clamp(count <= 0 ? 8 : count, 1, 20);
        var q = Uri.EscapeDataString(query);
        var problems = new List<string>();
        var asks = new List<Task<List<Hit>>>();
        void Ask(string name, Func<Task<List<Hit>>> ask) => asks.Add(Task.Run(async () =>
        {
            try { return await ask().ConfigureAwait(false); }
            catch (Exception ex) when (!cancel.IsCancellationRequested)
            {
                lock (problems) problems.Add(name + ": " + ex.Message);
                return [];
            }
        }, cancel));

        if (video)
            Ask("Mixkit", () => Mixkit(query, count, cancel));
        Ask("Wikimedia Commons", async () =>
        {
            using var doc = await Get("https://commons.wikimedia.org/w/api.php?action=query&format=json&generator=search&gsrnamespace=6&gsrlimit=" + count + "&gsrsearch="
                + Uri.EscapeDataString("filetype:" + (video ? "video" : "bitmap") + " " + query) + "&prop=imageinfo&iiprop=url%7Csize%7Cmime%7Cextmetadata", cancel).ConfigureAwait(false);
            if (!doc.RootElement.TryGetProperty("query", out var found) || !found.TryGetProperty("pages", out var pages))
                return [];
            return pages.EnumerateObject().Select(p => p.Value).OrderBy(p => int.TryParse(Str(p, "index"), out var n) ? n : 99).Where(p => p.TryGetProperty("imageinfo", out var i) && i.GetArrayLength() > 0).Select(p =>
            {
                var i = p.GetProperty("imageinfo")[0];
                var by = Plain(Str(i, "extmetadata", "Artist", "value"));
                var license = Str(i, "extmetadata", "LicenseShortName", "value");
                var length = double.TryParse(Str(i, "duration"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) && s > 0 ? ", " + Math.Round(s) + " s" : "";
                return new Hit("Wikimedia Commons", Regex.Replace(Str(p, "title"), @"^File:|\.\w+$", ""), Str(i, "url"), Str(i, "descriptionurl"), Str(i, "width") + "x" + Str(i, "height") + length,
                    license + (by.Length > 0 && !license.StartsWith("CC0", StringComparison.Ordinal) && !license.Contains("Public domain", StringComparison.OrdinalIgnoreCase) ? ", credit: " + (by.Length > 60 ? by[..60] : by) : ""));
            }).ToList();
        });
        if (!video)
            Ask("Openverse", async () =>
            {
                using var doc = await Get("https://api.openverse.org/v1/images/?license_type=commercial,modification&page_size=" + count + "&q=" + q, cancel).ConfigureAwait(false);
                return doc.RootElement.GetProperty("results").EnumerateArray().Select(v => new Hit("Openverse", Str(v, "title"), Str(v, "url"), Str(v, "foreign_landing_url"), Str(v, "width") + "x" + Str(v, "height"),
                    "CC " + Str(v, "license").ToUpperInvariant() + (Str(v, "license") is "cc0" or "pdm" ? "" : ", credit: " + Str(v, "creator")))).ToList();
            });

        var all = await Task.WhenAll(asks).ConfigureAwait(false);
        // The stock sites first: their footage is made for this. Wikimedia only fills up what is missing for videos, its
        // matches are often far off. For pictures, one from each source in turn.
        var picked = new List<Hit>();
        if (video)
        {
            var good = all.Where(l => l.Count > 0 && l[0].Source != "Wikimedia Commons").ToArray();
            if (good.Sum(l => l.Count) >= Math.Min(3, count))
                all = good;
        }
        for (var i = 0; picked.Count < count && all.Any(l => l.Count > i); i++)
            picked.AddRange(all.Where(l => l.Count > i).Select(l => l[i]).Where(h => h.Download.Length > 0));
        var sb = new StringBuilder();
        if (picked.Count > 0)
        {
            sb.Append(picked.Count > count ? count : picked.Count).Append(video ? " free videos" : " free pictures").Append(" for \"").Append(query).AppendLine("\". Download one with web_fetch and save_as. Where a credit is named, show it on the page.");
            var n = 0;
            foreach (var h in picked.Take(count))
                sb.Append(++n).Append(". ").Append(h.Title.Length > 90 ? h.Title[..90] : h.Title).Append(" [").Append(h.Size).Append("; ").Append(h.Source).Append("; ").Append(h.License).AppendLine("]")
                    .Append("   ").AppendLine(h.Download);
        }
        else
            sb.Append("Nothing found for \"").Append(query).AppendLine("\". Use one or two plain words, for example \"smartphone\" or \"typing\".");
        if (problems.Count > 0)
            sb.AppendLine("Not available right now: " + string.Join("; ", problems) + ".");
        return sb.ToString().TrimEnd();
    }
}
