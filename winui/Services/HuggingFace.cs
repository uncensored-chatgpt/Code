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
    // Estimated size of the usual (Q4_K_M) file.
    public long UsualSize => (long)(Params * 0.61);
    public Fit Fit => Params <= 0 ? Fit.TooBig : Hardware.Rate(UsualSize);
    // It has a chat format. Speech, video and embedding models do not, and cannot be used for chat or code.
    public bool Chat { get; init; }
    // Shown only when it will work here: a chat model, known size, downloadable, and not too big.
    public bool Works => Chat && Downloadable && Params > 0 && Fit != Fit.TooBig;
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

public enum HfList { Popular, Uncensored, Coding }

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
        var http = Offline.Client(timeout);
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

    static async Task<List<HfModel>> Query(string query, string sort, CancellationToken cancel)
    {
        using var http = Client(TimeSpan.FromSeconds(30));
        var url = Site + "/api/models?filter=gguf&sort=" + sort + "&direction=-1&limit=60"
            + "&expand[]=gguf&expand[]=downloads&expand[]=siblings&expand[]=pipeline_tag&expand[]=createdAt&expand[]=trendingScore&search=" + Uri.EscapeDataString(query);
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
            var tools = false;
            var chat = false;
            var toolsKnown = false;
            if (m.TryGetProperty("gguf", out var g) && g.ValueKind == JsonValueKind.Object)
            {
                if (g.TryGetProperty("total", out var t) && t.TryGetInt64(out var tn)) weights = tn;
                if (g.TryGetProperty("context_length", out var c) && c.TryGetInt32(out var cn)) context = cn;
                var template = g.TryGetProperty("chat_template", out var ct) && ct.ValueKind == JsonValueKind.String ? ct.GetString() ?? "" : "";
                chat = toolsKnown = template.Length > 0;
                tools = template.Contains("tools", StringComparison.OrdinalIgnoreCase);
            }
            // Hugging Face sometimes describes a small helper file instead of the model ("35M" for a 35B model).
            // When the name says a much bigger size, believe the name.
            var named = NamedSize().Match(id[(id.IndexOf('/') + 1)..]);
            if (named.Success && double.TryParse(named.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture, out var billions)
                && billions * 1e9 > weights * 3.0)
            {
                weights = (long)(billions * 1e9);
                chat = true;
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
                    else if (!path.Contains('/') && !SplitPart().IsMatch(path) && Quant().IsMatch(Path.GetFileNameWithoutExtension(path)))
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
                Vision = vision,
                Downloadable = downloadable,
            });
        }
        return list;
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
            else if (!path.Contains('/') && !SplitPart().IsMatch(path))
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

    [GeneratedRegex(@"(?i)(?<![a-z])(image|flux|te|tts|asr|whisper|wan|video|diffusion|sdxl|embedding|embed|reranker|rerank|ocr)(?![a-z])")]
    private static partial Regex NotChat();

    [GeneratedRegex(@"(?i)-\d{5}-of-\d{5}")]
    private static partial Regex SplitPart();
}
