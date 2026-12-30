using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace NoFilterGPT.Code.Views;

// Our own icons, kept in Assets/Icons as see-through pictures, already in their colour.
static class OwnIcons
{
    // name: ours, pc, paid or own.
    public static FrameworkElement Make(string name, double size)
    {
        var image = new Image { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        var file = Path.Combine(AppContext.BaseDirectory, "Assets", "Icons", "group-" + name + ".png");
        if (File.Exists(file))
            image.Source = new BitmapImage(new Uri(file));
        return image;
    }
}
