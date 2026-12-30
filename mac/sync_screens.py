"""The second half of sync.py: the windows and pages (winui/Views, Controls, Theme, MainWindow, App) for Uno on the Mac."""
import re
import shutil
import sys
from pathlib import Path


def build(here, win, cut, swap, words):
    out = here / "App" / "Generated"
    n_files = 0

    # Wording, on top of the words the engine already gets.
    more = [("Microsoft.Web.WebView2.Core", "NoFilterGPT.Code.Web"), ("new RectInt32(", "Ui.Rect("), ("new SizeInt32(", "Ui.Size("), ("new ContentDialog", "new Box"),
            ("Show in Explorer", "Show in Finder"), ("Open in Explorer", "Open in Finder"), ("Ctrl+Shift+F", "Cmd+Shift+F"), ("Ctrl+F", "Cmd+F"), ("Ctrl+V", "Cmd+V"),
            ('System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe") { ArgumentList = { tool.Folder }, UseShellExecute = false });', "Services.Mac.Open(tool.Folder);"),
            ('System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "/select,\\"" + path + "\\"") { UseShellExecute = false });', "Services.Mac.ShowInFinder(path);"),
            ("A program on my PC","A program on my Mac"), ("on somebody's PC", "on somebody's computer"), ("the buyer's PC", "the buyer's computer"),
            ("Empty the bin","Empty the Trash"), ("empty the bin", "empty the Trash"), ("for the bin.", "for the Trash."),
            ("embedded preview (WebView2)", "embedded preview"), ("no graphics card, so not fast", "no Apple chip, so not fast"), ("No graphics card", "No Apple chip"),
            ("Cascadia Mono, Cascadia Code, Consolas", "Menlo"), ("Segoe UI Variable, Segoe UI</FontFamily>", "ms-appx:///Assets/Fonts/InterVariable.ttf#Inter</FontFamily>")]

    def app(t, n):
        t = cut(t, "    static void ApplyFont()", None, "    // The theme names the font.\n    static void ApplyFont() { }\n}\n", n)
        t = cut(t, "    protected override void OnLaunched(", "    static void ApplyFont()", """    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            Services.StartOver.Finish();        // a reset asked for before the restart, before anything reads the settings
            Window = new MainWindow();
            Window.Activate();
            Window.SizeToScreen();
        }
        catch (Exception ex)
        {
            LogCrash("OnLaunched", ex);
            throw;
        }
    }

""", n)
        return t

    def window_xaml(t, n):
        # The Mac's three buttons are on the left.
        return swap(t, 'ColumnSpacing="8" Padding="14,0,160,0"', 'ColumnSpacing="8" Padding="84,0,14,0"', n)

    def window(t, n):
        t = swap(t, "        ToolRunner.Ui = DispatcherQueue;\n", "        ToolRunner.Post = a => DispatcherQueue.TryEnqueue(() => a());\n        ToolRunner.OnUiThread = () => DispatcherQueue.HasThreadAccess;\n", n)
        t = cut(t, "    const int StyleIndex = -20", "    // In front, not minimized", "    public static void KeepAway(Window made, RectInt32 place) => made.Activate();\n\n", n)
        t = cut(t, "        if (OneCopy.TestCopy)\n            return;\n        try\n        {\n            var area", "    // Asked by another start of the app", "        Ui.Front(this);\n        await Task.CompletedTask;\n    }\n\n", n)
        t = cut(t, "    [System.Runtime.InteropServices.DllImport(\"user32.dll\")]\n    static extern uint GetDpiForWindow", "    public static void StyleCaptionButtons(", """    public void SizeToScreen()
    {
        // NOFILTERGPT_SIZE=1300x900 for pictures of other window sizes.
        var size = (Environment.GetEnvironmentVariable("NOFILTERGPT_SIZE") ?? "").Split('x');
        if (size.Length == 2 && int.TryParse(size[0], out var w) && int.TryParse(size[1], out var h))
            Ui.Place(this, w, h);
        else
            Ui.Place(this, 1440, 920);
    }

""", n)
        t = cut(t, "        var bar = window.TitleBar;", "    void Nav_ItemInvoked(", "    }\n\n", n)
        t = cut(t, "        SizeToScreen();\n        var ico = ", "        var logo = ", "", n)
        t = swap(t, "        SetTitleBar(TitleBar);\n", "        Ui.Drag(this, TitleBar);\n", n)
        t = swap(t, "Environment.GetCommandLineArgs()", "Mac.Args", n)
        t = swap(t, "if (e.WindowActivationState != WindowActivationState.Deactivated)", "if (e.WindowActivationState != Windows.UI.Core.CoreWindowActivationState.Deactivated)", n)
        t = swap(t, "WinRT.Interop.WindowNative.GetWindowHandle(this)", "IntPtr.Zero", n)
        return swap(t, "AppContext.BaseDirectory", "Mac.Resources", n)

    def page_xaml(t, n):
        t = swap(t, 'Key="F" Modifiers="Control" ', 'Key="F" Modifiers="Windows" ', n)      # Windows = the Command key
        return swap(t, 'Key="F" Modifiers="Control,Shift" ', 'Key="F" Modifiers="Windows,Shift" ', n)

    def page(t, n):
        t = swap(t, 'Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { Workspace }, UseShellExecute = false });', "Mac.Open(Workspace);", n)
        t = swap(t, 'Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { ProblemLog.Folder }, UseShellExecute = false });', "Mac.Open(ProblemLog.Folder);", n)
        t = swap(t, 'Process.Start(new ProcessStartInfo("explorer.exe", "/select,\\"" + _shownFile + "\\"") { UseShellExecute = false });', "Mac.ShowInFinder(_shownFile);", n)
        t = swap(t, 'EnvMarker + "Windows. run_command runs in PowerShell, so use PowerShell syntax, not bash. "', 'EnvMarker + "macOS. run_command runs in zsh, with the macOS versions of the usual tools. "', n)
        # Rebuilding from the source next to the app is only there on Windows.
        t = cut(t, '            var psi = new ProcessStartInfo("powershell.exe")', "            App.Window?.Close();", "", n)
        t = swap(t, 'parent + "\\\\" + name', 'parent + "/" + name', n)
        t = swap(t, "(document.body?document.body.innerText:'')", "(document.body?document.body.innerText+" + choices.replace("%s", "\\\\") + ":'')", n)
        t = cut(t, "                var decoder = await BitmapDecoder.CreateAsync(stream);\n                using var soft = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);",
                "            }\n        }\n        catch (Exception ex)\n        {\n            ShowBanner(\"Could not paste that: \"",
                "                using var mem = new MemoryStream();\n                await stream.AsStreamForRead().CopyToAsync(mem);\n                SaveAttachment(Ui.Png(mem.ToArray()), \"screenshot.png\");\n", n)
        t = cut(t, "                using var input = new InMemoryRandomAccessStream();\n                await input.WriteAsync(bytes.AsBuffer());", "            }\n            catch (Exception)\n            {\n                // Could not re-encode",
                "                if (await Task.Run(() => Ui.Smaller(bytes)) is { } smaller)\n                {\n                    bytes = smaller;\n                    mime = \"image/jpeg\";\n                }\n", n)
        return t

    def preview(t, n):
        t = swap(t, "Padding = new Thickness(14, 0, 150, 0)", "Padding = new Thickness(84, 0, 14, 0)", n)
        t = swap(t, "            window.SetTitleBar(bar);\n", "            Ui.Drag(window, bar);\n", n)
        t = cut(t, '            var icon = Path.Combine(AppContext.BaseDirectory, "Assets", "favicon.ico");', "            // The X puts the preview back first.", "", n)
        t = cut(t, "                window.AppWindow.MoveAndResize(PlaceFor(size));\n                window.Activate();\n", "            }\n        }\n        catch (Exception ex)\n        {\n            App.LogCrash(\"Preview window\"",
                "                window.Activate();\n                if (!Ui.PutBack(window, Settings.PreviewWindow))\n                    Ui.Place(window, size.Width, size.Height);\n", n)
        t = cut(t, "                    var (at, size) = (window.AppWindow.Position, window.AppWindow.Size);", "                    Settings.Save();", "                    Settings.PreviewWindow = Ui.Where(window);\n", n)
        t = cut(t, "    // Where that window was last time", "    // Its own window has a title and an X", "", n)
        return t

    # What WebKit leaves out of a page's text: the choices of its lists.
    choices = "[...document.querySelectorAll('select')].filter(s=>s.offsetWidth).map(s=>'%sn'+[...s.options].map(o=>o.text).join('%sn')).join('')"

    def browser(t, n):
        # WebKit has rules of its own for that, set when the page is made (NearOnly in Mac/Web.cs).
        t = cut(t, "        // Offline mode: a page on this PC may not fetch parts", "        core.NavigationCompleted += (_, e) => _lastStatus", "", n)
        t = swap(t, "text: (document.body ? document.body.innerText : '')", "text: (document.body ? document.body.innerText + " + choices.replace("%s", "\\") + " : '')", n)
        # WebKit refuses some addresses without a word and stays where it was.
        return swap(t, "                if (failed.Length > 0 && failed != nameof", "                if (failed.Length == 0 && !core.Source.StartsWith(\"http\", StringComparison.OrdinalIgnoreCase))\n                    failed = nameof(CoreWebView2WebErrorStatus.CannotConnect);\n                if (failed.Length > 0 && failed != nameof", n)

    def motion(t, n):
        return cut(t, "            var source = new LottieVisualSource();", "            player.Source = source;", "            var source = await Ui.Lottie(name);\n", n)

    def finder(t, n):
        # Uno cannot say where a letter stands. Counting the line breaks before it, and the share of the text, comes close enough to scroll there.
        return swap(t, "                if (run is Run hit && hit.ContentStart.GetPositionAtOffset(left, LogicalDirection.Forward) is { } p)\n                    y = p.GetCharacterRect(LogicalDirection.Forward).Y;\n",
                    "                var text = TextOf(block);\n                var at = Math.Min(m.At, text.Length);\n                int before = text.AsSpan(0, at).Count('\\n'), all = text.AsSpan().Count('\\n');\n"
                    "                y = block.ActualHeight * (all > 0 ? (double)before / (all + 1) : text.Length > 0 ? (double)at / text.Length : 0);\n", n)

    def quick(t, n):
        t = swap(t, 'Process.Start(new ProcessStartInfo("explorer.exe", "/select,\\"" + path + "\\"") { UseShellExecute = false });', "Services.Mac.ShowInFinder(path);", n)
        t = swap(t, '".scr", ".com", ".reg" }', '".scr", ".com", ".reg", ".command", ".sh", ".zsh", ".tool", ".app", ".pkg", ".dmg", ".scpt", ".py", ".workflow" }', n)
        t = cut(t, "                        var file = await StorageFile.GetFileFromPathAsync(g.Path);", "                        g.Into.Source = bitmap;",
                "                        if (await Task.Run(() => Services.Native.SmallPicture(g.Path, 520)) is not { } png || mine != turn)\n                            return;\n"
                "                        var bitmap = new BitmapImage();\n                        using (var mem = new MemoryStream(png))\n                            await bitmap.SetSourceAsync(mem.AsRandomAccessStream());\n", n)
        return t

    def theme(t, n):
        # Buttons, text boxes and menus take their letters from this one on Uno.
        return swap(t, '    <FontFamily x:Key="AppFont">', '    <FontFamily x:Key="ContentControlThemeFontFamily">ms-appx:///Assets/Fonts/InterVariable.ttf#Inter</FontFamily>\n'
                    '    <DataTemplate x:Key="BoxTitle"><TextBlock Text="{Binding}" FontFamily="ms-appx:///Assets/Fonts/InterVariable.ttf#Inter" FontSize="20" FontWeight="SemiBold" TextWrapping="Wrap"/></DataTemplate>\n    <FontFamily x:Key="AppFont">', n)

    def settings(t, n):
        # 1.4.15 on, the dialog names its own style (AppDialog, based on the default one): only the title template is added.
        if 'Style="{StaticResource AppDialog}"' in t:
            return swap(t, '    Title="Settings"', '    TitleTemplate="{StaticResource BoxTitle}"\n    Title="Settings"', n)
        return swap(t, '    Title="Settings"', '    Style="{StaticResource DefaultContentDialogStyle}"\n    TitleTemplate="{StaticResource BoxTitle}"\n    Title="Settings"', n)

    def tool(t, n):
        t = swap(t, "Modifiers = Windows.System.VirtualKeyModifiers.Control }", "Modifiers = Windows.System.VirtualKeyModifiers.Windows }", n)
        t = swap(t, "await File.WriteAllBytesAsync(path, buffer.ToArray());", "await File.WriteAllBytesAsync(path, Ui.Png(buffer.ToArray()));", n)
        t = swap(t, "            using var stream = new InMemoryRandomAccessStream();\n            await stream.WriteAsync(bytes.AsBuffer());",
                 "            if (await Task.Run(() => Ui.ForScreen(bytes, width)) is not { } shown)\n                return null;\n            using var stream = new InMemoryRandomAccessStream();\n            await stream.WriteAsync(shown.AsBuffer());", n)
        t = swap(t, "            if (width > 0)\n                picture.DecodePixelWidth = width;\n", "", n)
        if '            Act("Copy", false, async () =>' not in t:       # 1.4.15 on: the buttons under a result are in ResultBar.cs
            return t
        return cut(t, '            Act("Copy", false, async () =>', "        if (result.Video.Length > 0)", """            Act("Copy", false, () =>
            {
                Ui.CopyPicture(made.Bytes);
                return Task.CompletedTask;
            });
        }
""", n)

    def own_tool(t, n):
        # No locked-in browser on the Mac yet (see ToolRunner in sync.py): the page says so instead.
        return cut(t, "    async Task Open()\n", "    // The page says it has a result:",
                   "    Task Open()\n    {\n        _note.Text = ToolRunner.NotYet;\n        return Task.CompletedTask;\n    }\n\n", n)

    def get_page(t, n):
        # Tools bought once run in that browser, so on the Mac they cannot be bought yet.
        return swap(t, "        get.HorizontalAlignment = HorizontalAlignment.Stretch;\n        box.Children.Add(get);\n",
                    "        get.HorizontalAlignment = HorizontalAlignment.Stretch;\n"
                    "        if (s.Kind is \"simple\" or \"page\")\n"
                    "            (get.IsEnabled, get.Content, note.Text, note.Visibility) = (false, \"Coming to the Mac soon\", ToolRunner.NotYet, Visibility.Visible);\n"
                    "        box.Children.Add(get);\n", n)

    def result_bar(t, n):
        # The Mac's clipboard takes the picture itself, through our own code, as with the other pictures.
        t = cut(t, "        var data = new DataPackage();\n        // The file for folders", "    void ToClipboard(DataPackage data)", """        await Keep();
        Ui.CopyPicture(_made.Picture!.Bytes);
        Said = "Copied. Paste it with Cmd+V.";
    }

""", n)
        return swap(t, 'Path.GetFileName(Path.GetDirectoryName(folder)) + "\\\\" + Path.GetFileName(folder)', 'Path.GetFileName(Path.GetDirectoryName(folder)) + "/" + Path.GetFileName(folder)', n)

    edits = {"MiniToolView.cs": tool, "SettingsDialog.xaml": settings, "NoFilterTheme.xaml": theme, "App.xaml.cs": app, "MainWindow.xaml": window_xaml, "MainWindow.xaml.cs": window, "AgentPage.xaml": page_xaml, "AgentPage.xaml.cs": page, "AgentPage.Preview.cs": preview,
             "AgentBrowser.cs": browser, "Motion.cs": motion, "TextFinder.cs": finder, "QuickView.cs": quick, "ResultBar.cs": result_bar, "OwnToolView.cs": own_tool, "MiniToolsPage.Get.cs": get_page}

    assets = here / "App" / "Assets"
    for old in (out, assets):
        if old.exists():
            shutil.rmtree(old)
    shutil.copytree(win / "Assets", assets, ignore=shutil.ignore_patterns("*.ico"))
    shutil.copy(here / "package" / "logo.png", assets / "logo.png")      # sharp on a Retina screen
    done = set()
    files = [win / f for f in ("App.xaml", "App.xaml.cs", "MainWindow.xaml", "MainWindow.xaml.cs")]
    for folder in ("Views", "Controls", "Theme"):
        files += sorted(f for f in (win / folder).iterdir() if f.suffix in (".cs", ".xaml"))
    for file in files:
        text = file.read_text(encoding="utf-8-sig").replace("\r\n", "\n")
        if file.name in edits:
            text = edits[file.name](text, file.name)
            done.add(file.name)
        for old, new in words + more:
            text = text.replace(old, new)
        for left in re.findall(r"DllImport\(\"[^\"]+\.dll\"|explorer\.exe|powershell\.exe|PowerShell|\bPC\b(?=[^\n]*\")", text):
            sys.exit(f"sync: {file.name}: still has {left!r}; it needs a Mac version")
        target = out / file.relative_to(win)
        target.parent.mkdir(parents=True, exist_ok=True)
        note = "Made by sync.py from winui/" + file.relative_to(win).as_posix() + ". Change that file, not this one."
        if file.suffix == ".cs":
            text = "// " + note + "\n" + text
        target.write_text(text, encoding="utf-8", newline="\n")
        n_files += 1
    if set(edits) - done:
        sys.exit("sync: missing in winui: " + ", ".join(sorted(set(edits) - done)))
    return n_files
