using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Text.Json;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace NoFilterGPT.Code.Services;

// NoFilterGPT's own small tools (upscale, watermark removal, face swap, face search) and services that users
// submitted. Everything goes through our server with the account's key: it checks the pictures, keeps the daily count
// and takes what a service costs from the balance. A user's service is never called from this PC.
public static class MiniTools
{
    public sealed record Tool(string Id, int Used, int Limit, bool NoLimit, int? Credits, bool Free, bool Available, string Needs);
    // What this account used today of the things the website counts: making, editing and reading pictures.
    public sealed record Share(string Id, int Used, int Limit, bool NoLimit, int Credits);
    // What the user has to confirm before a tool runs, or "".
    public static string Sure(string id) => id switch
    {
        "unmark" => "This picture is mine, or I have the owner's permission to remove this mark.",
        "face_swap" => "Everyone in these pictures is 18 or older and agreed to this.",
        "face_search" => "This is my own face. I'm only searching for myself.",
        _ => "",
    };
    public sealed record Service(string Id, string Name, string About, string Input, int PriceCents, string Host, int UsedToday,
        int SpentToday, bool Mine, string Status, int Runs, int Taken, string Url, string From, string Author = "", string Example = "", bool HasThumb = false)
    {
        // service: runs at its maker and is paid for each use. simple and page: bought once, runs on this PC.
        public string Kind { get; init; } = "service";
        public bool Shared => Kind != "service";
        public bool UsesAi { get; init; }
        public int Version { get; init; } = 1;
        public int Uses { get; init; }          // by how many it was bought, or how often it was used
        public bool Has { get; init; }          // this account got it
        public bool Gone { get; init; }         // not sold any more
        public int Reports { get; init; }
        public string Replaces { get; init; } = "";
        public string Note { get; init; } = "";
        public bool TakesText => Input is "text" or "both";
        public bool TakesPicture => Input is "picture" or "both";
    }
    public sealed record Overview(bool Pro, bool Owner, int? Balance, List<Tool> Tools, List<Service> Services, List<Service> Mine, List<Service> Waiting, Dictionary<string, List<Pack>> Packs, bool CanSubmit, List<Share> Limits,
        int Gift = 0, int Share = 0)       // Share: percent of the price that goes to the maker by itself. 0: that is arranged with each maker. Gift: what is left of the starting credit, in cents. For tokens only, so it is never counted for a tool's price.
    {
        public int? Together => Balance + Gift;
    }
    // What is on sale: for "balance" Count is cents, else how many uses.
    public sealed record Pack(int Count, int Cents);
    public sealed record Picture(string Mime, byte[] Bytes)
    {
        public string Url => "data:" + Mime + ";base64," + Convert.ToBase64String(Bytes);
        public string Ext => Mime switch { "image/jpeg" => ".jpg", "image/webp" => ".webp", _ => ".png" };
    }
    public sealed record Match(int Score, string Url, string Host, byte[]? Thumb);
    public sealed record Result(string Text = "", Picture? Picture = null, List<Match>? Matches = null, int Charged = 0)
    {
        // Something to say below the result, for example who answered.
        public string Note { get; init; } = "";
    }

    // The message is for the person. More: "pro" = a subscription helps, "credits" = buying helps, "balance" = topping up helps.
    public sealed class Refused(string message, string more = "") : Exception(message)
    {
        public string More { get; } = more;
    }

    static readonly HttpClient Http = Offline.Client(TimeSpan.FromMinutes(5));
    const string Broken = "Something went wrong. Please try again.";
    const int MaxBytes = 9_500_000;

    public static string Money(int cents) => "$" + (cents / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    static async Task<(HttpStatusCode Status, JsonElement Body)> Ask(HttpMethod method, string path, HttpContent? content, CancellationToken cancel)
    {
        var key = Account.Key;
        if (key.Length == 0)
            throw new Refused("Please sign in first.");
        using var req = new HttpRequestMessage(method, Account.Server + path) { Content = content };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        try
        {
            using var res = await Http.SendAsync(req, cancel).ConfigureAwait(false);
            var text = await res.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
            JsonElement body = default;
            try
            {
                using var doc = JsonDocument.Parse(text);
                body = doc.RootElement.Clone();
            }
            catch (JsonException) { }
            return (res.StatusCode, body);
        }
        catch (OfflineException ex) { throw new Refused(ex.Message); }
        catch (Exception ex) when (ex is HttpRequestException or IOException) { throw new Refused(Backup.InUse ? Backup.OnlyCoding : "NoFilterGPT could not be reached. Please check your internet connection."); }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new Refused("This took too long. Please try again."); }
    }

    static StringContent Json(object body) => new(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

    // The website's answers name their reason in different places: error.message, message, or error itself.
    static Refused Why(HttpStatusCode status, JsonElement body)
    {
        string message = Str(body, "message"), code = Str(body, "code");
        if (Obj(body, "error") is { } inner)
        {
            message = Str(inner, "message");
            code = Str(inner, "code");
        }
        else if (Str(body, "error") is { Length: > 0 } error)
        {
            if (message.Length == 0 && error.Contains(' '))
                message = error;
            if (code.Length == 0)
                code = error;
        }
        if (status == HttpStatusCode.NotFound && message.Length == 0)
            message = "Mini-tools are not available yet.";
        // The website recommends another site in this place. Here a button says how to get more.
        var cut = message.IndexOf("—or alternatively", StringComparison.Ordinal);
        if (cut > 0)
            message = message[..cut].TrimEnd('.', ' ') + ".";
        var more = code.ToUpperInvariant() switch
        {
            "SUBSCRIPTION_REQUIRED" => "pro",
            "RATE_LIMIT" or "DAILY_LIMIT_REACHED" => Account.Pro ? "credits" : "pro",
            "CREDITS_REQUIRED" => "credits",
            "NO_BALANCE" => "balance",
            _ => "",
        };
        return new Refused(message.Length > 0 ? message : Broken, more);
    }

    static JsonElement Ok((HttpStatusCode Status, JsonElement Body) answer) =>
        (int)answer.Status is >= 200 and < 300 && answer.Body.ValueKind == JsonValueKind.Object ? answer.Body : throw Why(answer.Status, answer.Body);

    public static async Task<Overview> Load(CancellationToken cancel = default)
    {
        var key = Account.Key;
        var answer = await Ask(HttpMethod.Get, "/api/code/tools", null, cancel).ConfigureAwait(false);
        if (answer.Status == HttpStatusCode.Unauthorized)
            Account.Forget(key);
        var r = Ok(answer);
        return new Overview(Bool(r, "pro"), Bool(r, "owner"), Opt(r, "balance_cents"),
            Arr(r, "tools").Select(t => new Tool(Str(t, "id"), Int(t, "used"), Int(t, "limit"), Bool(t, "no_limit"), Opt(t, "credits"), Bool(t, "free"), Bool(t, "available"), Str(t, "needs"))).ToList(),
            Arr(r, "services").Select(ReadService).ToList(), Arr(r, "mine").Select(ReadService).ToList(), Arr(r, "waiting").Select(ReadService).ToList(),
            Obj(r, "packs") is { } packs ? packs.EnumerateObject().ToDictionary(p => p.Name, p => Arr(packs, p.Name).Select(x => new Pack(Int(x, "qty"), Int(x, "price"))).ToList()) : [],
            Bool(r, "can_submit"), Arr(r, "limits").Select(l => new Share(Str(l, "id"), Int(l, "used"), Int(l, "limit"), Bool(l, "no_limit"), Int(l, "credits"))).ToList(), Int(r, "gift_cents"), Int(r, "share_percent"));
    }

    static Service ReadService(JsonElement s) => new(Str(s, "id"), Str(s, "name"), Str(s, "about"), Str(s, "input"), Int(s, "price_cents"), Str(s, "host"),
        Int(s, "used_today"), Int(s, "spent_today_cents"), Bool(s, "mine"), Str(s, "status"), Int(s, "runs"), Int(s, "taken_cents"), Str(s, "url"), Str(s, "from"), Str(s, "author"), Str(s, "example"), Bool(s, "has_thumb"))
    {
        Kind = Str(s, "kind") is "simple" or "page" ? Str(s, "kind") : "service", UsesAi = Bool(s, "uses_ai"), Version = Int(s, "version"), Uses = Int(s, "uses"), Has = Bool(s, "has"), Gone = Bool(s, "gone"),
        Reports = Int(s, "reports"), Replaces = Str(s, "replaces"), Note = Str(s, "note"),
    };

    // ------------------------------------------------------------------ our own tools

    // Counts as one of the account's daily picture readings, like on the website.
    public static async Task<string> ReadPicture(Picture picture, string question, CancellationToken cancel)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(picture.Bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(picture.Mime);
        form.Add(file, "file", "picture" + picture.Ext);
        form.Add(new StringContent(question), "prompt");
        var r = Ok(await Ask(HttpMethod.Post, "/api/media/upload", form, cancel).ConfigureAwait(false));
        return Str(r, "caption").Trim() is { Length: > 0 } said ? said : throw new Refused(Str(r, "message") is { Length: > 0 } why ? why : Broken);
    }

    public static Task<Result> Upscale(Picture picture, int scale, int detail, CancellationToken cancel) =>
        PictureJob(new { tool = "upscale", image = picture.Url, scale, creativity = detail }, cancel);

    public static Task<Result> Unmark(Picture picture, string what, string where, CancellationToken cancel) =>
        PictureJob(new { tool = "unmark", image = picture.Url, owner = true, what, where }, cancel);

    // Takes hidden AI watermarks and AI tags off a picture. Always the light way ("regen"): the pixels change very slightly and it
    // looks the same. No other way is offered. The server answers once it is done, not with a job to follow.
    public static async Task<Result> AiMark(Picture picture, CancellationToken cancel)
    {
        var r = Ok(await Ask(HttpMethod.Post, "/api/media/tool", Json(new { tool = "aimark", image = picture.Url, method = "regen" }), cancel).ConfigureAwait(false));
        if (Str(r, "status").Equals("succeeded", StringComparison.OrdinalIgnoreCase) && ReadPicture(Str(r, "image")) is { } made)
            return new Result(Picture: made);
        throw Why(HttpStatusCode.OK, r);
    }

    static async Task<Result> PictureJob(object body, CancellationToken cancel)
    {
        var job = Str(Ok(await Ask(HttpMethod.Post, "/api/media/tool", Json(body), cancel).ConfigureAwait(false)), "job_id");
        return await Follow("/api/media/tool-status?id=" + Uri.EscapeDataString(job), "image", TimeSpan.FromMinutes(10), cancel).ConfigureAwait(false);
    }

    public static async Task<Result> FaceSwap(Picture face, Picture into, CancellationToken cancel)
    {
        using var form = new MultipartFormDataContent();
        foreach (var (name, picture) in new[] { ("source_image", face), ("target_image", into) })
        {
            var part = new ByteArrayContent(picture.Bytes);
            part.Headers.ContentType = new MediaTypeHeaderValue(picture.Mime);
            form.Add(part, name, name + picture.Ext);
        }
        var job = Str(Ok(await Ask(HttpMethod.Post, "/api/media/face-swap", form, cancel).ConfigureAwait(false)), "job_id");
        return await Follow("/api/media/face-swap?job_id=" + Uri.EscapeDataString(job), "result_image", TimeSpan.FromMinutes(4), cancel).ConfigureAwait(false);
    }

    // Looks every three seconds until the picture is there. A look that fails is not the end: the work goes on without us.
    static async Task<Result> Follow(string path, string field, TimeSpan limit, CancellationToken cancel)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed < limit)
        {
            await Task.Delay(3000, cancel).ConfigureAwait(false);
            (HttpStatusCode Status, JsonElement Body) answer;
            try { answer = await Ask(HttpMethod.Get, path, null, cancel).ConfigureAwait(false); }
            catch (Refused) { continue; }
            var state = Str(answer.Body, "status").ToLowerInvariant();
            if (state is "succeeded" or "completed")
                return new Result(Picture: ReadPicture(Str(answer.Body, field)) ?? throw new Refused(Broken));
            if (state is "failed" or "blocked" or "fail" or "error" or "cancelled" || (int)answer.Status is 401 or 403 or 404)
                throw Why(HttpStatusCode.OK, answer.Body);
        }
        throw new Refused("This took too long. Please try again.");
    }

    public static async Task<Result> FaceSearch(Picture face, bool adultSites, CancellationToken cancel)
    {
        var r = Ok(await Ask(HttpMethod.Post, "/api/media/face-search", Json(new { image = face.Url, owner = true, @explicit = adultSites }), cancel).ConfigureAwait(false));
        return new Result(Matches: Arr(r, "matches").Where(m => Str(m, "url").StartsWith("http", StringComparison.OrdinalIgnoreCase))
            .Select(m => new Match(Int(m, "score"), Str(m, "url"), Str(m, "host"), ReadPicture(Str(m, "thumb"))?.Bytes)).ToList());
    }

    // ------------------------------------------------------------------ services from users

    public static async Task<Result> Run(Service service, string text, Picture? picture, CancellationToken cancel)
    {
        var r = Ok(await Ask(HttpMethod.Post, "/api/code/tools/services/" + service.Id + "/run",
            Json(new { text, image = picture?.Url, price_cents = service.PriceCents }), cancel).ConfigureAwait(false));
        return new Result(Str(r, "text"), ReadPicture(Str(r, "image")), Charged: Int(r, "charged_cents"));
    }

    // The address of the payment page. Paying happens there, in the browser.
    public static async Task<string> Checkout(string feature, int pack, CancellationToken cancel = default)
    {
        var url = Str(Ok(await Ask(HttpMethod.Post, "/api/code/tools/checkout", Json(new { feature, pack }), cancel).ConfigureAwait(false)), "url");
        return Uri.TryCreate(url, UriKind.Absolute, out var at) && at.Scheme == "https" ? at.AbsoluteUri : throw new Refused(Broken);
    }

    // What somebody offers to others. Files: the zip of a tool that runs on the buyer's PC. Replaces: the one it is a new version of.
    public sealed record Offer(string Name, string About, string Input, int Cents, string Author, string Example, string Thumb, string Kind = "service", string Url = "", string Files = "", bool UsesAi = false, string Replaces = "");

    // Secret: signs our calls to a web service. The server shows it this once.
    public static async Task<(string Id, string Secret)> Submit(Offer o, CancellationToken cancel = default)
    {
        var r = Ok(await Ask(HttpMethod.Post, "/api/code/tools/services", Json(new
        {
            name = o.Name, about = o.About, url = o.Url, input = o.Input, price_cents = o.Cents, author = o.Author, example = o.Example, thumb = o.Thumb, kind = o.Kind, files = o.Files, uses_ai = o.UsesAi, replaces = o.Replaces,
        }), cancel).ConfigureAwait(false));
        return (Str(r, "id"), Str(r, "secret"));
    }

    // Buys a tool that runs on this PC. Paid once; asking again for one that is there already costs nothing.
    public static async Task<int> Get(Service s, CancellationToken cancel = default) =>
        Int(Ok(await Ask(HttpMethod.Post, "/api/code/tools/services/" + s.Id + "/get", Json(new { price_cents = s.PriceCents }), cancel).ConfigureAwait(false)), "charged_cents");

    public static async Task<byte[]> Files(string id, CancellationToken cancel = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, Account.Server + "/api/code/tools/services/" + Uri.EscapeDataString(id) + "/files");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Account.Key);
        try
        {
            using var res = await Http.SendAsync(req, cancel).ConfigureAwait(false);
            var bytes = await res.Content.ReadAsByteArrayAsync(cancel).ConfigureAwait(false);
            if (res.IsSuccessStatusCode && res.Content.Headers.ContentType?.MediaType == "application/zip")
                return bytes;
            JsonElement body = default;
            try
            {
                using var doc = JsonDocument.Parse(bytes);
                body = doc.RootElement.Clone();
            }
            catch (JsonException) { }
            throw Why(res.StatusCode, body);
        }
        catch (OfflineException ex) { throw new Refused(ex.Message); }
        catch (Exception ex) when (ex is HttpRequestException or IOException) { throw new Refused(Backup.InUse ? Backup.OnlyCoding : "NoFilterGPT could not be reached. Please check your internet connection."); }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new Refused("This took too long. Please try again."); }
    }

    public static async Task Report(Service s, string why) =>
        Ok(await Ask(HttpMethod.Post, "/api/code/tools/services/" + s.Id + "/report", Json(new { why }), default).ConfigureAwait(false));
    public static async Task<List<string>> Reports(Service s) =>
        Arr(Ok(await Ask(HttpMethod.Get, "/api/code/tools/services/" + s.Id + "/reports", null, default).ConfigureAwait(false)), "reports").Select(r => Str(r, "why")).ToList();

    // ------------------------------------------------------------------ what a maker earns

    public sealed record MadeTool(Service Service, int People, int Earned, int Paid);
    public sealed record Sale(string Name, bool Bought, int Cents, int Yours, string At);
    public sealed record Earnings(int Share, int HoldDays, int Earned, int Sales, int Ready, int Held, DateOnly Today, List<MadeTool> Tools, Dictionary<DateOnly, int> Days, List<Sale> Recent);

    public static async Task<Earnings> Maker(CancellationToken cancel = default)
    {
        var r = Ok(await Ask(HttpMethod.Get, "/api/code/tools/maker", null, cancel).ConfigureAwait(false));
        static DateOnly Day(string s) => DateOnly.TryParseExact(s, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d : DateOnly.FromDateTime(DateTime.UtcNow);
        return new(Int(r, "share"), Int(r, "hold_days"), Int(r, "earned_cents"), Int(r, "sales"), Int(r, "ready_cents"), Int(r, "held_cents"), Day(Str(r, "today")),
            Arr(r, "tools").Select(t => new MadeTool(ReadService(t) with { Mine = true }, Int(t, "people"), Int(t, "earned_cents"), Int(t, "paid_cents"))).ToList(),
            Arr(r, "days").GroupBy(d => Day(Str(d, "day"))).ToDictionary(g => g.Key, g => g.Sum(d => Int(d, "cents"))),
            Arr(r, "recent").Select(x => new Sale(Str(x, "name"), Str(x, "kind") == "get", Int(x, "cents"), Int(x, "maker_cents"), Str(x, "at"))).ToList());
    }

    // Moves what is ready to the balance. Gives back how much.
    public static async Task<int> Claim() => Int(Ok(await Ask(HttpMethod.Post, "/api/code/tools/maker/claim", Json(new { }), default).ConfigureAwait(false)), "moved_cents");

    // The picture on a service's card, or null.
    public static async Task<Picture?> Thumb(string id)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, Account.Server + "/api/code/tools/services/" + Uri.EscapeDataString(id) + "/thumb");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Account.Key);
        try
        {
            using var res = await Http.SendAsync(req).ConfigureAwait(false);
            var kind = res.Content.Headers.ContentType?.MediaType ?? "";
            return res.IsSuccessStatusCode && kind is ("image/png" or "image/jpeg" or "image/webp") ? new Picture(kind, await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false)) : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException) { return null; }
    }

    // approve, decline, off, or fine (reported, but it can stay)
    public static async Task Decide(Service service, string what, string why = "", CancellationToken cancel = default) =>
        Ok(await Ask(HttpMethod.Post, "/api/code/tools/services/" + service.Id + "/" + what, Json(new { why }), cancel).ConfigureAwait(false));

    // ------------------------------------------------------------------ pictures

    public static Picture? ReadPicture(string url)
    {
        var comma = url.IndexOf(";base64,", StringComparison.Ordinal);
        if (!url.StartsWith("data:image/", StringComparison.Ordinal) || comma < 0)
            return null;
        try { return new Picture(url[5..comma], Convert.FromBase64String(url[(comma + 8)..])); }
        catch (FormatException) { return null; }
    }

    // Reads a picture for sending. As it is when it is small enough and a kind the server takes; else, or with `redraw`,
    // drawn again, which also leaves out what a photo says about where and with what it was taken.
    public static async Task<Picture> ReadFile(string path, int maxSide, bool redraw)
    {
        if (Protected.Anywhere(path))
            throw new Refused(Path.GetFileName(path) + " is protected in its project, so tools may not read or send it.");
        var bytes = await File.ReadAllBytesAsync(path);
        using var input = new InMemoryRandomAccessStream();
        await input.WriteAsync(bytes.AsBuffer());
        input.Seek(0);
        BitmapDecoder decoder;
        try { decoder = await BitmapDecoder.CreateAsync(input); }
        catch (Exception) { throw new Refused("This file is not a picture that can be used."); }
        var kind = decoder.DecoderInformation.CodecId;
        var mime = kind == BitmapDecoder.PngDecoderId ? "image/png" : kind == BitmapDecoder.JpegDecoderId ? "image/jpeg" : kind == BitmapDecoder.WebpDecoderId ? "image/webp" : "";
        var longest = Math.Max(decoder.PixelWidth, decoder.PixelHeight);
        if (!redraw && mime.Length > 0 && bytes.Length <= MaxBytes && longest <= maxSide)
            return new Picture(mime, bytes);
        var scale = longest > maxSide ? (double)maxSide / longest : 1.0;
        var transform = new BitmapTransform
        {
            ScaledWidth = (uint)Math.Max(1, Math.Round(decoder.PixelWidth * scale)),
            ScaledHeight = (uint)Math.Max(1, Math.Round(decoder.PixelHeight * scale)),
            InterpolationMode = BitmapInterpolationMode.Fant,
        };
        if (mime == "image/png")        // keeps see-through parts
        {
            using var clear = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
                ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
            var png = await Encode(clear, BitmapEncoder.PngEncoderId, null);
            if (png.Length <= MaxBytes)
                return new Picture("image/png", png);
        }
        using var soft = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, transform,
            ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
        var jpeg = await Encode(soft, BitmapEncoder.JpegEncoderId, new BitmapPropertySet { ["ImageQuality"] = new BitmapTypedValue(0.92f, Windows.Foundation.PropertyType.Single) });
        return jpeg.Length <= MaxBytes ? new Picture("image/jpeg", jpeg) : throw new Refused("That picture is too large. Please use a smaller one.");
    }

    static async Task<byte[]> Encode(SoftwareBitmap bitmap, Guid kind, BitmapPropertySet? how)
    {
        using var output = new InMemoryRandomAccessStream();
        var encoder = how == null ? await BitmapEncoder.CreateAsync(kind, output) : await BitmapEncoder.CreateAsync(kind, output, how);
        encoder.SetSoftwareBitmap(bitmap);
        await encoder.FlushAsync();
        output.Seek(0);
        var buffer = new Windows.Storage.Streams.Buffer((uint)output.Size);
        await output.ReadAsync(buffer, (uint)output.Size, InputStreamOptions.None);
        return buffer.ToArray();
    }

    // Where results are kept without asking: Downloads\NoFilterGPT.
    public static string Folder { get; } = OneCopy.TestCopy ? Path.Combine(UiSettings.DirectoryPath, "made") : Path.Combine(Downloads(), "NoFilterGPT");

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SHGetKnownFolderPath(in Guid folder, uint flags, IntPtr user, out IntPtr path);

    static string Downloads()
    {
        // The folder may have been moved to another drive, so Windows is asked.
        if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var at) == 0)
        {
            var path = System.Runtime.InteropServices.Marshal.PtrToStringUni(at);
            System.Runtime.InteropServices.Marshal.FreeCoTaskMem(at);
            if (!string.IsNullOrEmpty(path))
                return path;
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    // A free name in that folder: "photo-upscale.png", then "photo-upscale-2.png".
    public static string NewFile(string from, string tool, string ext)
    {
        var bad = Path.GetInvalidFileNameChars();
        string Clean(string s, int most) => new string(s.Trim().Select(c => c == ' ' || bad.Contains(c) ? '-' : c).Take(most).ToArray()).Trim('-', '.');
        from = from.StartsWith("nofiltergpt-tool-", StringComparison.Ordinal) ? "" : Clean(from, 60);       // a pasted picture has no name of its own
        tool = Clean(tool.ToLowerInvariant(), 40);
        var stem = string.Join('-', new[] { from, tool }.Where(s => s.Length > 0));
        if (from.Length == 0)       // a name alone could be one Windows keeps for itself, like "con"
            stem = "nofiltergpt-" + stem;
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, stem + ext);
        for (var i = 2; File.Exists(path); i++)
            path = Path.Combine(Folder, stem + "-" + i + ext);
        return path;
    }


    static string Str(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static JsonElement? Obj(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;
    static int? Opt(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var n) ? (int)Math.Clamp(n, int.MinValue, int.MaxValue) : null;
    static int Int(JsonElement o, string k) => Opt(o, k) ?? 0;
    static bool Bool(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
    static List<JsonElement> Arr(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().ToList() : [];
}
