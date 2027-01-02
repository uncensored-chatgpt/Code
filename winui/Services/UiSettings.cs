using System.IO;
using System.Text.Json;

namespace NoFilterGPT.Code.Services;

public sealed class UiSettings
{
    public string Workspace { get; set; } = "";
    // Defaults point at the NoFilterGPT machine. The picker falls back to the first usable model if this endpoint is not saved.
    public string Provider { get; set; } = "openai";
    public string Model { get; set; } = "qwen4-abliterated";
    public string EndpointId { get; set; } = "cdn-qwen4-abliterated";
    // 0 = no limit: the run ends when the model is done (or you press Stop).
    public int MaxSteps { get; set; }
    public int SettingsVersion { get; set; }
    // The date of the terms of use they agreed to, and when they did (Views/TermsDialog). Empty = not yet.
    public string TermsAgreed { get; set; } = "";
    // After the agent edits a web page, show it the rendered result and the page errors, and let it fix what is wrong.
    public bool SelfCheck { get; set; } = true;
    // The user's own proxy for proxied fetches, tried before the free pool. Stored as typed, in this settings file.
    public string OwnProxy { get; set; } = "";
    // When the chosen model stops answering, carry on with our other model instead of failing the run.
    public bool Fallback { get; set; } = true;
    public bool AutoApprove { get; set; }
    // The agent may fetch a page through a proxy when it asks for one. Ordinary fetches still go out directly.
    public bool PreferProxy { get; set; } = true;
    // Mini-tools the agent may use by itself, by id. Switched on one by one on the Mini-tools page.
    public List<string> AgentTools { get; set; } = [];
    // Folders of the mini-tools they made with Code, and the start command they allowed for each.
    public List<string> MyTools { get; set; } = [];
    public Dictionary<string, string> ToolStarts { get; set; } = [];
    // Folder of an own tool and its number in the catalog, so the next version replaces it there.
    public Dictionary<string, string> SharedAs { get; set; } = [];
    // Mini-tools they marked with the heart, and when they last opened each one (for "Recently used"). On this PC only.
    public List<string> Favourites { get; set; } = [];
    public Dictionary<string, DateTime> ToolUsedAt { get; set; } = [];
    // Only models and tools on this PC (Services/Offline). OnlineModel = "provider|endpoint|model" to go back to afterwards.
    public bool Offline { get; set; }
    public string OnlineModel { get; set; } = "";
    // They chose to run a model on their own PC once, so Get models is in the top bar.
    public bool RunLocal { get; set; }
    // The last "almost used up" warning, "2026-12-18|80", so it comes once and not after every message.
    public string UsageWarned { get; set; } = "";
    public bool ExtraWarned { get; set; }
    public string DisplayName { get; set; } = "";
    public string Room { get; set; } = "code";
    // The public chat: joined when the app opens, unless the user went offline.
    public bool ChatOnline { get; set; } = true;
    public string ChatRoom { get; set; } = "lobby";
    public string ChatName { get; set; } = "";
    public string ChatToken { get; set; } = "";
    // The agent may open pages in its own browser beside the chat, and whether that browser always goes through proxies.
    public bool AgentBrowser { get; set; } = true;
    public bool BrowserProxy { get; set; }
    // How much of the room beside the chat the preview takes, once its edge was dragged. 0 = automatic.
    public double PreviewShare { get; set; }
    // The list of changed files above the message box is folded to one line. Null = not chosen: only in a low window.
    public bool? ChangesFolded { get; set; }
    // Where the preview's own window was: "x,y,width,height".
    public string PreviewWindow { get; set; } = "";

    // NOFILTERGPT_DATA points the app at another data folder; the test set uses it so test chats never show up in yours.
    public static string DirectoryPath =>
        Environment.GetEnvironmentVariable("NOFILTERGPT_DATA") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NoFilterGPT Code");

    static string FilePath => Path.Combine(DirectoryPath, "ui-settings.json");

    public static string DefaultWorkspace()
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var path = Path.Combine(docs, "NoFilterGPT Code", "workspace");
        Directory.CreateDirectory(path);
        return path;
    }

    public static UiSettings Load()
    {
        UiSettings settings;
        try
        {
            if (File.Exists(FilePath))
            {
                var raw = File.ReadAllText(FilePath);
                settings = JsonSerializer.Deserialize<UiSettings>(raw, JsonOpts.Read) ?? new UiSettings();
            }
            else
            {
                settings = new UiSettings();
            }
        }
        catch
        {
            settings = new UiSettings();
        }
        if (settings.SettingsVersion < 2)
        {
            // Older builds saved a 25/50 step cap. The cap is gone by default now.
            settings.MaxSteps = 0;
            settings.SettingsVersion = 2;
        }
        if (settings.SettingsVersion < 3)
        {
            // Proxies used to be off until switched on. They are on from now; anyone can still turn them off.
            settings.PreferProxy = true;
            settings.SettingsVersion = 3;
        }
        if (settings.MaxSteps < 0)
            settings.MaxSteps = 0;
        if (string.IsNullOrWhiteSpace(settings.Room))
            settings.Room = "code";
        if (string.IsNullOrWhiteSpace(settings.Workspace) || !Directory.Exists(settings.Workspace))
            settings.Workspace = DefaultWorkspace();
        else
            Directory.CreateDirectory(settings.Workspace);
        return settings;
    }

    public void Save()
    {
        Directory.CreateDirectory(DirectoryPath);
        var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(FilePath, json);
    }
}
