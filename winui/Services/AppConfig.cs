using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NoFilterGPT.Code.Models;

namespace NoFilterGPT.Code.Services;

// config.json (saved endpoints and their keys) and the model lists, read and written by the app itself.
// This used to go through the old helper program (nofiltergpt-code.exe); the app no longer starts it.
public static class AppConfig
{
    static readonly JsonDocumentOptions Loose = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    static string DataFile => Path.Combine(UiSettings.DirectoryPath, "config.json");

    // NOFILTERGPT_CONFIG, then the app's data folder, then next to the app or up the tree (a build run from the source folder).
    public static string? FindPath()
    {
        var env = Environment.GetEnvironmentVariable("NOFILTERGPT_CONFIG");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env))
            return Path.GetFullPath(env);
        if (File.Exists(DataFile))
            return DataFile;
        return FindNearApp();
    }

    static string? FindNearApp()
    {
        var dir = Path.GetFullPath(AppContext.BaseDirectory);
        for (var i = 0; i < 5 && !string.IsNullOrEmpty(dir); i++)
        {
            var candidate = Path.Combine(dir, "config.json");
            if (File.Exists(candidate))
                return candidate;
            dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar)) ?? "";
        }
        return null;
    }

    // Called once when the app starts. The settings live in the data folder so an installed copy and an update
    // both find them. A config.json from the source folder is copied there the first time; a fresh install starts
    // from config.example.json (our two endpoints, no keys).
    public static string EnsurePath()
    {
        var env = Environment.GetEnvironmentVariable("NOFILTERGPT_CONFIG");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env))
            return Path.GetFullPath(env);
        if (File.Exists(DataFile))
            return DataFile;
        var isolated = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NOFILTERGPT_DATA"));
        var near = FindNearApp();
        if (near != null && isolated)
            return near;    // a test run: read the project's settings, never copy keys into a throwaway folder
        Directory.CreateDirectory(UiSettings.DirectoryPath);
        if (near != null)
        {
            File.Copy(near, DataFile);
            var dotenv = Path.Combine(Path.GetDirectoryName(near)!, ".env");
            var target = Path.Combine(UiSettings.DirectoryPath, ".env");
            if (File.Exists(dotenv) && !File.Exists(target))
                File.Copy(dotenv, target);
            return DataFile;
        }
        var example = Path.Combine(AppContext.BaseDirectory, "config.example.json");
        if (File.Exists(example))
            File.Copy(example, DataFile);
        else
            File.WriteAllText(DataFile, """
            {
              "ollama_url": "http://127.0.0.1:11434",
              "endpoints": [],
              "chat": { "default_room": "code", "display_name": "" }
            }
            """);
        return DataFile;
    }

    // Values from the .env file next to config.json, then the process environment for names not in the file.
    public static string Env(string name)
    {
        try
        {
            var path = FindPath();
            var file = path == null ? null : Path.Combine(Path.GetDirectoryName(path)!, ".env");
            if (file != null && File.Exists(file))
                foreach (var line in File.ReadAllLines(file))
                {
                    var eq = line.IndexOf('=');
                    if (eq <= 0 || line.TrimStart().StartsWith('#'))
                        continue;
                    if (line[..eq].Trim() == name)
                    {
                        var value = line[(eq + 1)..].Trim().Trim('"');
                        if (value.Length > 0)
                            return value;
                    }
                }
        }
        catch (Exception) { }
        return Environment.GetEnvironmentVariable(name) ?? "";
    }

    static JsonObject ReadRaw()
    {
        var path = FindPath();
        return path == null ? new JsonObject() : Read(path);
    }

    public const string Retired = "medgemma2";      // no longer offered
    // Not in the model list. It reads pictures for the other models (the "vision" setting).
    public const string Hidden = "gemma4-uncensored";
    public const string Mistral = "mistral-5-nano";      // paid from the account's balance
    public const string First = "qwen4-abliterated";     // the Ghost Model, in every version

    // The settings file as it is, plus models of ours that came after it was made: it is only written once, at the first start.
    public static JsonObject Read(string path)
    {
        var raw = JsonNode.Parse(File.ReadAllText(path), documentOptions: Loose) as JsonObject ?? new JsonObject();
        if (raw["endpoints"] is JsonArray list)
        {
            foreach (var gone in list.Where(e => Account.IsOurs(Str(e, "base_url")) && Str(e, "model") == Retired).ToList())
                list.Remove(gone);
            var ours = list.Where(e => Account.IsOurs(Str(e, "base_url"))).ToList();
            var at = ours.Count == 0 ? 0 : list.IndexOf(ours[^1]) + 1;
            foreach (var (model, name, room, tools) in Account.Sold.Where(p => p.Name.Length > 0).Select(p => (p.Model, p.Name, p.Context, p.Tools))
                .Append((Mistral, "Mistral 5 Nano", 262144, true)).DistinctBy(p => p.Item1))
                if (ours.Count > 0 && ours.All(e => Str(e, "model") != model))
                    list.Insert(at++, new JsonObject
                    {
                        ["id"] = "cdn-" + model,
                        ["name"] = name,
                        ["base_url"] = Str(ours[0], "base_url"),
                        ["api_key"] = Str(ours[0], "api_key"),      // a key saved for our server works for all of ours
                        ["model"] = model,
                        ["context_length"] = room,
                        ["json_tools"] = !tools,
                    });
        }
        return raw;
    }

    static string Str(JsonNode? node, string key)
    {
        try { return node?[key]?.GetValue<string>() ?? ""; }
        catch (Exception) { return ""; }
    }

    // What the settings window and the model list need. Keys are never included, only whether one is saved.
    public static PublicConfig Public()
    {
        var raw = ReadRaw();
        var cfg = raw.Deserialize<PublicConfig>(JsonOpts.Read) ?? new PublicConfig();
        if (raw["endpoints"] is JsonArray list)
            foreach (var node in list)
            {
                var ep = cfg.Endpoints.FirstOrDefault(e => e.Id == Str(node, "id"));
                if (ep != null)
                    ep.KeySet = Str(node, "api_key").Length > 0;
            }
        cfg.Vision.KeySet = Str(raw["vision"], "api_key").Length > 0;

        string account = Env("CLOUDFLARE_ACCOUNT_ID"), token = Env("CLOUDFLARE_API_TOKEN");
        if (token.Length == 0)
            token = Env("NOFILTERGPT_CF_API_TOKEN");
        cfg.Cloudflare.AccountFromEnv = account.Length > 0;
        cfg.Cloudflare.TokenFromEnv = token.Length > 0;
        if (account.Length > 0)
            cfg.Cloudflare.AccountId = account;
        cfg.Cloudflare.TokenSet = token.Length > 0 || Str(raw["cloudflare"], "api_token").Length > 0;

        string worker = Env("NFG_WORKER_URL"), secret = Env("NFG_ROOM_SECRET"), room = Env("NFG_ROOM"), name = Env("NFG_DISPLAY_NAME");
        cfg.Chat.WorkerFromEnv = worker.Length > 0;
        cfg.Chat.SecretFromEnv = secret.Length > 0;
        cfg.Chat.RoomFromEnv = room.Length > 0;
        cfg.Chat.NameFromEnv = name.Length > 0;
        if (worker.Length > 0) cfg.Chat.WorkerUrl = worker;
        if (room.Length > 0) cfg.Chat.DefaultRoom = room;
        if (name.Length > 0) cfg.Chat.DisplayName = name;
        cfg.Chat.SecretSet = secret.Length > 0 || Str(raw["chat"], "room_secret").Length > 0;

        cfg.Realtime.AppFromEnv = cfg.Realtime.AppIdSet = Env("REALTIME_APP_ID").Length > 0;
        cfg.Realtime.TokenFromEnv = cfg.Realtime.TokenSet = Env("REALTIME_API_TOKEN").Length > 0;
        return cfg;
    }

    // The team chat room's secret, for the Chat page.
    public static string ChatSecret()
    {
        var secret = Env("NFG_ROOM_SECRET");
        return secret.Length > 0 ? secret : Str(ReadRaw()["chat"], "room_secret");
    }

    // Saves what the settings window sent. A key left empty there means "keep the one already saved".
    public static void Save(string json)
    {
        var path = EnsurePath();
        var old = ReadRaw();
        var incoming = JsonNode.Parse(json) as JsonObject ?? throw new InvalidOperationException("The settings were not valid JSON.");

        if (incoming["endpoints"] is JsonArray endpoints)
            foreach (var ep in endpoints)
            {
                if (ep is not JsonObject o || Str(o, "api_key").Length > 0)
                    continue;
                var before = (old["endpoints"] as JsonArray)?.FirstOrDefault(e => Str(e, "id") == Str(o, "id"));
                o["api_key"] = Str(before, "api_key");
            }
        Keep(incoming, old, "vision", "api_key");
        Keep(incoming, old, "cloudflare", "api_token");
        Keep(incoming, old, "chat", "room_secret");

        // Anything the settings window does not know about stays as it was.
        foreach (var pair in incoming.ToList())
        {
            incoming.Remove(pair.Key);
            old[pair.Key] = pair.Value;
        }
        if (File.Exists(path))
            File.Copy(path, path + ".bak", overwrite: true);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, old.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, path, overwrite: true);
    }

    static void Keep(JsonObject incoming, JsonObject old, string section, string key)
    {
        if (incoming[section] is JsonObject o && Str(o, key).Length == 0)
            o[key] = Str(old[section], key);
    }

    // Text models on Cloudflare Workers AI, when an account id and token are saved.
    public static async Task<List<ModelRow>> CloudflareModels(CancellationToken cancel = default)
    {
        var raw = ReadRaw();
        var account = Env("CLOUDFLARE_ACCOUNT_ID");
        if (account.Length == 0) account = Str(raw["cloudflare"], "account_id");
        var token = Env("CLOUDFLARE_API_TOKEN");
        if (token.Length == 0) token = Env("NOFILTERGPT_CF_API_TOKEN");
        if (token.Length == 0) token = Str(raw["cloudflare"], "api_token");
        var rows = new List<ModelRow>();
        if (account.Length == 0 || token.Length == 0)
            return rows;
        using var http = Offline.Client(TimeSpan.FromSeconds(15));
        using var req = new HttpRequestMessage(HttpMethod.Get,
            "https://api.cloudflare.com/client/v4/accounts/" + Uri.EscapeDataString(account) + "/ai/models/search?task=Text%20Generation&per_page=100");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var res = await http.SendAsync(req, cancel);
        if (!res.IsSuccessStatusCode)
            return rows;
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(cancel));
        if (doc.RootElement.TryGetProperty("result", out var result) && result.ValueKind == JsonValueKind.Array)
            foreach (var m in result.EnumerateArray())
            {
                var name = m.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                if (name.Length > 0)
                    rows.Add(new ModelRow { Id = name, Name = name.Split('/').Last() });
            }
        return rows;
    }

    // The readable part of an error body from a model server.
    public static string ExtractError(string body, int status)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("error", out var err))
            {
                if (err.ValueKind == JsonValueKind.String && err.GetString() is { Length: > 0 } s)
                    return s;
                if (err.ValueKind == JsonValueKind.Object && err.TryGetProperty("message", out var msg) && msg.GetString() is { Length: > 0 } m)
                    return m;
            }
        }
        catch (JsonException) { }
        var trimmed = body.Trim();
        return trimmed.Length == 0 ? "HTTP " + status : trimmed;
    }
}
