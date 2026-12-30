using Uno.UI.Hosting;

namespace NoFilterGPT.Code;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        Services.Mac.Warm();
        Services.Mac.ToolPicture = Ui.ForTool;
        // The same letters as on Windows, everywhere. Before the first text is drawn.
        Uno.UI.FeatureConfiguration.Font.DefaultTextFontFamily = "ms-appx:///Assets/Fonts/InterVariable.ttf#Inter";
        // Trying the screens on Windows must not touch the graphics card.
        Uno.UI.FeatureConfiguration.Rendering.UseVulkanOnWin32 = false;
        Uno.UI.FeatureConfiguration.Rendering.UseOpenGLOnWin32 = false;
        UnoPlatformHostBuilder.Create().App(() => new App()).UseMacOS().UseWin32().Build().Run();
    }
}
