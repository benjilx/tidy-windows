using Avalonia;
using Avalonia.Controls;

namespace Tidy.UI;

/// Tiles in even columns that fill the row, so the first and last line up with what's under them.
sealed class TilePanel : Panel
{
    const double Least = 108, Tall = 96, Gap = 4;

    static (int Columns, double Wide) Fit(double width)
    {
        var n = Math.Max(1, (int)((width + Gap) / (Least + Gap)));
        return (n, (width - Gap * (n - 1)) / n);
    }

    protected override Size MeasureOverride(Size room)
    {
        var (n, wide) = Fit(room.Width);
        var seen = 0;
        foreach (var c in Children) { c.Measure(new(wide, Tall)); if (c.IsVisible) seen++; }
        var rows = (seen + n - 1) / n;
        return new(room.Width, rows == 0 ? 0 : rows * (Tall + Gap) - Gap);
    }

    protected override Size ArrangeOverride(Size size)
    {
        var (n, wide) = Fit(size.Width);
        var i = 0;
        foreach (var c in Children)
        {
            if (!c.IsVisible) continue;
            c.Arrange(new(i % n * (wide + Gap), i / n * (Tall + Gap), wide, Tall));
            i++;
        }
        return size;
    }
}

/// A list only as tall as its rows, and when it can't show them all, never one cut in half.
sealed class WholeRows : Decorator
{
    public const double RowHeight = 48;
    readonly int _rows;
    readonly double _around;

    /// The height of its first few rows, which is as small as a list should ever get.
    public double Least => _around + Math.Min(_rows, 3) * RowHeight;

    /// around: everything in the card that isn't a row.
    public WholeRows(int rows, double around, Control child) => (_rows, _around, Child) = (rows, around, child);

    protected override Size MeasureOverride(Size room)
    {
        var fit = double.IsInfinity(room.Height) ? _rows : Math.Max(1, (int)((room.Height - _around) / RowHeight));
        var h = Math.Min(room.Height, _around + Math.Min(_rows, fit) * RowHeight);
        Child!.Measure(new(room.Width, h));
        return new(Child.DesiredSize.Width, h);
    }
}

/// The piles on top and the list under them. On a small screen, where that would leave the list only a
/// row or two, the whole page scrolls instead of squeezing it.
sealed class PilesAndList : Decorator
{
    public const double Edge = 32;
    readonly Control _piles;
    readonly ContentControl _list;
    readonly DockPanel _all;

    public PilesAndList(Control piles, ContentControl list)
    {
        (_piles, _list) = (piles, list);
        DockPanel.SetDock(piles, Dock.Top);
        // the scroll bar belongs at the window's edge, not on top of the list
        _all = new DockPanel { Children = { piles, list }, Margin = new(0, 0, Edge, Edge) };
        Margin = new(0, 0, -Edge, 0);
        Child = new ScrollViewer { Content = _all };
    }

    protected override Size MeasureOverride(Size room)
    {
        _piles.Measure(new(room.Width - Edge, double.PositiveInfinity));
        _all.Height = Math.Max(room.Height - Edge, _piles.DesiredSize.Height + ((_list.Content as WholeRows)?.Least ?? 0));
        return base.MeasureOverride(room);
    }
}
