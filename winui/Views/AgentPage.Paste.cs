using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Views;

// Big pasted text. A text box slows down with it and at some size draws nothing at all, so it becomes a card above the box:
// a file in the project's attachments folder, like every other attachment. The model still gets to read all of it.
public sealed partial class AgentPage
{
    const int LongText = 4000, ManyLines = 60, MostTyped = 20000;
    const string PastedName = "pasted-text-";
    const string PasteMarker = "\n\n[Pasted text ";      // from here on a message is only for the model, see StripEnv

    static bool IsPasted(string path) => Path.GetFileName(path).StartsWith(PastedName, StringComparison.Ordinal) && path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) && File.Exists(path);

    static int Lines(string text) => text.AsSpan().Count('\n') + 1;

    static bool IsLong(string text) => text.Length > LongText || Lines(text) > ManyLines;

    public void AddPasted(string text)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n').Trim('\n');
        var dir = Path.Combine(Workspace, "attachments");
        Directory.CreateDirectory(dir);
        var path = Unique(Path.Combine(dir, PastedName + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt"));
        File.WriteAllText(path, text);
        _attachments.Add(path);
        RenderAttachments();
    }

    // Whatever way a very long text got into the box (dropped, dictated, an old draft), it moves out of it.
    bool _moving;
    void KeepBoxSmall()
    {
        if (_moving || Prompt.Text.Length <= MostTyped)
            return;
        _moving = true;
        try
        {
            AddPasted(Prompt.Text);
            Prompt.Text = "";
        }
        catch (Exception ex) { ShowBanner("Could not keep that text: " + ex.Message, InfoBarSeverity.Error); }
        finally { _moving = false; }
    }

    static string About(string path)
    {
        try
        {
            var text = File.ReadAllText(path);
            var lines = Lines(text);
            return lines > 1 ? lines.ToString("N0") + " lines" : text.Length.ToString("N0") + " characters";
        }
        catch (Exception) { return ""; }
    }

    static string Glance(string path)
    {
        try
        {
            using var file = new StreamReader(path);
            var start = new char[600];
            var n = file.ReadBlock(start, 0, start.Length);
            return new string(start, 0, n) + (n == start.Length ? "\u2026" : "") + "\n\nClick to open it";
        }
        catch (Exception) { return "Click to open it"; }
    }

    static void OpenPasted(string path)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception) { }
    }

    // The pasted text itself, for the model only. What would fill more than a quarter of its memory it reads from the file, in parts.
    string PastedFor(List<string> paths)
    {
        var all = new System.Text.StringBuilder();
        var room = Math.Min(40000, Math.Max(8192, _context) * 3 / 4);
        foreach (var path in paths.Where(IsPasted))
        {
            string text;
            try { text = File.ReadAllText(path); }
            catch (IOException) { continue; }
            var name = Path.GetRelativePath(Workspace, path).Replace('\\', '/');
            if (text.Length <= room)
            {
                room -= text.Length;
                all.Append(PasteMarker).Append("from the user, also saved as ").Append(name).Append("]\n").Append(text).Append("\n[End of the pasted text]");
            }
            else
                all.Append(PasteMarker).Append("from the user is in ").Append(name).Append(": ").Append(Lines(text)).Append(" lines, ").Append(text.Length)
                    .Append(" characters, too long to show here. Read it in parts with read_file (offset and limit), or search in it with run_command. Very long single lines are cut by read_file; use run_command for those.]");
        }
        return all.ToString();
    }

    static string ShortTitle(string text)
    {
        var note = text.IndexOf("\n\n[Attached", StringComparison.Ordinal);
        if (note > 0)
            text = text[..note];
        text = string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));     // a chat takes one line in the list
        return text.Length > 60 ? text[..60] : text;
    }

    // For reading: "With it: pasted text, logo.png" in place of the line with paths that is meant for the model.
    static string NiceNote(string text)
    {
        const string start = "[Attached in the project folder: ";
        var at = text.LastIndexOf(start, StringComparison.Ordinal);
        if (at < 0 || !text.EndsWith(']'))
            return text;
        var names = text[(at + start.Length)..^1].Split(", ").Select(n => n.TrimEnd('/').Split('/')[^1]).Select(n => n.StartsWith(PastedName, StringComparison.Ordinal) ? "pasted text" : n);
        return text[..at] + "With it: " + string.Join(", ", names);
    }

    // "[Attached in the project folder: attachments/a.txt, b.png]" back to the files that are still there.
    List<string> AttachedIn(string note)
    {
        const string start = "[Attached in the project folder: ";
        var at = note.IndexOf(start, StringComparison.Ordinal);
        var end = at < 0 ? -1 : note.IndexOf(']', at);
        if (end < 0)
            return [];
        return note[(at + start.Length)..end].Split(", ").Select(n => Path.GetFullPath(Path.Combine(Workspace, n.TrimEnd('/'))))
            .Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
    }
}
