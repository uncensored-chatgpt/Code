using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NoFilterGPT.Code.Services;

// Tools made in the app that people share. They travel as a zip of web files and run inside the buyer's app, where they get
// no internet, no programs and no files (see ToolRunner). What is in the zip is never trusted: tool.json of a shared tool
// can say what it wants, it stays a page. Whether a tool is a shared one is told by its folder alone.
public static partial class SharedTools
{
    const int MostFiles = 200, MostPacked = 1_400_000, MostUnpacked = 20_000_000;
    const string Slip = "got.json";     // what the server said about it. Written by us, never taken from a zip.

    static readonly Dictionary<string, string> Kinds = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8", [".js"] = "text/javascript; charset=utf-8", [".mjs"] = "text/javascript; charset=utf-8", [".css"] = "text/css; charset=utf-8",
        [".json"] = "application/json", [".csv"] = "text/csv", [".svg"] = "image/svg+xml", [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".webp"] = "image/webp",
        [".gif"] = "image/gif", [".wasm"] = "application/wasm", [".woff"] = "font/woff", [".woff2"] = "font/woff2", [".ttf"] = "font/ttf", [".otf"] = "font/otf",
        [".mp3"] = "audio/mpeg", [".wav"] = "audio/wav", [".ogg"] = "audio/ogg", [".glb"] = "model/gltf-binary",
    };
    public static string Mime(string path) => Kinds.GetValueOrDefault(Path.GetExtension(path), "application/octet-stream");

    static string Root => Path.Combine(UiSettings.DirectoryPath, "shared-tools");
    public static string Folder(string id) => IsId(id) ? Path.Combine(Root, id) : throw new MiniTools.Refused("This tool cannot be opened.");
    static bool IsId(string id) => Id().IsMatch(id);
    [GeneratedRegex("^[a-z0-9]{8,40}$")] private static partial Regex Id();

    public static bool Is(string folder) => Path.GetFullPath(folder).StartsWith(Path.GetFullPath(Root) + "\\", StringComparison.OrdinalIgnoreCase);

    // The version that is on this PC (0: none), and whether its maker said it asks the AI.
    public static (int Version, bool UsesAi) Got(string folder)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, Slip)));
            return (doc.RootElement.GetProperty("version").GetInt32(), doc.RootElement.GetProperty("uses_ai").GetBoolean());
        }
        catch (Exception) { return (0, false); }
    }

    // What Code may use without asking the server for the files first.
    public static MyTools.Tool? Installed(MiniTools.Service s)
    {
        if (!s.Shared || !IsId(s.Id) || Got(Folder(s.Id)).Version == 0)
            return null;
        var tool = Named(s);
        return tool.Problem.Length == 0 ? tool : null;
    }

    // Name, words and what goes in come from the catalog, where they were approved, not from the files.
    static MyTools.Tool Named(MiniTools.Service s) =>
        MyTools.Read(Folder(s.Id)) with { Name = s.Name, About = s.About, Input = s.Input, Author = s.Author, Example = s.Example };

    static readonly SemaphoreSlim One = new(1, 1);

    // Loads its files when they are not there yet, or when there is a newer version.
    public static async Task<MyTools.Tool> Ready(MiniTools.Service s, bool trying = false, CancellationToken cancel = default)
    {
        var folder = Folder(s.Id);
        await One.WaitAsync(cancel);
        try
        {
            var got = Got(folder);
            if (trying || got.Version != s.Version || got.UsesAi != s.UsesAi)
            {
                try
                {
                    var zip = await MiniTools.Files(s.Id, cancel);
                    await Task.Run(() => Unpack(zip, folder, s.Version, s.UsesAi), cancel);
                }
                catch (MiniTools.Refused) when (got.Version > 0 && !trying) { }     // no connection: the version that is here still works
            }
        }
        finally { One.Release(); }
        var tool = Named(s);
        return tool.Problem.Length == 0 ? tool : throw new MiniTools.Refused("This tool is damaged and cannot be opened. You can report it to us.");
    }

    public static void Unpack(byte[] zip, string folder, int version, bool usesAi)
    {
        var fresh = folder + ".new";
        if (Directory.Exists(fresh))
            Directory.Delete(fresh, true);
        Directory.CreateDirectory(fresh);
        try
        {
            using var pack = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            if (pack.Entries.Count > MostFiles)
                throw new InvalidDataException();
            var left = (long)MostUnpacked;
            var root = Path.GetFullPath(fresh) + "\\";
            foreach (var entry in pack.Entries)
            {
                if (entry.FullName.EndsWith('/'))
                    continue;
                var name = entry.FullName.Replace('/', '\\');
                // Only plain relative names of web files. No drives, streams, or ways out of the folder.
                if (name.Length > 160 || name.Contains(':') || name.Split('\\').Any(p => p.Length == 0 || p.TrimEnd('.', ' ') != p || p.StartsWith('.')) || !Kinds.ContainsKey(Path.GetExtension(name))
                    || name.Equals(Slip, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                var to = Path.GetFullPath(Path.Combine(fresh, name));
                if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                using var from = entry.Open();
                using var into = new FileStream(to, FileMode.CreateNew);
                var part = new byte[65536];
                int n;
                while ((n = from.Read(part)) > 0)
                {
                    if ((left -= n) < 0)        // counted while unpacking: the size a zip claims can be a lie
                        throw new InvalidDataException();
                    into.Write(part, 0, n);
                }
            }
            File.WriteAllText(Path.Combine(fresh, Slip), JsonSerializer.Serialize(new { version, uses_ai = usesAi }));
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
            Directory.Move(fresh, folder);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            try { Directory.Delete(fresh, true); } catch (Exception) { }
            throw new MiniTools.Refused(ex is InvalidDataException ? "This tool is damaged and cannot be opened. You can report it to us." : "The tool could not be saved on your PC: " + ex.Message);
        }
    }

    // ------------------------------------------------------------------ sharing one

    public sealed record Pack(string Zip, List<string> Files, long Size, bool UsesAi, string Online, string Problem);

    // Everything the tool needs and nothing else: web files only, without what Code and other programs keep in the folder.
    public static Pack Collect(string folder)
    {
        var files = new List<string>();
        void Walk(DirectoryInfo at)
        {
            foreach (var entry in at.EnumerateFileSystemInfos().OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (files.Count > MostFiles || entry.Name.StartsWith('.') || (entry.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) != 0)
                    continue;
                if (entry is DirectoryInfo sub)
                {
                    if (sub.Name is not ("node_modules" or "mini-tools" or "test" or "tests" or "bin" or "obj"))
                        Walk(sub);
                }
                else if (Kinds.ContainsKey(entry.Extension) && !Protected.Is(folder, entry.FullName) && !entry.Name.StartsWith("test-", StringComparison.OrdinalIgnoreCase) && !(at.FullName.TrimEnd('\\').Equals(folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
                    && (entry.Name.StartsWith("thumb.", StringComparison.OrdinalIgnoreCase) || entry.Name.Equals(Slip, StringComparison.OrdinalIgnoreCase)
                        || entry.Name is "package.json" or "package-lock.json" or "tsconfig.json")))
                    files.Add(Path.GetRelativePath(folder, entry.FullName));
            }
        }
        bool asks = false;
        var online = "";
        long size = 0;
        using var made = new MemoryStream();
        try
        {
            Walk(new DirectoryInfo(folder));
            if (files.Count > MostFiles)
                return new("", files, 0, false, "", "This tool has more than " + MostFiles + " files. Please make it smaller first.");
            using (var pack = new ZipArchive(made, ZipArchiveMode.Create, leaveOpen: true))
                foreach (var file in files)
                {
                    var bytes = File.ReadAllBytes(Path.Combine(folder, file));
                    if ((size += bytes.Length) > MostUnpacked)
                        return new("", files, size, false, "", TooBig);
                    using (var into = pack.CreateEntry(file.Replace('\\', '/'), CompressionLevel.SmallestSize).Open())
                        into.Write(bytes);
                    if (Path.GetFileName(file).Equals("try.js", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(file).ToLowerInvariant() is not (".html" or ".js" or ".mjs" or ".css"))
                        continue;
                    var text = Encoding.UTF8.GetString(bytes);
                    asks |= Asks().IsMatch(text);
                    if (online.Length == 0 && Online().Match(text) is { Success: true } there)
                        online = file + ": " + (there.Value.Length > 90 ? there.Value[..90] + "\u2026" : there.Value);
                }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return new("", files, size, false, "", "The files could not be read: " + ex.Message); }
        return made.Length > MostPacked ? new("", files, size, asks, online, TooBig) : new(Convert.ToBase64String(made.ToArray()), files, size, asks, online, "");
    }
    const string TooBig = "This tool is too big to share. All its files together can be about 1.4 MB, packed. Smaller pictures help most.";

    [GeneratedRegex(@"\b(ask|analyze)\s*\(|\btool\s*(\?\.)?\[|\{[^{}]*\b(ask|analyze)\b[^{}]*\}\s*=\s*(window\.)?tool\b")] private static partial Regex Asks();
    // Something that would need the internet. An address in plain text, or the name of an SVG, is fine.
    [GeneratedRegex(@"(<(script|img|iframe|audio|video|source|link)\b[^>]*\b(src|href)\s*=\s*[""']?(https?:)?//[^""'\s>]+)|(\bfetch\s*\(\s*[""'`]https?://[^""'`]+)|(\b(import|from)\s*\(?\s*[""']https?://[^""']+)|(@import\s+(url\()?\s*[""']?https?://[^""')]+)|(url\(\s*[""']?https?://[^""')]+)|(new\s+(WebSocket|EventSource)\b)", RegexOptions.IgnoreCase)]
    private static partial Regex Online();

    // For the reviewer, who looks at the code before others get the tool.
    public static List<(string Name, string Text)> Texts(string folder) => !Directory.Exists(folder) ? [] :
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(f => (Name: Path.GetRelativePath(folder, f), File: f)).OrderBy(f => f.Name == "tool.html" ? "" : f.Name, StringComparer.OrdinalIgnoreCase)
            .Select(f => (f.Name, Path.GetExtension(f.Name).ToLowerInvariant() is ".html" or ".js" or ".mjs" or ".css" or ".json" or ".svg" or ".csv" ? Short(File.ReadAllText(f.File)) : "(" + new FileInfo(f.File).Length / 1024 + " KB, no text)")).ToList();
    static string Short(string text) => text.Length > 200_000 ? text[..200_000] + "\n\u2026 (" + text.Length + " characters in all)" : text;
}
