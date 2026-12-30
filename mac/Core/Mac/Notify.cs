namespace NoFilterGPT.Code.Services;

// Says that Code finished or needs an answer while the user is in another program: a macOS notification, and the app's
// picture in the Dock jumps once. macOS asks once whether that is wanted; the switch is under System Settings > Notifications.
public static class Notify
{
    static readonly Dictionary<string, Action> Shown = [];

    // One per chat: a newer one takes the place of the last. open runs on another thread.
    public static void Show(string chat, string title, string text, IntPtr window, Action open)
    {
        if (OneCopy.TestCopy)
        {
            // Test copies write down what they would have shown.
            try { File.AppendAllText(Path.Combine(UiSettings.DirectoryPath, "notifications.txt"), title + " | " + text + "\n"); } catch (Exception) { }
            return;
        }
        if (!Mac.Is || Native.Active())
            return;
        var id = chat.Length > 0 ? chat : "chat";
        lock (Shown)
            Shown[id] = open;
        Native.Notify(id, title, text, Pressed);
    }

    static void Pressed(string id)
    {
        Action? open;
        lock (Shown)
            Shown.Remove(id, out open);
        open?.Invoke();
    }

    // The app is in front again: what the notifications said can be seen there.
    public static void Clear()
    {
        lock (Shown)
        {
            if (Shown.Count == 0)
                return;
            Shown.Clear();
        }
        Native.NotifyClear();
    }
}
