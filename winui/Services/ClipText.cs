using System.Runtime.InteropServices;

namespace NoFilterGPT.Code.Services;

// The text on the clipboard, at once. The usual way answers later, and by then the text box has already taken the paste.
public static class ClipText
{
    public static string? Read()
    {
        const uint unicodeText = 13;
        if (!IsClipboardFormatAvailable(unicodeText) || !OpenClipboard(IntPtr.Zero))
            return null;
        try
        {
            var handle = GetClipboardData(unicodeText);
            var at = handle == IntPtr.Zero ? IntPtr.Zero : GlobalLock(handle);
            if (at == IntPtr.Zero)
                return null;
            try
            {
                // Ends at the first zero; the block behind it can be bigger than the text.
                var text = Marshal.PtrToStringUni(at, (int)Math.Min(int.MaxValue, (long)GlobalSize(handle) / 2));
                var end = text.IndexOf('\0');
                return end < 0 ? text : text[..end];
            }
            finally { GlobalUnlock(handle); }
        }
        finally { CloseClipboard(); }
    }

    [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr window);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint format);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr handle);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr handle);
    [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr handle);
}
