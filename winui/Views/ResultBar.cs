using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NoFilterGPT.Code.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;

namespace NoFilterGPT.Code.Views;

// Under a mini-tool's result: use it in Code, copy it, open the folder it was saved in. Pictures are saved
// by themselves in Downloads\NoFilterGPT.
public sealed partial class ResultBar : StackPanel
{
    readonly MiniTools.Result _made;
    readonly string _source, _name;
    readonly TextBlock _said;
    readonly Controls.WrapRow _bar = new();
    Task<string>? _kept;

    // Takes no room while there is nothing to say.
    string Said
    {
        set
        {
            _said.Text = value;
            _said.Visibility = value.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
    bool HasFile => _made.Picture != null;

    // source: the name of the picture it was made from, or "".
    public ResultBar(MiniTools.Result made, string source, string name, Action<string, string> useInCode)
    {
        (_made, _source, _name) = (made, source, name);
        Spacing = 8;
        Margin = new Thickness(0, 10, 0, 0);
        _said = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Visibility = Visibility.Collapsed, Foreground = (Brush)Application.Current.Resources["MutedBrush"] };
        Children.Add(_bar);
        Children.Add(_said);

        if (HasFile || made.Text.Length > 0)
            Act("Use in Code", true, async () => useInCode(HasFile ? await Keep() : "", made.Text));
        if (HasFile)
            Act(made.Picture != null && made.Text.Length > 0 ? "Copy picture" : "Copy", false, CopyFile);
        if (made.Text.Length > 0)
            Act(HasFile ? "Copy text" : "Copy", false, () =>
            {
                var data = new DataPackage();
                data.SetText(made.Text);
                ToClipboard(data);
                return Task.CompletedTask;
            });
        if (HasFile)
        {
            Act("Open folder", false, async () =>
            {
                var path = await Keep();
                Said = Where(path);
                if (!OneCopy.TestCopy)
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = false });
            });
            Act("Save as", false, SaveAs);
        }
        if (made.Note.Length > 0)
            Children.Add(new TextBlock { Text = made.Note, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = _said.Foreground });
        if (made.Charged > 0)
            Children.Add(new TextBlock { Text = "Paid " + MiniTools.Money(made.Charged), FontSize = 12.5, Foreground = _said.Foreground });
        if (HasFile)
            _ = KeepNow();
    }

    void Act(string label, bool first, Func<Task> act)
    {
        var button = new Button { Content = label, Style = (Style)Application.Current.Resources[first ? "PrimaryButton" : "QuietButton"] };
        AutomationProperties.SetName(button, label);
        var busy = false;       // a second press would do it twice
        button.Click += async (_, _) =>
        {
            if (busy)
                return;
            busy = true;
            try { await act(); }
            catch (MiniTools.Refused ex) { Said = ex.Message; }
            catch (Exception ex) { Said = "That did not work: " + ex.Message; }
            busy = false;
        };
        _bar.Children.Add(button);
    }

    // Saved once. When that failed, or the file was moved, the next button that needs it saves it again.
    public Task<string> Keep()
    {
        if (_kept is { IsFaulted: false, IsCanceled: false } && (!_kept.IsCompletedSuccessfully || File.Exists(_kept.Result)))
            return _kept;
        return _kept = Write();

        async Task<string> Write()
        {
            var path = MiniTools.NewFile(_source, _name, _made.Picture!.Ext);
            await File.WriteAllBytesAsync(path, _made.Picture.Bytes);
            return path;
        }
    }

    async Task KeepNow()
    {
        try { Said = Where(await Keep()); }
        catch (Exception ex) { Said = "It could not be saved by itself. Press Save as. (" + ex.Message + ")"; }
    }

    static string Where(string path)
    {
        var folder = Path.GetDirectoryName(path)!;
        return "Saved in " + Path.GetFileName(Path.GetDirectoryName(folder)) + "\\" + Path.GetFileName(folder) + " as " + Path.GetFileName(path);
    }

    async Task CopyFile()
    {
        var data = new DataPackage();
        // The file for folders, chats and Code, the picture itself for programs that draw.
        data.SetStorageItems([await StorageFile.GetFileFromPathAsync(await Keep())]);
        if (_made.Picture is { } picture)
        {
            var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(picture.Bytes.AsBuffer());
            stream.Seek(0);
            data.SetBitmap(RandomAccessStreamReference.CreateFromStream(stream));
        }
        ToClipboard(data);
    }

    void ToClipboard(DataPackage data)
    {
        Clipboard.SetContent(data);
        try { Clipboard.Flush(); }      // so it is still there after the app is closed
        catch (Exception) { }
        Said = "Copied. Paste it with Ctrl+V.";
    }

    async Task SaveAs()
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.PicturesLibrary, SuggestedFileName = _name.ToLowerInvariant().Replace(' ', '-'),
        };
        picker.FileTypeChoices.Add("Picture", [_made.Picture!.Ext]);
        if (App.Window != null)
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.Window));
        if (await picker.PickSaveFileAsync() is { } file)
            await File.WriteAllBytesAsync(file.Path, _made.Picture.Bytes);
    }

    // The picture can also be dragged into another window.
    public void DragFrom(UIElement picture)
    {
        picture.CanDrag = true;
        picture.DragStarting += async (_, e) =>
        {
            var wait = e.GetDeferral();
            try { e.Data.SetStorageItems([await StorageFile.GetFileFromPathAsync(await Keep())]); }
            catch (Exception) { e.Cancel = true; }
            finally { wait.Complete(); }
        };
    }
}
