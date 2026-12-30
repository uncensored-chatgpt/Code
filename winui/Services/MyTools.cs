using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NoFilterGPT.Code.Services;

// Mini-tools the user made with Code. Each is a project folder with a tool.json in it, and stays on this PC.
//   simple:  tool.html has a function run({ text, image }). It runs in a hidden page inside the app, so nothing has to be installed.
//   page:    tool.html is a whole page of its own, shown under Mini-tools.
//   program: any language. Gets JSON on its input, prints JSON.
//   service: a web address that gets the same JSON.
// All but programs can be shared with others, see SharedTools.
public static class MyTools
{
    public sealed record Tool(string Folder, string Id, string Name, string About, string Input, string Kind, string Start, string Url, string Problem, string Author = "", string Example = "", string How = "")
    {
        public bool Shared => SharedTools.Is(Folder);     // from another user: it runs locked in
        public bool Page => Kind == "page";
        public bool Runs => Start.Length > 0;       // starts a program on this PC
        public string Where => Kind switch { "program" => "Runs on your PC: " + Start, "service" => "Runs at " + Url, _ => Shared ? "Runs on your PC, inside the app. It has no internet and cannot see your files." : "Runs on your PC, inside the app." };
    }

    static UiSettings _settings = new();
    public static void Use(UiSettings settings) => _settings = settings;

    public static string IdOf(string folder) =>
        "my-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(folder).TrimEnd('\\').ToLowerInvariant())))[..12].ToLowerInvariant();
    public static bool Has(string folder) => _settings.MyTools.Any(f => f.Equals(folder, StringComparison.OrdinalIgnoreCase));

    // A folder that is gone (deleted, or on a drive that is not there) is only left out, not forgotten.
    public static List<Tool> All() => _settings.MyTools.ToList().Where(Directory.Exists).Select(Read).ToList();

    public static Tool Read(string folder)
    {
        // A shared tool stays a page inside the app, whatever its files say.
        var shared = SharedTools.Is(folder);
        var id = shared ? Path.GetFileName(folder.TrimEnd('\\')) : IdOf(folder);
        var name = Path.GetFileName(folder.TrimEnd('\\')).Replace('-', ' ');
        Tool Bad(string why) => new(folder, id, name, why, "both", "simple", "", "", why);
        try
        {
            var file = new FileInfo(Path.Combine(folder, "tool.json"));
            if (!file.Exists)
                return Bad("tool.json is missing.");
            if (file.Length > 100_000)
                return Bad("tool.json is too big.");
            using var doc = JsonDocument.Parse(File.ReadAllText(file.FullName), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            string S(string key, int most) => doc.RootElement.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? Short(v.GetString()!.ReplaceLineEndings(" ").Trim(), most) : "";
            var kind = S("kind", 20).ToLowerInvariant();
            if (shared ? kind != "page" : kind is not ("page" or "program" or "service"))
                kind = "simple";
            var input = S("input", 20).ToLowerInvariant();
            if (input is not ("text" or "picture"))
                input = "both";
            string start = kind is "program" or "service" ? S("start", 1000) : "", url = kind == "service" ? S("url", 500) : "";
            var problem = kind switch
            {
                "program" => start.Length == 0 ? "tool.json does not say how to start it." : "",
                "service" => Uri.TryCreate(url, UriKind.Absolute, out var at) && (at.Scheme == "https" || at.Scheme == "http" && at.IsLoopback) ? "" : "tool.json needs an address that starts with https:// or http://localhost.",
                _ => File.Exists(Path.Combine(folder, "tool.html")) ? "" : "tool.html is missing.",
            };
            return new(folder, id, S("name", 60) is { Length: > 0 } given ? given : name, S("about", 300), input, kind, start, url, problem, S("author", 40), S("example", 200), S("how", 600));
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { return Bad("tool.json has a mistake in it."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Bad("tool.json could not be opened."); }
    }

    static string Short(string s, int most) => s.Length > most ? s[..most] : s;

    public static void Forget(string folder)
    {
        _settings.MyTools.RemoveAll(f => f.Equals(folder, StringComparison.OrdinalIgnoreCase));
        _settings.ToolStarts.Remove(folder);
        _settings.AgentTools.Remove(IdOf(folder));
        _settings.Save();
    }

    // The user said yes to this very command for this tool. Another command asks again.
    public static bool MayStart(Tool tool) => !tool.Runs || _settings.ToolStarts.TryGetValue(tool.Folder, out var yes) && yes == tool.Start;
    public static void AllowStart(Tool tool)
    {
        _settings.ToolStarts[tool.Folder] = tool.Start;
        _settings.Save();
    }

    // Still what every new tool starts from: Code has not built it yet.
    public static bool Untouched(Tool tool)
    {
        try
        {
            return tool.Kind switch
            {
                "program" or "service" => tool.Start.Length == 0,
                _ => File.Exists(Path.Combine(tool.Folder, "tool.html")) && File.ReadAllText(Path.Combine(tool.Folder, "tool.html")).Contains(Starter, StringComparison.Ordinal),
            };
        }
        catch (Exception) { return false; }
    }

    const string Starter = "<!-- example: replace all of this -->";

    // The picture for its card: thumb.svg from Code, or one the user chose. The newest counts.
    public static string? Thumb(string folder)
    {
        try { return new[] { "thumb.svg", "thumb.png", "thumb.jpg", "thumb.webp" }.Select(f => Path.Combine(folder, f)).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault(); }
        catch (Exception) { return null; }
    }

    // What the user changed about its card. Everything else in tool.json stays.
    public static void Card(string folder, string name, string about, string author, string example, MiniTools.Picture? thumb)
    {
        var file = Path.Combine(folder, "tool.json");
        var json = JsonNode.Parse(File.ReadAllText(file), null, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip })!.AsObject();
        if (name.Trim().Length > 0)
            json["name"] = name.Trim();
        (json["about"], json["author"], json["example"]) = (about.Trim(), author.Trim(), example.Trim());
        if (thumb != null)
            File.WriteAllBytes(Path.Combine(folder, "thumb" + thumb.Ext), thumb.Bytes);
        File.WriteAllText(file, json.ToJsonString(Pretty) + "\n");
    }
    static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // ------------------------------------------------------------------ a new one

    public sealed record Wish(string What, string Kind = "simple", string Name = "", string Input = "", string Look = "", string Language = "", string More = "");

    // Fills the folder with a small tool that already works and the rules, and gives back the message for Code.
    public static string Create(string folder, Wish wish)
    {
        Directory.CreateDirectory(folder);
        var name = wish.Name.Trim().Length > 0 ? wish.Name.Trim() : FirstWords(wish.What);
        var json = new JsonObject
        {
            ["name"] = Short(name, 60), ["about"] = Short(wish.What.ReplaceLineEndings(" ").Trim(), 120), ["input"] = wish.Input.Length > 0 ? wish.Input : "both", ["kind"] = wish.Kind,
        };
        if (wish.Kind is "program" or "service")
            json["start"] = "";
        if (wish.Kind == "service")
            json["url"] = "http://localhost:8765/run";
        void Put(string file, string text) => File.WriteAllText(Path.Combine(folder, file), text.ReplaceLineEndings("\n"));
        Put("tool.json", json.ToJsonString(Pretty) + "\n");
        Put("HOW-IT-WORKS.md", Rules(wish.Kind) + "\n");
        if (wish.Kind is "simple" or "page")
        {
            Put("try.js", Kit("try.js"));
            Put("tool.html", (wish.Kind == "simple" ? SimplePage : OwnPage) + "\n");
        }
        if (!Has(folder))
        {
            _settings.MyTools.Add(folder);
            _settings.Save();
        }

        var ask = new StringBuilder("Build my own mini-tool: ").Append(wish.What.Trim());
        void Add(string label, string text)
        {
            if (text.Trim().Length > 0)
                ask.Append('\n').Append(label).Append(": ").Append(text.Trim());
        }
        Add("Name", wish.Name);
        Add("What goes in", wish.Input switch { "text" => "text", "picture" => "a picture", "both" => "text, a picture or both", _ => "" });
        Add("How it should look", wish.Look);
        Add("Language", wish.Language);
        Add("Also", wish.More);
        return ask.Append("\n\nRead HOW-IT-WORKS.md first and keep to it. Fill in tool.json, build the tool, then try it and fix what is wrong.").ToString();
    }

    static string FirstWords(string what)
    {
        var name = string.Join(' ', what.ReplaceLineEndings(" ").Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(5)).Trim('.', ',', '!', '?', ':', ';');
        return name.Length == 0 ? "My tool" : char.ToUpper(name[0]) + name[1..];
    }

    public static string Kit(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", "ToolKit", file));

    const string SimplePage = """
        <!doctype html>
        <meta charset="utf-8">
        <title>My tool</title>
        <script src="try.js"></script>
        <!-- example: replace all of this -->
        <script>
        async function run({ text, image }) {
          return { text: "You wrote: " + text };
        }
        </script>
        """;

    const string OwnPage = """
        <!doctype html>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width">
        <title>My tool</title>
        <script src="try.js"></script>
        <!-- example: replace all of this -->
        <body style="font-family:Segoe UI,sans-serif;background:#111;color:#eee;padding:24px">
          <h1>My tool</h1>
          <button onclick="tool.result({ text: 'It works' })">Try me</button>
        </body>
        """;

    const string About = """
        # How this mini-tool works

        This folder is one mini-tool of the NoFilterGPT Code app. The user finds it in the app under Mini-tools, "Made by you".

        ## tool.json

        - `name`: short, two or three words, says what it does
        - `about`: one short sentence for the user
        - `input`: `"text"`, `"picture"` or `"both"`. What the user is asked for. With `"both"` one of them can be missing.
        - `example`: what the user could say in the chat to use it, for example `"Turn the picture I attached into pixel art"`
        - `author`: only when the user says who made it

        ## thumb.svg

        The picture on its card in the catalog: 640 by 360, bold and simple, showing what the tool does. Use plain shapes, paths and gradients with attributes. No text, no `<style>`, no filters, no scripts.

        """;

    public static string Rules(string kind) => About + kind switch
    {
        "page" => """
            - `kind`: keep `"page"`

            ## tool.html

            The whole tool is this page, with its own design. The app shows it in a window of about 900 by 700, which can be narrower.
            It must work without internet and without installing anything: put CSS and JavaScript in the page or in files beside it, and no build step.
            Keep `<script src="try.js"></script>` as the first script and do not change try.js. It gives the page:

            - `await tool.ask(text, image)`: asks the AI that the user chose in the app and gives back its answer as text. `image` is optional: a data URL, canvas or Blob. Use this for anything that needs understanding, writing or looking at a picture.
            - `await tool.analyze(image, question)`: reads a picture with the app's own Analyze tool and gives back text. It uses the daily picture readings of the user, and the chosen AI when those are used up. Best for plain descriptions and reading text off a picture.
            - `tool.result({ text, image })`: call it when something is finished. The app then shows buttons to copy it, save it or use it in Code.

            Never use alert, confirm or prompt. Show errors on the page in plain words.

            ## Try it

            Open tool.html in the preview and use it like a person would. There, `tool.ask` gives a fixed test answer and `tool.result` shows the result under the page.
            """,
        "program" => """
            - `kind`: keep `"program"`
            - `start`: the command that runs it, from this folder, for example `python tool.py` or `node tool.js`. First check that the language is installed on this PC. If it is not, use one that is.

            ## The program

            It starts anew for every use, gets one JSON object on its standard input, and prints one JSON object as its last line of output.

            - In: `{ "text": "...", "image": "data:image/png;base64,..." }`. `image` is null when there is none.
            - Out: `{ "text": "..." }` or `{ "image": "data:image/png;base64,..." }` or both, or `{ "error": "what went wrong, in plain words" }`

            Read and write UTF-8. It has five minutes. Other lines of output are allowed before the last one.
            Install what it needs into this folder (for Python a `.venv` here, and use it in `start`), not into the whole system.

            ## Try it

            Write a file test-input.json and run the start command with it, for example `cmd /c "python tool.py < test-input.json"`. Try it without a picture and with a wrong one too.
            """,
        "service" => """
            - `kind`: keep `"service"`
            - `url`: where it answers. On this PC `http://localhost:PORT/run`; once it is online, its https address.
            - `start`: the command that starts the server, from this folder, for example `python server.py`. The app runs it when the tool is used and stops it when the app closes. Leave it empty once the service is online.

            ## The service

            The app sends a POST with JSON: `{ "id": "...", "user": "...", "text": "...", "image": "data:image/png;base64,..." }`. Only what the user added is in it.
            Answer within 90 seconds with JSON: `{ "text": "..." }` or `{ "image": "data:image/png;base64,..." }` or both, or `{ "error": "what went wrong, in plain words" }`.
            Listen on 127.0.0.1 only while it runs on this PC. Install what it needs into this folder, not into the whole system.

            When it is online and others use it through NoFilterGPT, each call is signed. Compare the header `X-NoFilterGPT-Signature` with
            HMAC-SHA256(secret, `X-NoFilterGPT-Time` + "." + body) written as hex, and turn down calls that do not match or are older than five minutes. Read the secret from the environment variable `NOFILTERGPT_SECRET`; when it is not set, skip the check.

            ## Try it

            Commands here must finish by themselves, so test with one script that starts the server, sends a few requests and stops it again.
            """,
        _ => """
            - `kind`: keep `"simple"`

            ## tool.html

            The app shows the boxes for text and picture, a Run button and the result. This page only does the work, in one function. The user never sees the page:

            ```js
            async function run({ text, image }) {
              // text: what the user typed ("" when nothing). image: a data URL, or null.
              return { text: "..." };                 // or { image: canvas }, or both
            }
            ```

            - `image` in the answer can be a canvas, a Blob or a data URL.
            - When something is missing or wrong: `throw new Error("Plain words for the user")`.
            - `await tool.ask(text, image)` asks the AI that the user chose in the app and gives back its answer as text. Use it for anything that needs understanding, writing or looking at a picture. `image` is optional.
            - `await tool.analyze(image, question)`: reads a picture with the app's own Analyze tool and gives back text. It uses the daily picture readings of the user, and the chosen AI when those are used up. Best for plain descriptions and reading text off a picture.
            - It must work without internet and without installing anything. Use canvas for pictures. Put libraries as files in this folder. No build step.
            - Draw no page of your own, and never use alert, confirm or prompt.
            - Keep `<script src="try.js"></script>` as the first script and do not change try.js.

            ## Try it

            Open tool.html in the preview. try.js draws a test page there: type in `#try-text`, click `#try-sample` for a test picture, click `#try-run`, and read `#try-result`. `tool.ask` gives a fixed test answer there.
            """,
    };
}
