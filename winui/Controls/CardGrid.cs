using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace NoFilterGPT.Code.Controls;

// Cards of the same width, as many next to each other as fit. The cards of one line are equally high.
public sealed partial class CardGrid : Panel
{
    public double Least { get; set; } = 220;
    public double Gap { get; set; } = 12;

    (int Columns, double Width) Fit(double room)
    {
        if (double.IsInfinity(room) || room <= 0)
            room = Least * 4 + Gap * 3;
        var columns = Math.Max(1, (int)((room + Gap) / (Least + Gap)));
        return (columns, (room - Gap * (columns - 1)) / columns);
    }

    protected override Size MeasureOverride(Size room)
    {
        var (columns, width) = Fit(room.Width);
        double high = 0, line = 0;
        for (var i = 0; i < Children.Count; i++)
        {
            Children[i].Measure(new Size(width, double.PositiveInfinity));
            line = Math.Max(line, Children[i].DesiredSize.Height);
            if ((i + 1) % columns == 0 || i == Children.Count - 1)
            {
                high += line + (high > 0 ? Gap : 0);
                line = 0;
            }
        }
        return new Size(columns * width + Gap * (columns - 1), high);
    }

    protected override Size ArrangeOverride(Size room)
    {
        var (columns, width) = Fit(room.Width);
        double y = 0;
        for (var first = 0; first < Children.Count; first += columns)
        {
            var row = Children.Skip(first).Take(columns).ToList();
            var tall = row.Max(c => c.DesiredSize.Height);
            for (var i = 0; i < row.Count; i++)
                row[i].Arrange(new Rect(i * (width + Gap), y, width, tall));
            y += tall + Gap;
        }
        return room;
    }
}
