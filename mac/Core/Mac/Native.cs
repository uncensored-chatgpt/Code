using System.Runtime.InteropServices;

namespace NoFilterGPT.Code.Services;

// native/nfg.m
static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct Window
    {
        public uint Id;
        public int Pid, Width, Height;
        public fixed byte Title[256];
        public string Name { get { fixed (byte* p = Title) return Marshal.PtrToStringUTF8((IntPtr)p) ?? ""; } }
    }

    const string Lib = "nfg";
    [DllImport(Lib)] static extern int nfg_trash([MarshalAs(UnmanagedType.LPUTF8Str)] string path);
    [DllImport(Lib)] static extern int nfg_windows(int[] pids, int count, [Out] Window[] windows, int room);
    [DllImport(Lib)] static extern int nfg_may_look(int ask);
    [DllImport(Lib)] static extern int nfg_one_colour([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int points, out int width, out int height);
    [DllImport(Lib)] static extern int nfg_front();
    [DllImport(Lib)] static extern void nfg_give_front(int pid);

    [DllImport(Lib)] static extern IntPtr nfg_small_picture([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int size, out int length);
    [DllImport(Lib)] static extern IntPtr nfg_png(byte[] data, int size, out int length);
    [DllImport(Lib)] static extern int nfg_copy_picture(byte[] png, int size);
    [DllImport(Lib)] static extern void nfg_free(IntPtr data);
    [DllImport(Lib)] static extern int nfg_mic_allowed();
    [DllImport(Lib)] static extern void nfg_mic_ask();
    [DllImport(Lib)] static extern int nfg_record_start([MarshalAs(UnmanagedType.LPUTF8Str)] string path);
    [DllImport(Lib)] static extern void nfg_record_stop();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void PressedOne(IntPtr chat);
    [DllImport(Lib)] static extern void nfg_notify([MarshalAs(UnmanagedType.LPUTF8Str)] string chat, [MarshalAs(UnmanagedType.LPUTF8Str)] string title, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, PressedOne pressed);
    [DllImport(Lib)] static extern void nfg_notify_clear();
    [DllImport(Lib)] static extern int nfg_active();

    // Notifications. The one called back is kept, or macOS would call into nothing.
    static PressedOne? _pressed;
    static Action<string>? _open;
    public static void Notify(string chat, string title, string text, Action<string> open)
    {
        _open = open;
        _pressed ??= id => { try { _open?.Invoke(Marshal.PtrToStringUTF8(id) ?? ""); } catch (Exception) { } };
        nfg_notify(chat, title, text, _pressed);
    }
    public static void NotifyClear() { if (Mac.Is) nfg_notify_clear(); }
    public static bool Active() => Mac.Is && nfg_active() == 1;

    // The microphone: 1 = allowed, 0 = not asked yet, 2 = turned off in System Settings.
    public static int MicAllowed() => Mac.Is ? nfg_mic_allowed() : 2;
    public static void MicAsk() { if (Mac.Is) nfg_mic_ask(); }
    public static bool RecordStart(string path) => Mac.Is && nfg_record_start(path) == 1;
    public static void RecordStop() { if (Mac.Is) nfg_record_stop(); }

    // A picture of a kind only macOS reads, as a PNG. Null = not a picture.
    public static byte[]? Png(byte[] picture) => Mac.Is ? Taken(nfg_png(picture, picture.Length, out var length), length) : null;
    public static bool CopyPicture(byte[] png) => Mac.Is && nfg_copy_picture(png, png.Length) == 1;

    static byte[]? Taken(IntPtr at, int length)
    {
        if (at == IntPtr.Zero)
            return null;
        var made = new byte[length];
        Marshal.Copy(at, made, 0, length);
        nfg_free(at);
        return made;
    }

    // The small picture Finder shows for a photo or a film, as a PNG. Null = it has none.
    public static byte[]? SmallPicture(string file, int size) => Mac.Is ? Taken(nfg_small_picture(file, size, out var length), length) : null;

    public static bool Trash(string file) => Mac.Is && nfg_trash(file) == 1;
    public static bool MayLook(bool ask) => nfg_may_look(ask ? 1 : 0) == 1;
    public static int Front() => nfg_front();
    public static void GiveFront(int pid) => nfg_give_front(pid);

    public static List<Window> Windows(IReadOnlyCollection<int> pids)
    {
        if (pids.Count == 0)
            return [];
        var room = new Window[32];
        var n = nfg_windows(pids.ToArray(), pids.Count, room, room.Length);
        return room.Take(n).ToList();
    }

    public static bool? OneColour(string file, int points, out int width, out int height) =>
        nfg_one_colour(file, points, out width, out height) switch { 1 => true, 0 => false, _ => null };
}
