using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace NoFilterGPT.Code.Services;

// Says that Code finished or needs an answer while the user is in another program: a Windows notification, and the app's
// button in the taskbar lights up. Never while the app itself is in front. Windows has the switch for it, under
// Settings > System > Notifications, and shows none while "Do not disturb" is on.
public static class Notify
{
    const string AppId = "NoFilterGPT.Code";
    const string AppKey = @"Software\Classes\AppUserModelId\" + AppId;

    static readonly Dictionary<string, ToastNotification> Shown = [];      // kept, or a click on one would find nobody
    static bool _known;

    // One per chat: a newer one takes the place of the last. open runs on another thread.
    public static void Show(string chat, string title, string text, IntPtr window, Action open)
    {
        if (OneCopy.TestCopy)
        {
            // Test copies write down what they would have shown.
            try { File.AppendAllText(Path.Combine(UiSettings.DirectoryPath, "notifications.txt"), title + " | " + text + "\n"); } catch (Exception) { }
            return;
        }
        if (InFront())
            return;
        try
        {
            Introduce();
            var xml = new XmlDocument();
            xml.LoadXml("<toast activationType=\"foreground\"><visual><binding template=\"ToastGeneric\"><text hint-maxLines=\"1\"/><text/></binding></visual></toast>");
            var lines = xml.GetElementsByTagName("text");
            lines[0].AppendChild(xml.CreateTextNode(title));
            lines[1].AppendChild(xml.CreateTextNode(text));
            var toast = new ToastNotification(xml) { Tag = Tag(chat), Group = "chats", ExpiresOnReboot = true };
            toast.Activated += (_, _) => open();
            lock (Shown)
                Shown[chat] = toast;
            ToastNotificationManager.CreateToastNotifier(AppId).Show(toast);
        }
        catch (Exception ex) { ProblemLog.Write("notification", "", "", ex.ToString()); }
        try
        {
            var flash = new Flash { Size = (uint)Marshal.SizeOf<Flash>(), Window = window, Flags = 2 | 12, Count = 3 };      // the taskbar button, until the window is in front
            FlashWindowEx(ref flash);
        }
        catch (Exception) { }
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
        try { ToastNotificationManager.History.RemoveGroup("chats", AppId); }
        catch (Exception) { }
    }

    // Any window of this app: the main one, the preview's own, a dialog.
    static bool InFront()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var owner);
        return owner == Environment.ProcessId;
    }

    static string Tag(string chat) => chat.Length > 60 ? chat[^60..] : chat.Length == 0 ? "chat" : chat;

    // Windows shows a notification only for apps it knows by name. The uninstaller takes this away again.
    static void Introduce()
    {
        if (_known)
            return;
        using var key = Registry.CurrentUser.CreateSubKey(AppKey);
        key.SetValue("DisplayName", "NoFilterGPT Code");
        key.SetValue("IconUri", Path.Combine(AppContext.BaseDirectory, "Assets", "logo.png"));
        _known = true;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Flash { public uint Size; public IntPtr Window; public uint Flags, Count, Timeout; }
    [DllImport("user32.dll")] static extern bool FlashWindowEx(ref Flash info);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
}
