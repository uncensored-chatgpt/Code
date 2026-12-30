using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace NoFilterGPT.Code.Services;

// Which files belong to a model on this PC and to nothing else, and moving them to the Recycle Bin.
public static class ModelTrash
{
    // BinFits: false when Windows would have to delete them for good, because they are bigger than the Recycle Bin.
    public sealed record Plan(List<string> Files, long Bytes, bool BinFits);

    public static Plan For(IEnumerable<string> files)
    {
        var there = files.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var bytes = there.Sum(f => new FileInfo(f).Length);
        return new Plan(there, bytes, there.Count == 0 || bytes <= BinRoom(there[0]));
    }

    // Ollama cuts a model into files ("blobs") that several models can share, and keeps a small list of them per model, in
    // "manifests" and, newer, "manifests-v2". A blob goes only when no other list in either place names it.
    public static List<string> OllamaFiles(string ollama, string manifest)
    {
        var lists = Directory.GetDirectories(ollama, "manifests*")
            .SelectMany(d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories)).ToDictionary(f => f, Blobs, StringComparer.OrdinalIgnoreCase);
        var main = ModelBlob(manifest);
        var name = NameOf(ollama, manifest);
        // The same model in the other place goes too, or Ollama would go on offering it without its files.
        var going = lists.Keys.Where(f => f.Equals(manifest, StringComparison.OrdinalIgnoreCase)
            || (NameOf(ollama, f).Equals(name, StringComparison.OrdinalIgnoreCase) && main.Length > 0 && ModelBlob(f) == main)).ToList();
        var needed = lists.Where(l => !going.Contains(l.Key)).SelectMany(l => l.Value).ToHashSet();
        var blobs = going.SelectMany(f => lists[f]).Where(b => !needed.Contains(b)).Distinct().Select(b => Path.Combine(ollama, "blobs", "sha256-" + b));
        // The lists last: should Windows stop half way, the model is still listed and can be deleted again.
        return blobs.Concat(going).ToList();
    }

    static HashSet<string> Blobs(string list) =>
        Regex.Matches(File.ReadAllText(list), "sha256:([0-9a-f]{64})").Select(m => m.Groups[1].Value).ToHashSet();

    static string ModelBlob(string list) =>
        Regex.Match(File.ReadAllText(list), "image\\.model\"\\s*,\\s*\"digest\"\\s*:\\s*\"sha256:([0-9a-f]{64})\"").Groups[1].Value;

    // "library/qwen3/8b", without the server in front.
    static string NameOf(string ollama, string list) =>
        string.Join('/', Path.GetRelativePath(ollama, list).Split(Path.DirectorySeparatorChar).Skip(2));

    // How many bytes the Recycle Bin of that drive takes. Unknown = no limit; Windows itself asks before deleting for good.
    static long BinRoom(string file)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(file)) ?? "";
            var volume = new StringBuilder(64);
            if (!GetVolumeNameForVolumeMountPoint(root, volume, volume.Capacity))
                return 0;       // a network drive has no Recycle Bin
            var id = Regex.Match(volume.ToString(), @"\{[^}]+\}").Value;
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\" + id);
            if (key?.GetValue("NukeOnDelete") is 1)
                return 0;       // switched off by the user
            return key?.GetValue("MaxCapacity") is int mb ? (long)(uint)mb * 1024 * 1024 : long.MaxValue;
        }
        catch (Exception) { return long.MaxValue; }
    }

    // All of them in one go, so they can be restored together. Throws with a readable reason.
    public static void Recycle(IEnumerable<string> files, IntPtr window)
    {
        var list = files.ToList();
        if (list.Count == 0)
            return;
        const ushort allowUndo = 0x40, noQuestion = 0x10, silent = 0x4, noErrorWindow = 0x400, askBeforeForGood = 0x4000;
        var op = new FileOperation { Window = window, Function = 3, From = string.Join('\0', list) + "\0\0", Flags = allowUndo | noQuestion | silent | noErrorWindow | askBeforeForGood };
        var error = SHFileOperation(ref op);
        if (op.Aborted)
            throw new OperationCanceledException();
        if (error != 0 || list.Any(File.Exists))
            throw new IOException("Windows could not move it to the Recycle Bin. A program may still be using it. Close Ollama or other AI programs and try again.");
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FileOperation
    {
        public IntPtr Window;
        public uint Function;
        [MarshalAs(UnmanagedType.LPWStr)] public string From;
        [MarshalAs(UnmanagedType.LPWStr)] public string? To;
        public ushort Flags;
        [MarshalAs(UnmanagedType.Bool)] public bool Aborted;
        public IntPtr NameMappings;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Title;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
    static extern int SHFileOperation(ref FileOperation op);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool GetVolumeNameForVolumeMountPoint(string mount, StringBuilder name, int length);
}
