using System.Reflection;
using System.Runtime.InteropServices;
using CommunityToolkit.WinUI.Lottie;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SkiaSharp;
using Windows.Graphics;

namespace NoFilterGPT.Code;

// A dialog with the rounded look, which Uno only uses when asked.
sealed partial class Box : ContentDialog
{
    public Box()
    {
        if (Application.Current.Resources.TryGetValue("DefaultContentDialogStyle", out var style))
            Style = (Style)style;
        TitleTemplate = (DataTemplate)Application.Current.Resources["BoxTitle"];
    }
}

// Small things the shared screens do in a Windows way. sync.py puts these in their place.
static class Ui
{
    public static RectInt32 Rect(int x, int y, int w, int h) => new() { X = x, Y = y, Width = w, Height = h };
    public static SizeInt32 Size(int w, int h) => new() { Width = w, Height = h };

    // The biggest side becomes 1600 at most, as a JPEG. Null = not a picture.
    public static byte[]? Smaller(byte[] picture)
    {
        using var made = Upright(picture, 1600, opaque: true);
        using var jpeg = made?.Encode(SKEncodedImageFormat.Jpeg, 85);
        return jpeg?.ToArray();
    }

    // A picture for a mini-tool: as it is when it is small enough and a kind the server takes; else, or with `redraw`, drawn
    // again, which also leaves out what a photo says about where it was taken. Null = not a picture.
    public static (string Mime, byte[] Bytes)? ForTool(byte[] picture, int maxSide, bool redraw, int maxBytes)
    {
        var (width, height, mime) = About(picture);
        if (!redraw && mime.Length > 0 && picture.Length <= maxBytes && Math.Max(width, height) <= maxSide)
            return (mime, picture);
        if (mime == "image/png")        // keeps see-through parts
        {
            using var clear = Upright(picture, maxSide, opaque: false);
            using var png = clear?.Encode(SKEncodedImageFormat.Png, 100);
            if (png == null)
                return null;
            if (png.Size <= maxBytes)
                return (mime, png.ToArray());
        }
        using var made = Upright(picture, maxSide, opaque: true);
        using var jpeg = made?.Encode(SKEncodedImageFormat.Jpeg, 92);
        return jpeg == null ? null : ("image/jpeg", jpeg.ToArray());
    }

    // What an Image can show: photos the right way up, and kinds only macOS reads. Width 0 = as it is. Null = not a picture.
    public static byte[]? ForScreen(byte[] picture, int width)
    {
        if (width == 0)
            return About(picture).Width > 0 ? picture : Services.Native.Png(picture);
        using var made = Upright(picture, width * 2, opaque: false);
        using var png = made?.Encode(SKEncodedImageFormat.Png, 100);
        return png?.ToArray();
    }

    // Mime is "" for kinds the server does not take.
    static (int Width, int Height, string Mime) About(byte[] picture)
    {
        using var data = SKData.CreateCopy(picture);
        using var codec = SKCodec.Create(data);
        return codec == null ? (0, 0, "") : (codec.Info.Width, codec.Info.Height, codec.EncodedFormat switch
        {
            SKEncodedImageFormat.Png => "image/png", SKEncodedImageFormat.Jpeg => "image/jpeg", SKEncodedImageFormat.Webp => "image/webp", _ => "",
        });
    }

    // Photos from a phone lie on their side and only say so; here they stand. Never made bigger.
    static SKBitmap? Upright(byte[] picture, int maxSide, bool opaque)
    {
        if (About(picture).Width == 0)
        {
            if (Services.Native.Png(picture) is not { } readable)
                return null;
            picture = readable;
        }
        using var data = SKData.CreateCopy(picture);
        using var codec = SKCodec.Create(data);
        using var raw = codec == null ? null : SKBitmap.Decode(codec);
        if (raw == null)
            return null;
        var (turn, flip) = codec!.EncodedOrigin switch
        {
            SKEncodedOrigin.TopRight => (0, true),
            SKEncodedOrigin.BottomRight => (180, false),
            SKEncodedOrigin.BottomLeft => (180, true),
            SKEncodedOrigin.LeftTop => (270, true),
            SKEncodedOrigin.RightTop => (90, false),
            SKEncodedOrigin.RightBottom => (90, true),
            SKEncodedOrigin.LeftBottom => (270, false),
            _ => (0, false),
        };
        var across = turn is 90 or 270;
        int w = across ? raw.Height : raw.Width, h = across ? raw.Width : raw.Height;
        var scale = Math.Min(1f, (float)maxSide / Math.Max(w, h));
        var made = new SKBitmap(new SKImageInfo(Math.Max(1, (int)Math.Round(w * scale)), Math.Max(1, (int)Math.Round(h * scale)), SKColorType.Rgba8888, opaque ? SKAlphaType.Opaque : SKAlphaType.Premul));
        using var canvas = new SKCanvas(made);
        canvas.Clear(opaque ? SKColors.White : SKColors.Transparent);
        canvas.Scale(scale);
        canvas.Translate(w / 2f, h / 2f);
        canvas.RotateDegrees(turn);
        if (flip)
            canvas.Scale(-1, 1);
        canvas.Translate(-raw.Width / 2f, -raw.Height / 2f);
        using var image = SKImage.FromBitmap(raw);
        canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        return made;
    }

    // Whatever kind of picture the clipboard holds (a Mac often has TIFF), as a PNG.
    public static byte[] Png(byte[] picture)
    {
        using var bitmap = SKBitmap.Decode(picture);
        if (bitmap == null)
            return Services.Native.Png(picture) ?? throw new InvalidOperationException("this kind of picture cannot be read");
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    public static void CopyPicture(byte[] picture)
    {
        if (!Services.Native.CopyPicture(Png(picture)))
            throw new InvalidOperationException("the clipboard did not take the picture.");
    }

    public static async Task<LottieVisualSource> Lottie(string name)
    {
        var source = new LottieVisualSource();
        await source.SetSourceAsync(new Uri("ms-appx:///Assets/Motion/" + name + ".json"));
        return source;
    }

    // The window, centred, as big as it needs to be and never bigger than the screen.
    public static void Place(Window window, double width, double height)
    {
        try
        {
            if (Services.Mac.Is)
            {
                nfg_window_look(HandleOf(window));
                nfg_window_place(HandleOf(window), width, height, 900, 600);
                nfg_window_front(HandleOf(window));
            }
            else
                window.AppWindow.Resize(Size((int)width, (int)height));
        }
        catch (Exception ex) { App.LogCrash("Place", ex); }
    }

    // Where it was, "x,y,width,height" in points from the top left; and back there if that is still on a screen.
    public static string Where(Window window)
    {
        if (!Services.Mac.Is)
            return "";
        nfg_window_where(HandleOf(window), out var x, out var y, out var w, out var h);
        return FormattableString.Invariant($"{x:0},{y:0},{w:0},{h:0}");
    }

    public static bool PutBack(Window window, string where)
    {
        var n = where.Split(',');
        if (Services.Mac.Is)
            nfg_window_look(HandleOf(window));
        return Services.Mac.Is && n.Length == 4 && n.All(p => int.TryParse(p, out _))
            && nfg_window_put(HandleOf(window), int.Parse(n[0]), int.Parse(n[1]), int.Parse(n[2]), int.Parse(n[3])) == 1;
    }

    // The window is moved by its own bar, and a double click makes it big, as on any Mac window.
    public static void Drag(Window window, UIElement bar)
    {
        if (!Services.Mac.Is)
            return;
        bar.PointerPressed += (_, _) => nfg_window_drag(HandleOf(window));
        // However the window is opened, it gets the dark bar.
        void Look(object sender, WindowActivatedEventArgs e)
        {
            window.Activated -= Look;
            nfg_window_look(HandleOf(window));
        }
        window.Activated += Look;
    }

    public static void Front(Window window)
    {
        window.Activate();
        if (Services.Mac.Is)
            nfg_window_front(HandleOf(window));
    }

    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public static nint HandleOf(Window window)
    {
        var native = window.GetType().GetProperty("NativeWindow", Any)!.GetValue(window)!;
        return (nint)native.GetType().GetProperty("Handle", Any)!.GetValue(native)!;
    }

    const string Lib = "nfg";
    [DllImport(Lib)] static extern void nfg_window_place(nint window, double w, double h, double minW, double minH);
    [DllImport(Lib)] static extern void nfg_window_where(nint window, out double x, out double y, out double w, out double h);
    [DllImport(Lib)] static extern int nfg_window_put(nint window, double x, double y, double w, double h);
    [DllImport(Lib)] static extern void nfg_window_front(nint window);
    [DllImport(Lib)] static extern void nfg_window_look(nint window);
    [DllImport(Lib)] static extern void nfg_window_drag(nint window);
}
