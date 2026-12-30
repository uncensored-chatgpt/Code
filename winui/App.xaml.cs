using System.IO;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace NoFilterGPT.Code;

public partial class App : Application
{
    public static MainWindow? Window { get; private set; }

    // Kept with the other logs, not next to the exe: the exe's folder is replaced by every update.
    static readonly string CrashLog = Path.Combine(Services.ProblemLog.Folder, "crash.log");

    internal static void LogCrash(string where, Exception ex)
    {
        try { Directory.CreateDirectory(Services.ProblemLog.Folder); } catch (Exception) { }
        try { File.AppendAllText(CrashLog, DateTime.Now.ToString("s") + " [" + where + "] " + ex + Environment.NewLine + Environment.NewLine); }
        catch (Exception) { }
    }

    public App()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
                LogCrash("AppDomain", ex);
        };
        // An error in one button handler should not take the whole app (and a running agent) down with it.
        UnhandledException += (_, e) =>
        {
            LogCrash("Xaml", e.Exception);
            e.Handled = true;
        };
        try
        {
            InitializeComponent();
        }
        catch (Exception ex)
        {
            LogCrash("App()", ex);
            throw;
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Services.StartOver.WaitForOld();
        if (!Services.OneCopy.Begin())
        {
            Environment.Exit(0);
            return;
        }
        try
        {
            Services.StartOver.Finish();        // before anything reads the settings
            // Application.Resources is not ready inside the App constructor; set the font here, before MainWindow loads.
            try { ApplyFont(); }
            catch (Exception ex) { LogCrash("ApplyFont", ex); }
            Window = new MainWindow();
            if (Services.OneCopy.TestCopy)
                Window.ShowForTest();
            else
            {
                Window.Activate();
                _ = Window.ComeForward();
            }
            Services.OneCopy.Listen(Window.ShowAgain);
        }
        catch (Exception ex)
        {
            LogCrash("OnLaunched", ex);
            throw;
        }
    }

    static void ApplyFont()
    {
        var ttf = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", "InterVariable.ttf");
        if (!File.Exists(ttf))
            return;
        // Family name inside the official Inter 4.1 variable font is Inter.
        // Segoe UI Variable remains the fallback if the face name does not resolve.
        Current.Resources["AppFont"] = new FontFamily(ttf + "#Inter, Segoe UI Variable, Segoe UI");
    }
}
