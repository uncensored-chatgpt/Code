using CommunityToolkit.WinUI.Lottie;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NoFilterGPT.Code.Services;

namespace NoFilterGPT.Code.Controls;

// Our own small animations (Assets\Motion, drawn by scripts\make-motion.py). With animations switched off in Windows they
// show a still picture. They are decoration: if one cannot be played, its place stays empty and everything else goes on.
public static class Motion
{
    static readonly Windows.UI.ViewManagement.UISettings Windows_ = new();
    public static bool Allowed { get { try { return Windows_.AnimationsEnabled; } catch (Exception) { return true; } } }

    // `still`: the moment shown when nothing may move, 0 to 1.
    public static AnimatedVisualPlayer Make(string name, double size, bool loop, double still = 1)
    {
        var player = new AnimatedVisualPlayer { Width = size, Height = size, AutoPlay = false, IsHitTestVisible = false };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(player, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        _ = Load(player, name, loop, still);
        return player;
    }

    static async Task Load(AnimatedVisualPlayer player, string name, bool loop, double still)
    {
        try
        {
            var source = new LottieVisualSource();
            using (var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Assets", "Motion", name + ".json")))
                await source.SetSourceAsync(file.AsInputStream());
            player.Source = source;
            if (Allowed && still >= 0)
                await player.PlayAsync(0, 1, loop);
            else
                player.SetProgress(Math.Abs(still));
        }
        catch (Exception ex) { App.LogCrash("Motion " + name, ex); }
    }
}
