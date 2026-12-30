namespace NoFilterGPT.Code.Services;

// The text on the clipboard, at once. The usual way answers later, and by then the text box has already taken the paste.
public static class ClipText
{
    public static string? Read()
    {
        try
        {
            var view = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
            if (!view.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text))
                return null;
            var text = view.GetTextAsync().AsTask();
            return text.IsCompletedSuccessfully ? text.Result : null;
        }
        catch (Exception) { return null; }
    }
}
