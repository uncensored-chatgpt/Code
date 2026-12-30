using System.IO;
using System.Text.Json;

namespace NoFilterGPT.Code.Services;

// One line per thing that went wrong during a run: failed edits, repeated calls, empty model turns,
// blocked commands, page errors. The point is to fix causes in bulk from this file instead of
// one screenshot at a time. Files: %LOCALAPPDATA%\NoFilterGPT Code\logs\problems-YYYY-MM-DD.jsonl
public static class ProblemLog
{
    static readonly object Gate = new();

    public static string Folder => Path.Combine(UiSettings.DirectoryPath, "logs");

    public static void Write(string kind, string model, string workspace, string detail)
    {
        try
        {
            if (detail.Length > 700)
                detail = detail[..700] + "…";
            var line = JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["time"] = DateTime.Now.ToString("s"),
                ["kind"] = kind,
                ["model"] = model,
                ["workspace"] = workspace,
                ["detail"] = detail,
            }, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            lock (Gate)
            {
                Directory.CreateDirectory(Folder);
                File.AppendAllText(Path.Combine(Folder, "problems-" + DateTime.Now.ToString("yyyy-MM-dd") + ".jsonl"), line + Environment.NewLine);
            }
        }
        catch (Exception)
        {
            // Logging must never break a run.
        }
    }
}
