using System.IO;
using System.Text.Json;

namespace NoFilterGPT.Code.Services;

// Undo for a run. The first time a run is about to change a file, the file as it was is copied aside
// (or noted as "did not exist"). Restoring puts every touched file back and removes the ones the run created.
// Only files changed through the agent's file tools are covered; what a shell command changes is not.
// The fingerprint of every file as the run left it is kept as well. A file that looks different when undo is pressed was
// changed by somebody else since, and is only put back when the person says so.
public sealed class Checkpoint
{
    sealed class Entry
    {
        public string Path { get; set; } = "";     // relative to the workspace
        public bool Existed { get; set; }
        public string Blob { get; set; } = "";     // file name under the checkpoint folder
        public string After { get; set; } = "";    // fingerprint of the file as the run left it; "" = not known (older versions)
        public bool Mixed { get; set; }            // somebody edited it between two changes of the same run
        public bool Kept { get; set; }             // undo left it alone, because it was edited afterwards
    }

    sealed class Manifest
    {
        public string Workspace { get; set; } = "";
        public string Title { get; set; } = "";
        public List<Entry> Entries { get; set; } = [];
    }

    readonly object _gate = new();
    readonly Manifest _manifest;
    readonly string _dir;

    static string Root(string sessionId) => System.IO.Path.Combine(UiSettings.DirectoryPath, "checkpoints", sessionId);

    Checkpoint(string dir, Manifest manifest)
    {
        _dir = dir;
        _manifest = manifest;
    }

    public string Title => _manifest.Title;
    // Sortable name of this run's snapshot folder. Stored on the user message that started the run.
    public string Id => System.IO.Path.GetFileName(_dir);

    const string Gone = "-";
    static string Print(string path)
    {
        try
        {
            if (!File.Exists(path))
                return Gone;
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file));
        }
        catch (Exception) { return ""; }       // cannot be read right now: not known
    }

    // The checkpoints of a chat from this one on, newest first.
    static List<Checkpoint> Since(string sessionId, string id)
    {
        var found = new List<Checkpoint>();
        var root = Root(sessionId);
        if (!Directory.Exists(root) || id.Length == 0)
            return found;
        foreach (var dir in Directory.GetDirectories(root).Where(d => string.CompareOrdinal(System.IO.Path.GetFileName(d), id) >= 0).OrderByDescending(d => d, StringComparer.Ordinal))
            try
            {
                if (File.Exists(System.IO.Path.Combine(dir, "manifest.json")) && JsonSerializer.Deserialize<Manifest>(File.ReadAllText(System.IO.Path.Combine(dir, "manifest.json"))) is { } manifest)
                    found.Add(new Checkpoint(dir, manifest));
            }
            catch (Exception) { }
        return found;
    }

    // The files that were edited after the agent was done with them, so undoing would throw those edits away.
    // Goes through the runs the way undoing does: what one run is put back to is what the run before it must have left.
    static List<string> Edited(IEnumerable<Checkpoint> newestFirst)
    {
        var now = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var edited = new List<string>();
        foreach (var run in newestFirst)
            foreach (var entry in run._manifest.Entries)
            {
                var full = System.IO.Path.GetFullPath(System.IO.Path.Combine(run._manifest.Workspace, entry.Path));
                if (!now.TryGetValue(full, out var looks))
                    looks = Print(full);
                if (run.Changed(entry, looks))
                {
                    var name = entry.Path.Replace('\\', '/');
                    if (!edited.Contains(name, StringComparer.OrdinalIgnoreCase))
                        edited.Add(name);
                }
                now[full] = entry.Existed ? Print(System.IO.Path.Combine(run._dir, entry.Blob)) : Gone;
            }
        return edited;
    }

    // A file that is gone loses nothing when it comes back; one with other words in it does.
    bool Changed(Entry entry, string looks) =>
        entry.Kept || looks.Length > 0 && looks != Gone && (entry.Mixed || entry.After.Length > 0 && looks != entry.After)
        && looks != (entry.Existed ? Print(System.IO.Path.Combine(_dir, entry.Blob)) : Gone);      // put back by hand already

    public List<string> EditedSince() { lock (_gate) return Edited([this]); }
    public static List<string> EditedSince(string sessionId, string id) => Edited(Since(sessionId, id));

    // Undoes this run and every later run of the chat, newest first. Used when an earlier message is edited and re-sent.
    public static List<string> RestoreFrom(string sessionId, string id, bool keepEdited)
    {
        var done = new List<string>();
        try
        {
            var root = Root(sessionId);
            if (!Directory.Exists(root) || id.Length == 0)
                return done;
            var later = new List<Checkpoint>();
            foreach (var dir in Directory.GetDirectories(root).Where(d => string.CompareOrdinal(System.IO.Path.GetFileName(d), id) >= 0).OrderByDescending(d => d, StringComparer.Ordinal))
            {
                var file = System.IO.Path.Combine(dir, "manifest.json");
                if (!File.Exists(file))
                {
                    try { Directory.Delete(dir, recursive: true); } catch (Exception) { }
                    continue;
                }
                var manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(file));
                if (manifest == null)
                    continue;
                var run = new Checkpoint(dir, manifest);
                done.AddRange(run.Restore(keepEdited));
                foreach (var newer in later)
                    newer.Forget(run._back);
                later.Add(run);
            }
        }
        catch (Exception) { }
        return done.Distinct().ToList();
    }
    public int Count { get { lock (_gate) return _manifest.Entries.Count; } }

    public static Checkpoint Begin(string sessionId, string workspace, string title)
    {
        var dir = System.IO.Path.Combine(Root(sessionId), DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"));
        return new Checkpoint(dir, new Manifest { Workspace = System.IO.Path.GetFullPath(workspace), Title = title });
    }

    // Call before changing a file.
    public void Track(string fullPath)
    {
        try
        {
            lock (_gate)
            {
                var rel = System.IO.Path.GetRelativePath(_manifest.Workspace, fullPath);
                _open.Add(rel);
                if (_manifest.Entries.FirstOrDefault(e => string.Equals(e.Path, rel, StringComparison.OrdinalIgnoreCase)) is { } known)
                {
                    known.Mixed |= known.After.Length > 0 && Print(fullPath) is { Length: > 0 } looks && looks != Gone && looks != known.After;
                    return;
                }
                var entry = new Entry { Path = rel, Existed = File.Exists(fullPath) };
                Directory.CreateDirectory(_dir);
                if (entry.Existed)
                {
                    entry.Blob = _manifest.Entries.Count + ".bak";
                    File.Copy(fullPath, System.IO.Path.Combine(_dir, entry.Blob), overwrite: true);
                }
                _manifest.Entries.Add(entry);
                Write();
            }
        }
        catch (Exception)
        {
            // A file that cannot be copied aside is simply not covered by undo.
        }
    }

    readonly HashSet<string> _open = new(StringComparer.OrdinalIgnoreCase);     // tracked during the tool call that is going on

    void Write() => File.WriteAllText(System.IO.Path.Combine(_dir, "manifest.json"), JsonSerializer.Serialize(_manifest));

    // Before a tool runs: the files that still look the way the run left them. Its command may change those as well (a formatter,
    // a build), and that is the run's own work. A file somebody edited meanwhile is not on the list and stays marked as edited.
    public void Opens(bool command)
    {
        try
        {
            lock (_gate)
            {
                _open.Clear();
                foreach (var entry in _manifest.Entries.Where(e => command && e.After.Length > 0 && Print(System.IO.Path.Combine(_manifest.Workspace, e.Path)) == e.After))
                    _open.Add(entry.Path);
            }
        }
        catch (Exception) { }
    }

    // After it: this is how the run left them.
    public void Settles()
    {
        try
        {
            lock (_gate)
            {
                var changed = false;
                foreach (var entry in _manifest.Entries.Where(e => _open.Contains(e.Path)))
                    if (Print(System.IO.Path.Combine(_manifest.Workspace, entry.Path)) is { Length: > 0 } looks && looks != entry.After)
                        (entry.After, changed) = (looks, true);
                _open.Clear();
                if (changed)
                    Write();
            }
        }
        catch (Exception) { }
    }

    // Every file this chat has changed, with the copy from before its first change (null: there was no such file).
    public static List<(string Path, string? Copy)> FirstCopies(string sessionId)
    {
        var first = new Dictionary<string, (string, string?)>(StringComparer.OrdinalIgnoreCase);
        var root = Root(sessionId);
        if (!Directory.Exists(root))
            return [];
        foreach (var dir in Directory.GetDirectories(root).OrderBy(d => d, StringComparer.Ordinal))
        {
            Manifest? manifest = null;
            for (var tries = 0; tries < 4 && manifest == null; tries++)
            {
                try
                {
                    var file = System.IO.Path.Combine(dir, "manifest.json");
                    if (!File.Exists(file))
                        break;
                    manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(file));
                }
                catch (Exception) { Thread.Sleep(40); }     // the run is adding a file to it right now
            }
            foreach (var entry in manifest?.Entries ?? [])
            {
                var full = System.IO.Path.GetFullPath(System.IO.Path.Combine(manifest!.Workspace, entry.Path));
                first.TryAdd(full, (full, entry.Existed ? System.IO.Path.Combine(dir, entry.Blob) : null));
            }
        }
        return first.Values.ToList();
    }

    // The newest run of this chat that changed something.
    public static Checkpoint? Latest(string sessionId)
    {
        try
        {
            var root = Root(sessionId);
            if (!Directory.Exists(root))
                return null;
            foreach (var dir in Directory.GetDirectories(root).OrderByDescending(d => d, StringComparer.Ordinal))
            {
                var file = System.IO.Path.Combine(dir, "manifest.json");
                if (!File.Exists(file))
                    continue;
                var manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(file));
                if (manifest != null && manifest.Entries.Any(e => !e.Kept))
                    return new Checkpoint(dir, manifest);
            }
        }
        catch (Exception) { }
        return null;
    }

    // Puts the files back. Returns what was restored or removed, relative to the workspace. With keepEdited, files that were
    // edited after the run stay as they are; their first copies stay too, so the list of changes still knows them.
    // A file another program has open keeps its first copy as well: the same undo can be pressed again.
    public const string KeptNote = " (kept with your edits)";
    public const string StuckNote = " (not put back yet: another program has it open. Close it and press Undo again)";

    readonly HashSet<string> _back = new(StringComparer.OrdinalIgnoreCase);      // full paths this undo has put back

    // An earlier run has put the file back further than this one would: nothing left to do here.
    void Forget(HashSet<string> back)
    {
        lock (_gate)
        {
            if (_manifest.Entries.RemoveAll(e => !e.Kept && back.Contains(System.IO.Path.GetFullPath(System.IO.Path.Combine(_manifest.Workspace, e.Path)))) == 0)
                return;
            try { if (_manifest.Entries.Count > 0) Write(); else Directory.Delete(_dir, recursive: true); } catch (Exception) { }
        }
    }

    // Many programs hold a file for a moment only (a virus scanner, an editor that is saving).
    static void Patiently(Action act)
    {
        for (var tries = 0; ; tries++)
            try { act(); return; }
            catch (Exception ex) when (tries < 4 && ex is IOException or UnauthorizedAccessException) { Thread.Sleep(120); }
    }

    public List<string> Restore(bool keepEdited)
    {
        var done = new List<string>();
        lock (_gate)
        {
            var kept = new List<Entry>();
            foreach (var entry in _manifest.Entries)
            {
                try
                {
                    var full = System.IO.Path.Combine(_manifest.Workspace, entry.Path);
                    if (keepEdited && Changed(entry, Print(full)))
                    {
                        entry.Kept = true;
                        kept.Add(entry);
                        done.Add(entry.Path.Replace('\\', '/') + KeptNote);
                        continue;
                    }
                    if (entry.Existed)
                    {
                        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
                        Patiently(() => File.Copy(System.IO.Path.Combine(_dir, entry.Blob), full, overwrite: true));
                        done.Add(entry.Path.Replace('\\', '/') + " (restored)");
                    }
                    else if (File.Exists(full))
                    {
                        Patiently(() => File.Delete(full));
                        done.Add(entry.Path.Replace('\\', '/') + " (removed)");
                    }
                    _back.Add(System.IO.Path.GetFullPath(full));
                }
                catch (Exception ex)
                {
                    // Its copy is the only one there is. Without a copy there is nothing to try again.
                    var again = !entry.Existed || File.Exists(System.IO.Path.Combine(_dir, entry.Blob));
                    if (again)
                        kept.Add(entry);
                    done.Add(entry.Path.Replace('\\', '/') + (again && ex is IOException or UnauthorizedAccessException ? StuckNote : " (could not be put back: " + ex.Message + ")"));
                }
            }
            if (kept.Count > 0)
            {
                foreach (var gone in _manifest.Entries.Except(kept).Where(e => e.Blob.Length > 0))
                    try { File.Delete(System.IO.Path.Combine(_dir, gone.Blob)); } catch (Exception) { }
                _manifest.Entries.Clear();
                _manifest.Entries.AddRange(kept);
                try { Write(); } catch (Exception) { }
            }
            else
                try { Directory.Delete(_dir, recursive: true); } catch (Exception) { }
        }
        return done;
    }

    public static void DeleteAll(string sessionId)
    {
        try { Directory.Delete(Root(sessionId), recursive: true); } catch (Exception) { }
    }
}
