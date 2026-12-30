using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace NoFilterGPT.Code.Controls;

// Puts its children next to each other and goes on in a new line when there is no room, so no button is cut off.
public sealed partial class WrapRow : Panel
{
    public double Gap { get; set; } = 8;

    Size Place(double width, Action<UIElement, Rect>? put)
    {
        double x = 0, y = 0, tall = 0, wide = 0;
        foreach (var child in Children)
        {
            var size = child.DesiredSize;
            if (size.Width == 0 && size.Height == 0)
                continue;
            if (x > 0 && x + size.Width > width)
                (x, y, tall) = (0, y + tall + Gap, 0);
            put?.Invoke(child, new Rect(x, y, Math.Min(size.Width, Math.Max(width, 0)), size.Height));
            wide = Math.Max(wide, x + size.Width);
            x += size.Width + Gap;
            tall = Math.Max(tall, size.Height);
        }
        return new Size(double.IsInfinity(width) ? wide : Math.Min(wide, width), y + tall);
    }

    protected override Size MeasureOverride(Size room)
    {
        foreach (var child in Children)
            child.Measure(new Size(room.Width, double.PositiveInfinity));
        return Place(room.Width, null);
    }

    protected override Size ArrangeOverride(Size room)
    {
        Place(room.Width, (child, at) => child.Arrange(at));
        return room;
    }
}
