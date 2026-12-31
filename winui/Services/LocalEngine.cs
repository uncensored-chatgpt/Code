using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace NoFilterGPT.Code.Services;

// A model file on this PC.
public sealed class LocalModel
{
    public string Id { get; init; } = "";          // "hf.co/owner/repo:Q4_K_M", or Ollama's name such as "qwen3:8b"
    public string Path { get; init; } = "";
    public string Projector { get; init; } = "";   // the extra "image part" file, when there is one
    public long Size { get; init; }
    public bool FromOllama { get; init; }
    public string Manifest { get; init; } = "";    // Ollama's list of its files
    public GgufInfo Info { get; init; } = new();
    public bool Vision => Projector.Length > 0;
}

// What the header of a GGUF file says.
public sealed class GgufInfo
{
    public bool Valid { get; set; }
    public string Architecture { get; set; } = "";
    public string Template { get; set; } = "";
    public int Context { get; set; }
    public long Weights { get; set; }
    // Bytes of memory each token of conversation takes, stored at half size.
    public double PerToken { get; set; }
    public bool Embedding { get; set; }             // search-index models: they cannot chat
    public bool Tools => Template.Contains("tools", StringComparison.OrdinalIgnoreCase);

    public string WeightsText => Weights >= 1_000_000_000 ? (Weights / 1e9).ToString("0.#") + "B" : Weights > 0 ? (Weights / 1e6).ToString("0") + "M" : "";

    // Reads only the header, never the weights.
    public static GgufInfo Read(string path)
    {
        var info = new GgufInfo();
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20);
            using var r = new BinaryReader(file, Encoding.UTF8);
            if (r.ReadUInt32() != 0x46554747)       // "GGUF"
                return info;
            var version = r.ReadUInt32();
            if (version < 2)
                return info;
            var tensors = r.ReadInt64();
            var entries = r.ReadInt64();
            if (tensors is < 0 or > 1_000_000 || entries is < 0 or > 1_000_000)
                return info;
            long blocks = 0, width = 0, heads = 0, kvHeads = 0, keyLen = 0, valueLen = 0;
            for (long i = 0; i < entries; i++)
            {
                var key = Str(r);
                var type = r.ReadUInt32();
                if (key == "general.architecture" && type == 8) info.Architecture = Str(r);
                else if (key == "tokenizer.chat_template" && type == 8) info.Template = Str(r);
                else if (key.EndsWith(".context_length", StringComparison.Ordinal) && type is 4 or 5) info.Context = (int)Math.Min(r.ReadUInt32(), int.MaxValue);
                else if (type is 4 or 5 && info.Architecture.Length > 0 && key.StartsWith(info.Architecture + ".", StringComparison.Ordinal))
                {
                    long n = r.ReadUInt32();
                    switch (key[(info.Architecture.Length + 1)..])
                    {
                        case "block_count": blocks = n; break;
                        case "embedding_length": width = n; break;
                        case "attention.head_count": heads = n; break;
                        case "attention.head_count_kv": kvHeads = n; break;
                        case "attention.key_length": keyLen = n; break;
                        case "attention.value_length": valueLen = n; break;
                        case "pooling_type": info.Embedding = true; break;
                    }
                }
                else
                {
                    if (key.EndsWith(".pooling_type", StringComparison.Ordinal)) info.Embedding = true;
                    Skip(r, type);
                }
            }
            for (long i = 0; i < tensors; i++)
            {
                SkipStr(r);
                var dims = r.ReadUInt32();
                if (dims > 8)
                    return info;
                long count = 1;
                for (var d = 0; d < dims; d++) count *= r.ReadInt64();
                info.Weights += count;
                r.ReadUInt32();
                r.ReadInt64();
            }
            if (heads > 0)
            {
                if (kvHeads == 0) kvHeads = heads;
                if (keyLen == 0) keyLen = width / heads;
                if (valueLen == 0) valueLen = keyLen;
                info.PerToken = blocks * kvHeads * (keyLen + valueLen) * 1.0625;
            }
            info.Embedding |= info.Architecture.Contains("bert", StringComparison.OrdinalIgnoreCase);
            info.Valid = info.Architecture.Length > 0;
        }
        catch (Exception)
        {
            // Cut off or damaged: Valid stays false and the file is not offered.
        }
        return info;
    }

    static string Str(BinaryReader r)
    {
        var n = r.ReadInt64();
        if (n is < 0 or > 64_000_000)
            throw new InvalidDataException();
        return Encoding.UTF8.GetString(r.ReadBytes((int)n));
    }

    static void SkipStr(BinaryReader r)
    {
        var n = r.ReadInt64();
        if (n < 0 || n > r.BaseStream.Length - r.BaseStream.Position)
            throw new InvalidDataException();
        r.BaseStream.Seek(n, SeekOrigin.Current);
    }

    static int Width(uint type) => type switch { 0 or 1 or 7 => 1, 2 or 3 => 2, 4 or 5 or 6 => 4, 10 or 11 or 12 => 8, _ => throw new InvalidDataException() };

    // Real files hold lists, and at most lists of lists. One nested deeper was made to bring the app down.
    static void Skip(BinaryReader r, uint type, int depth = 0)
    {
        if (type == 8) { SkipStr(r); return; }
        if (type != 9) { r.BaseStream.Seek(Width(type), SeekOrigin.Current); return; }
        var item = r.ReadUInt32();
        var n = r.ReadInt64();
        if (n < 0 || n > r.BaseStream.Length || depth > 3)
            throw new InvalidDataException();
        if (item is 8 or 9)
            for (long i = 0; i < n; i++) Skip(r, item, depth + 1);
        else
            r.BaseStream.Seek(n * Width(item), SeekOrigin.Current);
    }
}

// Runs models on this PC with the engine that ships inside the app (llama.cpp's llama-server). No other program is needed.
// Models downloaded by the app live in the data folder; models that Ollama downloaded earlier are read where they are.
public static class LocalEngine
{
    static readonly SemaphoreSlim Gate = new(1, 1);
    static readonly Dictionary<string, (long Size, DateTime Written, GgufInfo Info)> Headers = new(StringComparer.OrdinalIgnoreCase);
    static Process? _process;
    static string _running = "";
    static string _baseUrl = "";
    static string _key = "";
    static IntPtr _job;

    // The model that is in memory right now, or empty. Changed may come from any thread.
    public static string Loaded { get; private set; } = "";
    public static event Action? Changed;

    public static string ModelsDir => Path.Combine(UiSettings.DirectoryPath, "models");

    public static string EnginePath => Environment.GetEnvironmentVariable("NOFILTERGPT_ENGINE") is { Length: > 0 } custom
        ? custom
        : Path.Combine(AppContext.BaseDirectory, "engine", "llama-server.exe");

    // The kinds of models the engine can open are written in its library as plain words. A new engine brings a new list by itself.
    static readonly Lazy<byte[]> Library = new(() =>
    {
        try { return File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(EnginePath) ?? "", "llama.dll")); }
        catch (Exception) { return []; }
    });
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> Kinds = new();

    // Can the engine open this kind of model? Yes when nobody can say.
    public static bool Knows(string kind) => kind.Length == 0 || Library.Value.Length == 0
        || Kinds.GetOrAdd(kind, k => Library.Value.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(k + "\0")) >= 0);

    // Chats that are working with the loaded model right now. While there are any it must not be swapped or unloaded.
    static int _users;
    public static bool InUse => Volatile.Read(ref _users) > 0;
    public static void Enter() => Interlocked.Increment(ref _users);
    public static void Leave() => Interlocked.Decrement(ref _users);

    public static bool Present => File.Exists(EnginePath);

    static string OllamaDir => Environment.GetEnvironmentVariable("OLLAMA_MODELS") is { Length: > 0 } custom
        ? custom
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ollama", "models");

    // ---------------------------------------------------------------- the models on this PC

    sealed class Card
    {
        public string Id { get; set; } = "";
        public string Projector { get; set; } = "";
    }

    static string CardPath(string model) => model + ".json";

    public static Task<List<LocalModel>> List() => Task.Run(() =>
    {
        var list = Own();
        list.AddRange(Ollama().Where(o => !list.Any(m => m.Id.Equals(o.Id, StringComparison.OrdinalIgnoreCase))));
        return list.Where(m => m.Info.Valid && !m.Info.Embedding).ToList();
    });

    static List<LocalModel> Own()
    {
        var list = new List<LocalModel>();
        if (!Directory.Exists(ModelsDir))
            return list;
        foreach (var path in Directory.EnumerateFiles(ModelsDir, "*.gguf", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            if (Path.GetFileName(path).Contains("mmproj", StringComparison.OrdinalIgnoreCase))
                continue;
            Card? card = null;
            try { if (File.Exists(CardPath(path))) card = JsonSerializer.Deserialize<Card>(File.ReadAllText(CardPath(path))); }
            catch (Exception) { }
            var projector = card is { Projector.Length: > 0 } ? Path.Combine(Path.GetDirectoryName(path)!, card.Projector) : "";
            // A .gguf file someone put in the folder by hand works too; it goes by its file name.
            list.Add(Describe(card is { Id.Length: > 0 } ? card.Id : Path.GetFileNameWithoutExtension(path), path, File.Exists(projector) ? projector : "", false));
        }
        return list;
    }

    // Ollama keeps plain model files ("blobs") and a small list per model that says which files belong to it.
    static List<LocalModel> Ollama()
    {
        var list = new List<LocalModel>();
        var manifests = Path.Combine(OllamaDir, "manifests");
        if (!Directory.Exists(manifests))
            return list;
        foreach (var file in Directory.EnumerateFiles(manifests, "*", SearchOption.AllDirectories))
        {
            try
            {
                var parts = Path.GetRelativePath(manifests, file).Split(Path.DirectorySeparatorChar);
                if (parts.Length < 3)
                    continue;
                var rest = parts[0] == "registry.ollama.ai" ? parts.Skip(parts[1] == "library" ? 2 : 1) : parts;
                var name = string.Join("/", rest.SkipLast(1)) + ":" + parts[^1];
                string model = "", projector = "";
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                foreach (var layer in doc.RootElement.GetProperty("layers").EnumerateArray())
                {
                    var type = layer.GetProperty("mediaType").GetString() ?? "";
                    var blob = Path.Combine(OllamaDir, "blobs", (layer.GetProperty("digest").GetString() ?? "").Replace(':', '-'));
                    if (type.EndsWith("image.model", StringComparison.Ordinal)) model = blob;
                    else if (type.EndsWith("image.projector", StringComparison.Ordinal)) projector = blob;
                }
                if (File.Exists(model))
                    list.Add(Describe(name, model, File.Exists(projector) ? projector : "", true, file));
            }
            catch (Exception)
            {
                // Not a list we understand: skip that one.
            }
        }
        return list.OrderBy(m => m.Id, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static LocalModel Describe(string id, string path, string projector, bool ollama, string manifest = "")
    {
        var file = new FileInfo(path);
        GgufInfo info;
        lock (Headers)
            info = Headers.TryGetValue(path, out var seen) && seen.Size == file.Length && seen.Written == file.LastWriteTimeUtc ? seen.Info : null!;
        if (info == null)
        {
            info = GgufInfo.Read(path);
            lock (Headers) Headers[path] = (file.Length, file.LastWriteTimeUtc, info);
        }
        var extra = projector.Length > 0 ? new FileInfo(projector).Length : 0;
        return new LocalModel { Id = id, Path = path, Projector = projector, Size = file.Length + extra, FromOllama = ollama, Manifest = manifest, Info = info };
    }

    // Room for the conversation: as much as fits on the graphics card next to the model, between 16k and 32k tokens.
    // Past that point part of the model moves to normal memory and answers come two to ten times slower.
    public static int ContextFor(LocalModel m)
    {
        var want = 16384;
        if (Hardware.Vram > 0 && m.Info.PerToken > 0)
        {
            // Windows and other programs use some of the card too, and the engine needs room to work.
            var left = Hardware.Vram - 2.0 * 1_073_741_824 - m.Size * 1.02;
            want = (int)Math.Clamp(left / m.Info.PerToken, 16384, 32768) / 1024 * 1024;
        }
        return m.Info.Context > 0 ? Math.Min(want, m.Info.Context) : want;
    }

    // ---------------------------------------------------------------- download

    public static string IdFor(string repo, HfFile file) => "hf.co/" + repo + ":" + file.Tag;

    // Downloads the model and, when it has one, its image part. A stopped download carries on where it left off.
    public static async Task<string> Download(string repo, HfFile file, HfFile? projector, Action<long, long> progress, Action checking, CancellationToken cancel)
    {
        var folder = Path.Combine(ModelsDir, string.Concat(repo.Replace("/", "--").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)));
        Directory.CreateDirectory(folder);
        var total = file.Size + (projector?.Size ?? 0);
        long before = 0;
        var target = Path.Combine(folder, Path.GetFileName(file.Path));
        foreach (var part in projector == null ? new[] { file } : new[] { projector, file })
        {
            var start = before;
            await Fetch(repo, part, Path.Combine(folder, Path.GetFileName(part.Path)), n => progress(start + n, total), checking, cancel);
            before += part.Size;
        }
        File.WriteAllText(CardPath(target), JsonSerializer.Serialize(new Card { Id = IdFor(repo, file), Projector = projector == null ? "" : Path.GetFileName(projector.Path) }));
        return IdFor(repo, file);
    }

    static async Task Fetch(string repo, HfFile file, string target, Action<long> progress, Action checking, CancellationToken cancel)
    {
        if (File.Exists(target) && (file.Size <= 0 || new FileInfo(target).Length == file.Size))
            return;
        var partial = target + ".part";
        using (var http = Offline.Client(Timeout.InfiniteTimeSpan))
        {
            http.DefaultRequestHeaders.UserAgent.ParseAdd("NoFilterGPT-Code");
            var url = "https://huggingface.co/" + repo + "/resolve/main/" + string.Join("/", file.Path.Split('/').Select(Uri.EscapeDataString));
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    var have = File.Exists(partial) ? new FileInfo(partial).Length : 0;
                    if (file.Size > 0 && have > file.Size) { File.Delete(partial); have = 0; }
                    if (file.Size > 0 && have == file.Size)
                        break;
                    using var req = new HttpRequestMessage(HttpMethod.Get, url);
                    if (have > 0)
                        req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(have, null);
                    using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancel);
                    if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                        throw new InvalidOperationException("The owner of this model only shares it with people who sign in to Hugging Face and accept its terms. Pick another one.");
                    if (!res.IsSuccessStatusCode)
                        throw new HttpRequestException("Hugging Face answered " + (int)res.StatusCode + ".");
                    if (res.StatusCode != HttpStatusCode.PartialContent)
                        have = 0;
                    await using var input = await res.Content.ReadAsStreamAsync(cancel);
                    await using var output = new FileStream(partial, have > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20);
                    var buffer = new byte[1 << 18];
                    while (true)
                    {
                        // A connection that goes quiet counts as broken, and is picked up again below.
                        using var quiet = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                        quiet.CancelAfter(TimeSpan.FromSeconds(45));
                        int n;
                        try { n = await input.ReadAsync(buffer, quiet.Token); }
                        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new IOException("The connection went quiet."); }
                        if (n == 0)
                            break;
                        await output.WriteAsync(buffer.AsMemory(0, n), cancel);
                        have += n;
                        attempt = 1;
                        progress(have);
                    }
                    if (file.Size > 0 && have < file.Size)
                        throw new IOException("The connection was closed early.");
                    break;
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException && attempt < 6 && !IsDiskFull(ex))
                {
                    await Task.Delay(TimeSpan.FromSeconds(attempt * 2), cancel);
                }
            }
        }
        if (file.Sha256.Length == 64)
        {
            checking();
            string hash;
            await using (var read = new FileStream(partial, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
                hash = Convert.ToHexString(await SHA256.HashDataAsync(read, cancel));
            if (!hash.Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(partial);
                throw new InvalidOperationException("The downloaded file was damaged, so it was thrown away. Try again.");
            }
        }
        File.Move(partial, target, overwrite: true);
    }

    static bool IsDiskFull(Exception ex) => (ex.HResult & 0xFFFF) is 112 or 39;

    // What deleting a model would take away. Reads only.
    public static Task<(LocalModel Model, ModelTrash.Plan Plan)> PlanDelete(string id) => Task.Run(() =>
    {
        var own = Own();
        if (own.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) is { } mine)
        {
            var files = new List<string> { mine.Path, CardPath(mine.Path) };
            if (mine.Projector.Length > 0 && !own.Any(m => m != mine && m.Projector.Equals(mine.Projector, StringComparison.OrdinalIgnoreCase)))
                files.Add(mine.Projector);
            return (mine, ModelTrash.For(files));
        }
        var model = Ollama().FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("This model is no longer on this PC.");
        return (model, ModelTrash.For(ModelTrash.OllamaFiles(OllamaDir, model.Manifest)));
    });

    // Moves it to the Recycle Bin. forGood only when the bin is too small and the user agreed to that.
    public static async Task Delete(LocalModel model, ModelTrash.Plan plan, bool forGood, IntPtr window)
    {
        if (_running == model.Path)
        {
            if (InUse)
                throw new InvalidOperationException("A chat is using this model right now. Stop that chat first.");
            await Task.Run(Stop);
        }
        await Task.Run(() =>
        {
            if (forGood)
                foreach (var file in plan.Files)
                    File.Delete(file);
            else
                ModelTrash.Recycle(plan.Files, window);
            // An empty folder of a model this app downloaded.
            var folder = Path.GetDirectoryName(model.Path)!;
            if (!model.FromOllama && !folder.Equals(ModelsDir, StringComparison.OrdinalIgnoreCase) && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                Directory.Delete(folder);
        });
    }

    // ---------------------------------------------------------------- run

    // Loads the model (or keeps it when it is already loaded) and returns the address the agent talks to.
    public static async Task<LocalEndpoint> Start(string id, string label, Action<string> status, CancellationToken cancel)
    {
        if (!Present)
            throw new InvalidOperationException("The part that runs models on this PC is missing from the app folder. Install the app again.");
        var model = (await List()).FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("This model is no longer on this PC. Choose another one in the model list.");
        await Gate.WaitAsync(cancel);
        try
        {
            var context = ContextFor(model);
            if (_process is { HasExited: false } && _running == model.Path)
                return Endpoint(model, label, context);
            if (InUse)
                throw new InvalidOperationException("Another chat is using " + Loaded + " on your PC, and only one model fits at a time. Use the same model here, pick a cloud model, or wait until that chat is done.");
            Stop();
            status("Loading " + label + " into memory…");
            Note = "";
            var free = Hardware.Vram - Hardware.VramInUse();
            var need = model.Size * 1.03 + context * model.Info.PerToken + 400_000_000;
            if (Hardware.Vram > 0 && free < Hardware.Vram && need > free && Hardware.Rate(model.Size) == Fit.Fast)
                Note = label + " will be slow right now: it needs about " + HuggingFace.Gb((long)need) + " on the graphics card and only " + HuggingFace.Gb(Math.Max(free, 1))
                    + " is free. Close games or other AI programs, or pick a smaller model.";
            var port = FreePort();
            _key = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            var psi = new ProcessStartInfo(EnginePath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                // Not the app folder: an update has to be able to replace that.
                WorkingDirectory = UiSettings.DirectoryPath,
            };
            foreach (var a in new[] { "-m", model.Path, "--host", "127.0.0.1", "--port", port.ToString(), "-c", context.ToString(), "-np", "1", "--jinja", "--no-webui", "-ctk", "q8_0", "-ctv", "q8_0", "--sleep-idle-seconds", "900" })
                psi.ArgumentList.Add(a);
            if (model.Projector.Length > 0)
            {
                psi.ArgumentList.Add("--mmproj");
                psi.ArgumentList.Add(model.Projector);
            }
            // The key keeps web pages and other programs on this PC from using the model. Not on the command line, where anyone can read it.
            psi.Environment["LLAMA_API_KEY"] = _key;
            // Without this, part of the model lands in slow shared memory on some cards: 3 tokens a second instead of 39 in our test.
            psi.Environment["GGML_VK_DISABLE_HOST_VISIBLE_VIDMEM"] = "1";
            var log = new Queue<string>();
            void Keep(object _, DataReceivedEventArgs e)
            {
                if (e.Data == null) return;
                lock (log)
                {
                    log.Enqueue(e.Data);
                    if (log.Count > 200) log.Dequeue();
                }
            }
            var p = new Process { StartInfo = psi };
            p.ErrorDataReceived += Keep;
            p.OutputDataReceived += Keep;
            p.Start();
            EndWithApp(p);
            p.BeginErrorReadLine();
            p.BeginOutputReadLine();
            _process = p;
            _running = model.Path;
            _baseUrl = "http://127.0.0.1:" + port;
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                var clock = Stopwatch.StartNew();
                while (true)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (p.HasExited)
                    {
                        string[] lines;
                        lock (log) lines = log.ToArray();
                        ProblemLog.Write("local_engine", id, "", string.Join("\n", lines.TakeLast(25)));
                        throw new InvalidOperationException(Explain(lines));
                    }
                    try
                    {
                        using var res = await http.GetAsync(_baseUrl + "/health", cancel);
                        if (res.IsSuccessStatusCode)
                        {
                            Loaded = label;
                            Changed?.Invoke();
                            return Endpoint(model, label, context);
                        }
                    }
                    catch (HttpRequestException) { }
                    catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { }
                    if (clock.Elapsed > TimeSpan.FromMinutes(6))
                        throw new InvalidOperationException("The model took too long to load. Try a smaller one.");
                    await Task.Delay(250, cancel);
                }
            }
            catch
            {
                Stop();
                throw;
            }
        }
        finally
        {
            Gate.Release();
        }
    }

    static string Note { get; set; } = "";

    // Something worth telling the user about the model that was just started. Said once, not with every message.
    public static string TakeNote()
    {
        var note = Note;
        Note = "";
        return note;
    }

    static LocalEndpoint Endpoint(LocalModel m, string label, int context) => new()
    {
        Id = "ollama",      // the name saved chats and settings have always used for "a model on this PC"
        Name = label,
        BaseUrl = _baseUrl + "/v1",
        ApiKey = _key,
        Model = m.Id,
        ContextLength = context,
    };

    static string Explain(string[] lines)
    {
        var all = string.Join("\n", lines);
        if (all.Contains("unknown model architecture", StringComparison.OrdinalIgnoreCase))
            return "This model is of a kind the app cannot run yet. Pick another one.";
        if (all.Contains("out of memory", StringComparison.OrdinalIgnoreCase) || all.Contains("failed to allocate", StringComparison.OrdinalIgnoreCase)
            || all.Contains("unable to allocate", StringComparison.OrdinalIgnoreCase) || all.Contains("OutOfDeviceMemory", StringComparison.OrdinalIgnoreCase))
            return "There is not enough free memory for this model right now. Close other programs, or pick a smaller model.";
        var error = lines.LastOrDefault(l => l.Contains("error", StringComparison.OrdinalIgnoreCase));
        return "The model could not be started." + (error != null ? " " + error.Trim() : "");
    }

    public static void Stop()
    {
        var p = _process;
        _process = null;
        _running = "";
        var was = Loaded;
        Loaded = "";
        if (was.Length > 0)
            Changed?.Invoke();
        if (p == null)
            return;
        try
        {
            if (!p.HasExited)
            {
                p.Kill(entireProcessTree: true);
                p.WaitForExit(3000);
            }
        }
        catch (Exception) { }
        p.Dispose();
    }

    static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    // ---------------------------------------------------------------- the engine never outlives the app, even after a crash

    static void EndWithApp(Process p)
    {
        try
        {
            if (_job == IntPtr.Zero)
            {
                _job = CreateJobObject(IntPtr.Zero, null);
                var limits = new ExtendedLimits { Basic = new BasicLimits { LimitFlags = 0x2000 } };   // end everything in the job when the app ends
                SetInformationJobObject(_job, 9, ref limits, Marshal.SizeOf<ExtendedLimits>());
            }
            AssignProcessToJobObject(_job, p.Handle);
        }
        catch (Exception) { }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BasicLimits
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimits
    {
        public BasicLimits Basic;
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr attributes, string? name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref ExtendedLimits info, int size);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
}
