using System.Text.Json;
using System.Text.Json.Serialization;

namespace NoFilterGPT.Code.Models;

public sealed class PublicConfig
{
    [JsonPropertyName("listen")] public string Listen { get; set; } = "";
    [JsonPropertyName("data_dir")] public string DataDir { get; set; } = "";
    [JsonPropertyName("ollama_url")] public string OllamaUrl { get; set; } = "";
    [JsonPropertyName("max_steps")] public int MaxSteps { get; set; } = 25;
    [JsonPropertyName("auto_approve")] public bool AutoApprove { get; set; }
    [JsonPropertyName("endpoints")] public List<EndpointInfo> Endpoints { get; set; } = [];
    [JsonPropertyName("vision")] public VisionInfo Vision { get; set; } = new();
    [JsonPropertyName("cloudflare")] public CloudflareInfo Cloudflare { get; set; } = new();
    [JsonPropertyName("chat")] public ChatInfo Chat { get; set; } = new();
    [JsonPropertyName("realtime")] public RealtimeInfo Realtime { get; set; } = new();
    [JsonPropertyName("proxy")] public ProxyConfigInfo Proxy { get; set; } = new();
    [JsonPropertyName("demo")] public bool Demo { get; set; }
}

public sealed class EndpointInfo
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("base_url")] public string BaseUrl { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("context_length")] public int ContextLength { get; set; }
    [JsonPropertyName("price_per_mtok_in")] public double PriceIn { get; set; }
    [JsonPropertyName("price_per_mtok_out")] public double PriceOut { get; set; }
    [JsonPropertyName("json_tools")] public bool JsonTools { get; set; }
    [JsonPropertyName("key_set")] public bool KeySet { get; set; }
}

public sealed class VisionInfo
{
    [JsonPropertyName("provider")] public string Provider { get; set; } = "";
    [JsonPropertyName("base_url")] public string BaseUrl { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("context_length")] public int ContextLength { get; set; }
    [JsonPropertyName("key_set")] public bool KeySet { get; set; }
}

public sealed class CloudflareInfo
{
    [JsonPropertyName("account_id")] public string AccountId { get; set; } = "";
    [JsonPropertyName("token_set")] public bool TokenSet { get; set; }
    [JsonPropertyName("account_from_env")] public bool AccountFromEnv { get; set; }
    [JsonPropertyName("token_from_env")] public bool TokenFromEnv { get; set; }
}

public sealed class ChatInfo
{
    [JsonPropertyName("worker_url")] public string WorkerUrl { get; set; } = "";
    [JsonPropertyName("secret_set")] public bool SecretSet { get; set; }
    [JsonPropertyName("default_room")] public string DefaultRoom { get; set; } = "code";
    [JsonPropertyName("display_name")] public string DisplayName { get; set; } = "";
    [JsonPropertyName("worker_from_env")] public bool WorkerFromEnv { get; set; }
    [JsonPropertyName("secret_from_env")] public bool SecretFromEnv { get; set; }
    [JsonPropertyName("room_from_env")] public bool RoomFromEnv { get; set; }
    [JsonPropertyName("name_from_env")] public bool NameFromEnv { get; set; }
}

public sealed class RealtimeInfo
{
    [JsonPropertyName("app_id_set")] public bool AppIdSet { get; set; }
    [JsonPropertyName("token_set")] public bool TokenSet { get; set; }
    [JsonPropertyName("app_from_env")] public bool AppFromEnv { get; set; }
    [JsonPropertyName("token_from_env")] public bool TokenFromEnv { get; set; }
}

public sealed class ProxyConfigInfo
{
    [JsonPropertyName("fresh_minutes")] public int FreshMinutes { get; set; }
    [JsonPropertyName("check_batch")] public int CheckBatch { get; set; }
    [JsonPropertyName("cooldown_minutes")] public int CooldownMinutes { get; set; }
    [JsonPropertyName("sources")] public List<SourceInfo> Sources { get; set; } = [];
    [JsonPropertyName("worker_configured")] public bool WorkerConfigured { get; set; }
}

public sealed class SourceInfo
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("protocol")] public string Protocol { get; set; } = "";
}

public sealed class ModelChoice
{
    public string Label { get; init; } = "";
    public string Provider { get; init; } = "ollama";
    public string Model { get; init; } = "";
    public string EndpointId { get; init; } = "";
    public int ContextLength { get; init; }
    // It can look at images, so screenshots and attached pictures are sent to it.
    public bool Vision { get; init; }
    // For the badges in the model list. Null = nobody says, so no badge is shown.
    public bool? Sees { get; init; }
    public bool? Tools { get; init; }
    // "35B", "4.0B · 2.7 GB"
    public string Size { get; init; } = "";
    // File size of a model on this PC, for the Fast/Slow badge. 0 = not a local file.
    public long FileSize { get; init; }
    // Why a model cannot be used right now: "" = it can, "signin", "subscribe", "offline", or "off" (nobody offers it at the moment).
    public string Locked { get; init; } = "";
    public bool IsHeader { get; init; }
    // For a heading: how the models under it are paid, and which look it gets (ours, paid, pc or other).
    public string Terms { get; init; } = "";
    public string Look { get; init; } = "other";
    public bool Ours { get; init; }
    // A server the owner runs on this PC or their own network, not a cloud.
    public bool Near { get; init; }
    public bool JsonTools { get; init; }
    // Costs money on top of the subscription, so it is only used when somebody picks it.
    public bool Paid => Ours && (Model == Services.AppConfig.Mistral || Services.Account.Price(Model) != null);
    public string Note => !Paid ? ""
        : Services.Account.Price(Model) is not { } p ? "Paid from your balance."
        : p.Off ? "Not available right now. It comes back by itself."
        : Price + " A small task costs " + SmallTask(p) + "." + (p.Free ? " Your account is not charged." : "");
    // "$0.22 per million tokens in, $0.62 out."
    public string Price => Services.Account.Price(Model) is { Off: false } p ? Dollars(p.In) + " per million tokens in, " + Dollars(p.Out) + " out." : "";
    // Measured with the app: about 10,000 tokens read and 1,000 written.
    static string SmallTask(Services.Account.Paid p) => Math.Round((p.In * 10_000 + p.Out * 1_000) / 10_000, 1) switch
    {
        < 1 => "less than 1 cent",
        < 1.5 => "about 1 cent",
        var cents => "about " + Math.Round(cents) + " cents",
    };
    static string Dollars(double d) => "$" + d.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
}

public sealed class ModelGroup
{
    [JsonPropertyName("task")] public string Task { get; set; } = "";
    [JsonPropertyName("models")] public List<ModelRow> Models { get; set; } = [];
}

public sealed class ModelRow
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("task")] public string Task { get; set; } = "";
    [JsonPropertyName("context_length")] public int ContextLength { get; set; }
}

public sealed class ModelListResponse
{
    [JsonPropertyName("groups")] public List<ModelGroup> Groups { get; set; } = [];
}

public sealed class SessionInfo
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("workspace")] public string Workspace { get; set; } = "";
    [JsonPropertyName("provider")] public string Provider { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("endpoint_id")] public string EndpointId { get; set; } = "";
    [JsonPropertyName("context_length")] public int ContextLength { get; set; }
    [JsonPropertyName("max_steps")] public int MaxSteps { get; set; }
    [JsonPropertyName("auto_approve")] public bool AutoApprove { get; set; }
    [JsonPropertyName("prefer_proxy")] public bool PreferProxy { get; set; }
    // Up to 1.4.29 the chat's count was "total_tokens". It counted the whole chat again at every step, so it is not carried over.
    [JsonPropertyName("used_tokens")] public int TotalTokens { get; set; }
    [JsonPropertyName("last_prompt")] public int LastPrompt { get; set; }       // how full the chat's memory was
    [JsonPropertyName("cost_usd")] public double CostUsd { get; set; }
    [JsonPropertyName("cost_known")] public bool CostKnown { get; set; }
}

public sealed class ToolCallInfo
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("arguments")] public JsonElement Arguments { get; set; }
}

public sealed class ChatMessage
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("role")] public string Role { get; set; } = "";
    [JsonPropertyName("content")] public string Content { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("tool_call_id")] public string ToolCallId { get; set; } = "";
    [JsonPropertyName("tool_calls")] public List<ToolCallInfo>? ToolCalls { get; set; }
    [JsonIgnore] public string Diff { get; set; } = "";
    [JsonPropertyName("total_tokens")] public int TotalTokens { get; set; }
    [JsonPropertyName("estimated")] public bool Estimated { get; set; }
    [JsonPropertyName("model")] public string Model { get; set; } = "";
}

public sealed class SessionDetail
{
    [JsonPropertyName("session")] public SessionInfo Session { get; set; } = new();
    [JsonPropertyName("messages")] public List<ChatMessage> Messages { get; set; } = [];
}

public sealed class RunRequest
{
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("provider")] public string Provider { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("endpoint_id")] public string EndpointId { get; set; } = "";
    [JsonPropertyName("max_steps")] public int MaxSteps { get; set; } = 25;
    [JsonPropertyName("auto_approve")] public bool AutoApprove { get; set; }
    [JsonPropertyName("prefer_proxy")] public bool PreferProxy { get; set; }
    [JsonPropertyName("workspace")] public string Workspace { get; set; } = "";
    // Base64 images. The engine describes them with the vision model and hands the text to the coding model.
    [JsonPropertyName("images")] public List<ImagePart> Images { get; set; } = [];
}

public sealed class ImagePart
{
    [JsonPropertyName("mime")] public string Mime { get; set; } = "image/png";
    [JsonPropertyName("data")] public string Data { get; set; } = "";
}

public sealed class SessionCreate
{
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("workspace")] public string Workspace { get; set; } = "";
    [JsonPropertyName("provider")] public string Provider { get; set; } = "ollama";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("endpoint_id")] public string EndpointId { get; set; } = "";
    [JsonPropertyName("max_steps")] public int MaxSteps { get; set; } = 25;
    [JsonPropertyName("auto_approve")] public bool AutoApprove { get; set; }
    [JsonPropertyName("prefer_proxy")] public bool PreferProxy { get; set; }
}

public sealed class SseEvent
{
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("step")] public int Step { get; set; }
    [JsonPropertyName("max_steps")] public int MaxSteps { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("args")] public JsonElement Args { get; set; }
    [JsonPropertyName("tool_id")] public string ToolId { get; set; } = "";
    [JsonPropertyName("output")] public string Output { get; set; } = "";
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("error")] public string Error { get; set; } = "";
    [JsonPropertyName("approval_id")] public string ApprovalId { get; set; } = "";
    [JsonPropertyName("command")] public string Command { get; set; } = "";
    [JsonPropertyName("reason")] public string Reason { get; set; } = "";
    [JsonPropertyName("summary")] public string Summary { get; set; } = "";
    [JsonPropertyName("prompt")] public int Prompt { get; set; }
    [JsonPropertyName("completion")] public int Completion { get; set; }
    [JsonPropertyName("total")] public int Total { get; set; }
    [JsonPropertyName("estimated")] public bool Estimated { get; set; }
    [JsonPropertyName("session_total")] public int SessionTotal { get; set; }
    [JsonPropertyName("run_total")] public int RunTotal { get; set; }
    [JsonPropertyName("context_length")] public int ContextLength { get; set; }
    [JsonPropertyName("cost_usd")] public double CostUsd { get; set; }
    [JsonPropertyName("run_cost")] public double RunCost { get; set; }
    [JsonPropertyName("cost_known")] public bool CostKnown { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("message")] public ChatMessage? Message { get; set; }
    [JsonPropertyName("diff")] public string Diff { get; set; } = "";
}

public sealed class ProxyRow
{
    [JsonPropertyName("host")] public string Host { get; set; } = "";
    [JsonPropertyName("port")] public int Port { get; set; }
    [JsonPropertyName("protocol")] public string Protocol { get; set; } = "";
    [JsonPropertyName("anonymity")] public string Anonymity { get; set; } = "";
    [JsonPropertyName("country")] public string Country { get; set; } = "";
    [JsonPropertyName("latency_ms")] public int LatencyMs { get; set; }
    [JsonPropertyName("exit_ip")] public string ExitIp { get; set; } = "";
    [JsonPropertyName("score")] public int Score { get; set; }
}

public sealed class ProxyListResponse
{
    [JsonPropertyName("proxies")] public List<ProxyRow> Proxies { get; set; } = [];
}

public sealed class ProxyStats
{
    [JsonPropertyName("total")] public int Total { get; set; }
    [JsonPropertyName("live")] public int Live { get; set; }
    [JsonPropertyName("dead")] public int Dead { get; set; }
    [JsonPropertyName("blacklisted")] public int Blacklisted { get; set; }
    [JsonPropertyName("checking")] public bool Checking { get; set; }
    [JsonPropertyName("checked_run")] public int CheckedRun { get; set; }
    [JsonPropertyName("fresh_minutes")] public int FreshMinutes { get; set; }
    [JsonPropertyName("direct_ip")] public string DirectIp { get; set; } = "";
    [JsonPropertyName("last_error")] public string LastError { get; set; } = "";
    [JsonPropertyName("note")] public string Note { get; set; } = "";
}

public sealed class RoomPerson
{
    [JsonPropertyName("uid")] public string Uid { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
}

public sealed class RoomMessage
{
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("error")] public string Error { get; set; } = "";
    [JsonPropertyName("final")] public bool Final { get; set; }
    [JsonPropertyName("id")] public long Id { get; set; }
    [JsonPropertyName("uid")] public string Uid { get; set; } = "";
    [JsonPropertyName("t")] public long Time { get; set; }
    [JsonPropertyName("you")] public RoomPerson? You { get; set; }
    [JsonPropertyName("users")] public List<RoomPerson>? Users { get; set; }
    [JsonPropertyName("messages")] public List<RoomMessage>? Messages { get; set; }
    [JsonPropertyName("gif")] public RoomGif? Gif { get; set; }
    [JsonPropertyName("reactions")] public List<RoomFeeling>? Reactions { get; set; }
    // An answer to a search for GIFs
    [JsonPropertyName("q")] public string Search { get; set; } = "";
    [JsonPropertyName("offset")] public int Offset { get; set; }
    [JsonPropertyName("items")] public List<RoomGif>? Items { get; set; }
}

public sealed class RoomGif
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("w")] public double Width { get; set; }
    [JsonPropertyName("h")] public double Height { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; } = "";
}

public sealed class RoomFeeling
{
    [JsonPropertyName("e")] public string Emoji { get; set; } = "";
    [JsonPropertyName("u")] public List<string> Who { get; set; } = [];
}

public sealed class ApiError
{
    [JsonPropertyName("error")] public string Error { get; set; } = "";
}
