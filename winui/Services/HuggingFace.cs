using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NoFilterGPT.Code.Services;

public sealed class HfModel
{
    public string Id { get; init; } = "";
    public long Downloads { get; init; }
    // Number of weights, e.g. 7 600 000 000 for a "7B" model. 0 when Hugging Face does not say.
    public long Params { get; init; }
    public int Context { get; init; }
    // The model's own chat format knows about tools, which the coding agent relies on.
    public bool Tools { get; init; }
    // False when Hugging Face does not show the chat format, so nobody can say yet.
    public bool ToolsKnown { get; init; }
    public DateTime Created { get; init; }
    public double Trend { get; init; }
    public bool IsNew => Created > DateTime.UtcNow.AddDays(-30);
    // The repository ships the extra "image part" file, so the model can look at pictures.
    public bool Vision { get; init; }
    // At least one model file is a single file with a size name: the kind this app downloads.
    public bool Downloadable { get; init; }
    public int Likes { get; init; }
    // What kind of model it is, such as "qwen3". The engine in this app only opens the kinds it knows; "" = not stated.
    public string Kind { get; init; } = "";
    public bool Opens => LocalEngine.Knows(Kind);
    // Some big models only use a small part of themselves for each word ("35B-A3B" uses 3B): those stay usable outside the graphics card.
    public double Active { get; init; }
    public bool Uncensored { get; init; }
    // Estimated size of the usual (Q4_K_M) file.
    public long UsualSize => (long)(Params * 0.61);
    public Fit Fit => Params <= 0 ? Fit.TooBig : Hardware.Rate(UsualSize);
    // It has a chat format. Speech, video and embedding models do not, and cannot be used for chat or code.
    public bool Chat { get; init; }
    // Shown only when it will work here: a chat model, known size, downloadable, a kind the engine opens, and not too big.
    public bool Works => Chat && Downloadable && Opens && Params > 0 && Fit != Fit.TooBig;
    public string ParamsText => Params >= 1_000_000_000 ? (Params / 1e9).ToString("0.#") + "B" : Params > 0 ? (Params / 1e6).ToString("0") + "M" : "";
    public override string ToString() => Id;
}

public sealed class HfRepo
{
    public List<HfFile> Files { get; init; } = new();
    // The repository ships the extra "image part" file, so the model can look at pictures.
    public HfFile? Projector { get; init; }
    public bool Vision => Projector != null;
}

public enum Fit { Fast, Slow, TooBig }

public enum HfList { Best, Popular, Uncensored, Coding }

// One of the few models picked for this very computer, with the file of it to download.
public sealed record HfPick(HfModel Model, HfFile File, double Rating);

// What this PC can run. A model runs fast when it fits in the graphics card's own memory, slowly when it
// only fits in normal memory, and not at all when it fits in neither.
public static class Hardware
{
    const long GB = 1_073_741_824;

    public static long Ram { get; } = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
    public static string GpuName { get; private set; } = "";
    public static long Vram { get; } = ReadVram();

    static long ReadVram()
    {
        long best = 0;
        try
        {
            using var cls = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (cls == null)
                return 0;
            foreach (var name in cls.GetSubKeyNames())
            {
                if (name.Length != 4)
                    continue;
                try
                {
                    using var card = cls.OpenSubKey(name);
                    var raw = card?.GetValue("HardwareInformation.qwMemorySize");
                    long size = raw switch
                    {
                        long l => l,
                        int i => (uint)i,
                        byte[] b when b.Length >= 8 => BitConverter.ToInt64(b, 0),
                        _ => 0,
                    };
                    if (size > best)
                    {
                        best = size;
                        GpuName = card?.GetValue("DriverDesc") as string ?? "";
                    }
                }
                catch
                {
                    // A card entry we may not read: skip it.
                }
            }
        }
        catch
        {
            // No graphics card information: models are rated against normal memory only.
        }
        return best;
    }

    // Memory on the graphics card that programs are using this moment, from Windows' own counters. 0 = not known.
    public static long VramInUse()
    {
        var query = IntPtr.Zero;
        try
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0
                || PdhAddEnglishCounter(query, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out var counter) != 0
                || PdhCollectQueryData(query) != 0)
                return 0;
            uint size = 0;
            PdhGetFormattedCounterArray(counter, 0x400, ref size, out _, IntPtr.Zero);
            if (size == 0)
                return 0;
            var buffer = System.Runtime.InteropServices.Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArray(counter, 0x400, ref size, out var count, buffer) != 0)
                    return 0;
                // One entry per adapter: name (8 bytes), status (4 + 4 padding), value (8). The card with its own memory has the largest.
                long best = 0;
                for (var i = 0; i < count; i++)
                    best = Math.Max(best, System.Runtime.InteropServices.Marshal.ReadInt64(buffer, i * 24 + 16));
                return best;
            }
            finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(buffer); }
        }
        catch (Exception) { return 0; }
        finally { if (query != IntPtr.Zero) PdhCloseQuery(query); }
    }

    [System.Runtime.InteropServices.DllImport("pdh.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, EntryPoint = "PdhOpenQueryW")]
    static extern uint PdhOpenQuery(string? source, IntPtr user, out IntPtr query);
    [System.Runtime.InteropServices.DllImport("pdh.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW")]
    static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [System.Runtime.InteropServices.DllImport("pdh.dll")]
    static extern uint PdhCollectQueryData(IntPtr query);
    [System.Runtime.InteropServices.DllImport("pdh.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, EntryPoint = "PdhGetFormattedCounterArrayW")]
    static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr items);
    [System.Runtime.InteropServices.DllImport("pdh.dll")]
    static extern uint PdhCloseQuery(IntPtr query);

    // The file plus room for the conversation itself.
    public static long Needed(long fileSize) => (long)(fileSize * 1.15) + GB;

    public static Fit Rate(long fileSize)
    {
        if (fileSize <= 0)
            return Fit.Slow;
        var need = Needed(fileSize);
        if (Vram > 0 && need <= Vram)
            return Fit.Fast;
        // Windows and other programs keep some memory; a model split between the card and memory still runs.
        return need <= Ram - 4 * GB + Vram ? Fit.Slow : Fit.TooBig;
    }

    public static string Word(Fit fit) => fit switch
    {
        Fit.Fast => "Fast",
        Fit.Slow => "Slow",
        _ => "Too big",
    };

    // Largest file size that still gets each rating, for the summary line.
    public static long FastUpTo => Vram > 0 ? (long)((Vram - GB) / 1.15) : 0;
    public static long SlowUpTo => Math.Max(0, (long)((Ram - 4 * GB + Vram - GB) / 1.15));

    public static string Summary(long freeDisk)
    {
        var text = "This PC: " + HuggingFace.Gb(Ram) + " of memory";
        text += Vram > 0 ? ", " + (GpuName.Length > 0 ? GpuName : "graphics card") + " with " + HuggingFace.Gb(Vram) : ", no separate graphics card found";
        if (freeDisk > 0)
            text += ", " + HuggingFace.Gb(freeDisk) + " of free disk space";
        text += ". ";
        text += FastUpTo > 0
            ? "Models up to about " + HuggingFace.Gb(FastUpTo) + " run fast; up to about " + HuggingFace.Gb(SlowUpTo) + " run slowly; bigger ones will not work."
            : "Models up to about " + HuggingFace.Gb(SlowUpTo) + " run, slowly; bigger ones will not work.";
        return text;
    }
}

public sealed class HfFile
{
    public string Path { get; init; } = "";
    public long Size { get; init; }
    public string Sha256 { get; init; } = "";
    // The size name in the file name, e.g. Q4_K_M.
    public string Tag { get; init; } = "";
}

// Hugging Face search. The files are GGUF models; LocalEngine downloads and runs them.
public static partial class HuggingFace
{
    const string Site = "https://huggingface.co";

    static HttpClient Client(TimeSpan timeout)
    {
        // The lists are long; packed they are a quarter of the size.
        var http = Offline.Client(timeout, new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.All });
        http.DefaultRequestHeaders.UserAgent.ParseAdd("NoFilterGPT-Code");
        return http;
    }

    // One request returns, per model: size in weights, context length, chat format, and the file names.
    // Uncensored and Coding ask for several words at once and order by what is trending: new and popular together.
    public static async Task<List<HfModel>> Search(string query, HfList kind = HfList.Popular, CancellationToken cancel = default)
    {
        string[] words = kind switch
        {
            HfList.Uncensored => new[] { "abliterated", "uncensored", "heretic" },
            HfList.Coding => new[] { "coder", "code", "agentic" },
            _ => new[] { "" },
        };
        var sort = kind == HfList.Popular ? "downloads" : "trendingScore";
        var parts = await Task.WhenAll(words.Select(w => Query((query.Trim() + " " + w).Trim(), sort, cancel)));
        return parts.SelectMany(p => p).DistinctBy(m => m.Id).ToList();
    }

    internal static async Task<List<HfModel>> Query(string query, string sort, CancellationToken cancel, int most = 60)
    {
        using var http = Client(TimeSpan.FromSeconds(60));
        var url = Site + "/api/models?filter=gguf&sort=" + sort + "&direction=-1&limit=" + most
            + "&expand[]=gguf&expand[]=downloads&expand[]=siblings&expand[]=pipeline_tag&expand[]=createdAt&expand[]=trendingScore&expand[]=likes&search=" + Uri.EscapeDataString(query);
        using var doc = JsonDocument.Parse(await http.GetStringAsync(url, cancel));
        var list = new List<HfModel>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return list;
        foreach (var m in doc.RootElement.EnumerateArray())
        {
            var id = m.TryGetProperty("id", out var i) ? i.GetString() ?? "" : "";
            if (id.Length == 0)
                continue;
            long weights = 0;
            var context = 0;
            var kind = "";
            var tools = false;
            var chat = false;
            var toolsKnown = false;
            if (m.TryGetProperty("gguf", out var g) && g.ValueKind == JsonValueKind.Object)
            {
                if (g.TryGetProperty("total", out var t) && t.TryGetInt64(out var tn)) weights = tn;
                if (g.TryGetProperty("context_length", out var c) && c.TryGetInt32(out var cn)) context = cn;
                if (g.TryGetProperty("architecture", out var ar) && ar.ValueKind == JsonValueKind.String) kind = ar.GetString() ?? "";
                var template = g.TryGetProperty("chat_template", out var ct) && ct.ValueKind == JsonValueKind.String ? ct.GetString() ?? "" : "";
                chat = toolsKnown = template.Length > 0;
                tools = template.Contains("tools", StringComparison.OrdinalIgnoreCase);
            }
            // Hugging Face sometimes describes a small helper file instead of the model ("35M" for a 35B model).
            // When the name says a much bigger size, believe the name.
            var name = id[(id.IndexOf('/') + 1)..];
            var named = NamedSize().Match(name);
            var active = ActiveSize().Match(name);
            if (named.Success && double.TryParse(named.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture, out var billions)
                && billions * 1e9 > weights * 3.0)
            {
                weights = (long)(billions * 1e9);
                chat = true;
                kind = "";      // it is the helper file's kind, not the model's
            }
            // Parts of picture, video and sound generators can carry a chat format too, but they are no use for chat or code.
            var task = m.TryGetProperty("pipeline_tag", out var pt) ? pt.GetString() ?? "" : "";
            if (NotChat().IsMatch(id) || (task.Length > 0 && task is not ("text-generation" or "image-text-to-text" or "any-to-any" or "conversational" or "text2text-generation" or "question-answering")))
                chat = false;
            var vision = false;
            var downloadable = false;
            if (m.TryGetProperty("siblings", out var sib) && sib.ValueKind == JsonValueKind.Array)
                foreach (var f in sib.EnumerateArray())
                {
                    var path = f.TryGetProperty("rfilename", out var rf) ? rf.GetString() ?? "" : "";
                    if (!path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (path.Contains("mmproj", StringComparison.OrdinalIgnoreCase))
                        vision = true;
                    else if (!path.Contains('/') && !SplitPart().IsMatch(path) && !Helper().IsMatch(path) && Quant().IsMatch(Path.GetFileNameWithoutExtension(path)))
                        downloadable = true;
                }
            list.Add(new HfModel
            {
                Id = id,
                Downloads = m.TryGetProperty("downloads", out var d) && d.TryGetInt64(out var dn) ? dn : 0,
                Params = weights,
                Context = context,
                Tools = tools,
                Chat = chat,
                ToolsKnown = toolsKnown,
                Created = m.TryGetProperty("createdAt", out var cr) && cr.TryGetDateTime(out var when) ? when.ToUniversalTime() : DateTime.MinValue,
                Trend = m.TryGetProperty("trendingScore", out var tr) && tr.TryGetDouble(out var trn) ? trn : 0,
                Likes = m.TryGetProperty("likes", out var lk) && lk.TryGetInt32(out var lkn) ? lkn : 0,
                Kind = kind,
                Active = active.Success && double.TryParse(active.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture, out var part) ? part : 0,
                Uncensored = Uncensored().IsMatch(id),
                Vision = vision,
                Downloadable = downloadable,
            });
        }
        return list;
    }

    // ---------------------------------------------------------------- the best ones for this computer

    internal enum Role { Best, Uncensored, Smarter }

    // A few picks for this computer: the best one that is fast here, the best uncensored one, and a smarter but slower one.
    // "Best" is worked out from Hugging Face's own numbers: bigger models answer better, as long as they still run well here;
    // among those, the ones people like most, and newer before older.
    // The last picks are kept, so they are there at once the next time: Hugging Face now and then takes half a minute to answer.
    internal sealed record Kept(DateTime At, long Ram, long Vram, List<HfPick> Picks);
    static string KeptFile => System.IO.Path.Combine(UiSettings.DirectoryPath, "best-models.json");

    internal static Kept? ReadKept()
    {
        try
        {
            var kept = JsonSerializer.Deserialize<Kept>(File.ReadAllText(KeptFile));
            // Another graphics card or more memory needs other models.
            return kept is { Picks.Count: > 0 } && kept.Ram == Hardware.Ram && kept.Vram == Hardware.Vram && kept.Picks.All(p => p is { Model: not null, File: not null })
                && DateTime.UtcNow - kept.At < TimeSpan.FromDays(30) ? kept : null;
        }
        catch (Exception) { return null; }
    }

    static void Keep(List<HfPick> picks)
    {
        try { File.WriteAllText(KeptFile, JsonSerializer.Serialize(new Kept(DateTime.UtcNow, Hardware.Ram, Hardware.Vram, picks))); }
        catch (Exception) { }       // only costs time the next time
    }

    public static async Task<List<HfPick>> Best(CancellationToken cancel = default)
    {
        var kept = Offline.On ? null : ReadKept();
        if (kept != null && DateTime.UtcNow - kept.At < TimeSpan.FromDays(1))
            return kept.Picks;
        var find = Find(cancel);
        if (kept == null)
            return await find;
        // Older ones are looked up again, but nobody waits long for that: a late answer is kept for the next time.
        if (await Task.WhenAny(find, Task.Delay(TimeSpan.FromSeconds(5), cancel)) == find && find.IsCompletedSuccessfully && find.Result.Count > 0)
            return find.Result;
        _ = find.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        return kept.Picks;
    }

    static async Task<List<HfPick>> Find(CancellationToken cancel)
    {
        var small = Hardware.Rate(5L * 1_073_741_824) != Fit.Fast;      // the general lists are mostly models too big for this PC
        var asks = new List<Task<List<HfModel>>> { Query("", "likes", cancel, 100), Query("", "downloads", cancel, 100), Query("uncensored", "likes", cancel), Query("heretic", "likes", cancel) };
        if (small)
            asks.Add(Query("4B", "downloads", cancel));
        // On a slow connection one list may not come. The others are enough to pick from.
        try { await Task.WhenAll(asks); }
        catch (Exception) when (asks.Any(a => a.IsCompletedSuccessfully)) { }
        var all = asks.Where(a => a.IsCompletedSuccessfully).SelectMany(a => a.Result).DistinctBy(m => m.Id).ToList();
        var found = await Task.WhenAll(Enum.GetValues<Role>().Select(role => First(all, role, cancel)));
        var picks = found.OfType<HfPick>().OrderByDescending(p => p.Rating).ToList();
        if (picks.Count > 0 && asks.All(a => a.IsCompletedSuccessfully))
            Keep(picks);
        return picks;
    }

    // The best one for this role whose real files fit. The list only gives an estimate.
    static async Task<HfPick?> First(List<HfModel> all, Role role, CancellationToken cancel)
    {
        foreach (var (model, _) in Rank(all, role, Hardware.Rate).Take(5))
        {
            HfRepo files;
            try { files = await Files(model.Id, cancel); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancel.IsCancellationRequested) { continue; }
            if (FileFor(model, files.Files, role, Hardware.Rate) is { } file)
                return new HfPick(model, file, Rating(model, file) ?? 0);
        }
        return null;
    }

    // How well a model suits this computer, out of 10. Null = it will not work here. `file` = the real file, when it is known.
    public static double? Rating(HfModel m, HfFile? file = null) => Rating(m, file?.Size ?? m.UsualSize, Hardware.Rate, Hardware.FastUpTo);

    // 10 is a new, very well liked model with coding tools, as big as still runs fast here. It is not a test of its answers.
    internal static double? Rating(HfModel m, long size, Func<long, Fit> rate, long fastUpTo)
    {
        if (!m.Chat || !m.Downloadable || !m.Opens || m.Params <= 0 || rate(size) == Fit.TooBig)
            return null;
        // Without a graphics card, about 5B is as big as is still quick enough to work with.
        var biggest = fastUpTo > 0 ? fastUpTo / 0.61 : 5_000_000_000;
        var most = Math.Log2(biggest / 1e9) + 0.7 * Math.Log10(4000) + 0.2 * Math.Log10(5_000_000);
        var points = 10 - 0.8 * Math.Max(0, most - Score(m, Large(m) && size < m.UsualSize * 0.85));
        if (rate(size) != Fit.Fast)
            points -= m.Params <= 5_000_000_000 ? 1 : Bearable(m) ? 1.5 : 4;
        if (!m.Tools)
            points -= m.ToolsKnown ? 2 : 1;
        if (m.Context < 32768)
            points -= 1;
        if (NotForCode().IsMatch(m.Id))
            points -= 2;
        return Math.Round(Math.Clamp(points, 1, 10), 1);
    }

    // What the rating is made of, in a few words each. Good = it counts for the model.
    public static List<(bool Good, string Text)> Reasons(HfModel m, HfFile? file = null) => Reasons(m, file?.Size ?? m.UsualSize, Hardware.Rate, Hardware.FastUpTo);

    internal static List<(bool Good, string Text)> Reasons(HfModel m, long size, Func<long, Fit> rate, long fastUpTo)
    {
        var fast = rate(size) == Fit.Fast;
        var biggest = fastUpTo > 0 ? fastUpTo / 0.61 : 5_000_000_000;
        var months = (int)((DateTime.UtcNow - m.Created).TotalDays / 30.4);
        var likes = m.Likes >= 1000 ? (m.Likes / 1000d).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "k" : m.Likes.ToString();
        var list = new List<(bool, string)>
        {
            (fast, fast ? "fast here" : "slow here"),
            m.Params >= biggest * 0.7 ? (true, fast ? "as big as runs fast here" : "big, so it can do more") : (false, "small for this computer"),
            (m.Tools, m.Tools ? "coding tools" : m.ToolsKnown ? "no coding tools" : "coding tools not stated"),
            (m.Likes >= 300, likes + " likes"),
        };
        if (m.Created > DateTime.MinValue)
            list.Add((months <= 6, months < 1 ? "new this month" : months == 1 ? "1 month old" : months + " months old"));
        if (m.Context < 32768)
            list.Add((false, "short memory"));
        if (NotForCode().IsMatch(m.Id))
            list.Add((false, "not made for coding"));
        return list;
    }

    static double Score(HfModel m, bool smaller) => Math.Log2(m.Params / 1e9) + 0.7 * Math.Log10(m.Likes + 1) + 0.2 * Math.Log10(m.Downloads + 1)
        - 0.12 * Math.Max(0, (DateTime.UtcNow - m.Created).TotalDays / 30.4) - (smaller ? 0.4 : 0);

    // Outside the graphics card only little models, and big ones that use a small part of themselves, are quick enough to work with.
    static bool Bearable(HfModel m) => m.Active is > 0 and <= 4;

    // Q4 is the usual size. A model of 20B and more is still better one step smaller than a little model is at full size.
    const double Step = 0.45 / 0.61;
    static bool Large(HfModel m) => m.Params >= 20_000_000_000;

    // Best first. `rate` says how a file of some size runs on the computer the picks are for.
    internal static List<(HfModel Model, double Score)> Rank(IEnumerable<HfModel> all, Role role, Func<long, Fit> rate)
    {
        var good = all.Where(m => m.Chat && m.Downloadable && m.Kind.Length > 0 && m.Opens && m.Tools && m.Context >= 32768 && m.Params > 0
            && m.Likes >= 100 && !NotForCode().IsMatch(m.Id) && (role == Role.Uncensored) == m.Uncensored).ToList();
        var fast = good.Where(m => rate(m.UsualSize) == Fit.Fast).Select(m => (m, Score(m, false)))
            .Concat(good.Where(m => Large(m) && rate(m.UsualSize) != Fit.Fast && rate((long)(m.UsualSize * Step)) == Fit.Fast).Select(m => (m, Score(m, true)))).ToList();
        // A big one that only just fits would leave no memory for anything else.
        var slow = good.Where(m => rate(m.UsualSize) == Fit.Slow && (m.Params <= 5_000_000_000 || rate((long)(m.UsualSize * 1.15)) != Fit.TooBig));
        var list = role == Role.Smarter
            ? fast.Count == 0 ? [] : slow.Where(Bearable).Select(m => (m, Score(m, false))).Where(s => s.Item2 > fast.Max(f => f.Item2)).ToList()
            : fast.Count > 0 ? fast : slow.Where(m => m.Params <= 5_000_000_000 || Bearable(m)).Select(m => (m, Score(m, false))).ToList();
        return list.OrderByDescending(s => s.Item2).ToList();
    }

    // The file to take: the usual size when it runs as well as expected, else the nearest one that does. Null = none does after all.
    internal static HfFile? FileFor(HfModel m, List<HfFile> files, Role role, Func<long, Fit> rate)
    {
        var smaller = Large(m) && rate((long)(m.UsualSize * Step)) == Fit.Fast;
        var want = role != Role.Smarter && (smaller || rate(m.UsualSize) == Fit.Fast) ? Fit.Fast : Fit.Slow;
        // Much smaller than the model should be: a helper file, not the model itself.
        HfFile? Of(string bits) => files.Where(f => f.Size >= m.Params * 0.18 && f.Tag.TrimStart('I').StartsWith(bits, StringComparison.Ordinal) && rate(f.Size) == want)
            .OrderBy(f => f.Tag is "Q4_K_M" or "Q5_K_M" or "Q6_K" ? 0 : 1).ThenByDescending(f => f.Size).FirstOrDefault();
        // With room to spare, a small model may as well be sharper. The screen and other programs use the graphics card too, so not when it only just fits.
        var sharper = want == Fit.Fast && !Large(m) ? new[] { Of("Q6"), Of("Q5") }.FirstOrDefault(f => f != null && rate((long)(f.Size * 1.2)) == Fit.Fast) : null;
        return sharper ?? Of("Q4") ?? (smaller && want == Fit.Fast ? Of("Q3") : null);
    }

    // The model files in one repository, smallest first. Split files and image-projector files are left out:
    // the first are not supported, the second comes along by itself.
    public static async Task<HfRepo> Files(string repo, CancellationToken cancel = default)
    {
        using var http = Client(TimeSpan.FromSeconds(20));
        using var doc = JsonDocument.Parse(await http.GetStringAsync(Site + "/api/models/" + repo + "/tree/main?recursive=true", cancel));
        var list = new List<HfFile>();
        var projectors = new List<HfFile>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return new HfRepo();
        foreach (var f in doc.RootElement.EnumerateArray())
        {
            var path = f.TryGetProperty("path", out var p) ? p.GetString() ?? "" : "";
            if (!path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
                continue;
            long size = f.TryGetProperty("size", out var s) && s.TryGetInt64(out var sn) ? sn : 0;
            if (f.TryGetProperty("lfs", out var lfs) && lfs.ValueKind == JsonValueKind.Object
                && lfs.TryGetProperty("size", out var ls) && ls.TryGetInt64(out var lsn))
                size = lsn;
            var sha = lfs.ValueKind == JsonValueKind.Object && lfs.TryGetProperty("oid", out var oid) ? (oid.GetString() ?? "").Replace("sha256:", "") : "";
            var file = new HfFile { Path = path, Size = size, Sha256 = sha, Tag = TagOf(path) };
            if (path.Contains("mmproj", StringComparison.OrdinalIgnoreCase))
                projectors.Add(file);
            else if (!path.Contains('/') && !SplitPart().IsMatch(path) && !Helper().IsMatch(path))
                list.Add(file);
        }
        // Helper files (draft heads, adapters) carry no size name such as Q4_K_M. Drop them when real sizes exist.
        var sized = list.Where(f => Quant().IsMatch(Path.GetFileNameWithoutExtension(f.Path))).ToList();
        if (sized.Count > 0)
            list = sized;
        // The half-size image part is what everyone uses; the others are the same thing, bigger or rarer.
        var projector = projectors.OrderBy(f => f.Tag == "F16" ? 0 : f.Tag == "BF16" ? 1 : 2).ThenBy(f => f.Size).FirstOrDefault();
        return new HfRepo { Files = list.OrderBy(f => f.Size).ToList(), Projector = projector };
    }

    public static string TagOf(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        var matches = Quant().Matches(name);
        return matches.Count > 0 ? matches[^1].Value.ToUpperInvariant() : name;
    }

    public static string Gb(long bytes) => bytes <= 0 ? "size unknown" : (bytes / 1_073_741_824d).ToString(bytes < 1_073_741_824L ? "0.00" : "0.0") + " GB";

    [GeneratedRegex(@"(?i)(?<![a-z0-9])(i?q\d+(_[a-z0-9]+)*|bf16|f16|f32)(?![a-z0-9])")]
    private static partial Regex Quant();

    [GeneratedRegex(@"(?i)(?<![a-z0-9.])(\d+(?:\.\d+)?)b(?![a-z0-9])")]
    private static partial Regex NamedSize();

    // "35B-A3B": 3B of the 35B are used for each word.
    [GeneratedRegex(@"(?i)(?<![a-z0-9])a(\d+(?:\.\d+)?)b(?![a-z0-9])")]
    private static partial Regex ActiveSize();

    [GeneratedRegex(@"(?i)ablit|uncens|heretic|unfiltered")]
    private static partial Regex Uncensored();

    // Small files that speed a model up. They carry a size name too, but are not the model.
    [GeneratedRegex(@"(?i)^(mtp|dflash|draft|eagle)[-_.]")]
    private static partial Regex Helper();

    // Good at something else: doctors' questions, role play, translating, 3D.
    [GeneratedRegex(@"(?i)medgemma|medical|(?<![a-z])(med|rp|roleplay|persona|translate|translation|3d|math|cyber)(?![a-z])")]
    private static partial Regex NotForCode();

    [GeneratedRegex(@"(?i)(?<![a-z])(image|flux|te|tts|asr|whisper|wan|video|diffusion|sdxl|embedding|embed|reranker|rerank|ocr)(?![a-z])")]
    private static partial Regex NotChat();

    [GeneratedRegex(@"(?i)-\d{5}-of-\d{5}")]
    private static partial Regex SplitPart();
}
