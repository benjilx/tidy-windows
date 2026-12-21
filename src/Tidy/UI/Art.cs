using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Tidy.Core;

namespace Tidy.UI;

/// Tidy's own icons: one line weight, round caps, drawn on a 24 grid.
public static class Icons
{
    static string Box(double x0, double y0, double x1, double y1, double r) =>
        FormattableString.Invariant($"M{x0 + r},{y0} H{x1 - r} A{r},{r} 0 0 1 {x1},{y0 + r} V{y1 - r} A{r},{r} 0 0 1 {x1 - r},{y1} H{x0 + r} A{r},{r} 0 0 1 {x0},{y1 - r} V{y0 + r} A{r},{r} 0 0 1 {x0 + r},{y0} Z ");
    static string Ring(double x, double y, double r) =>
        FormattableString.Invariant($"M{x - r},{y} A{r},{r} 0 1 0 {x + r},{y} A{r},{r} 0 1 0 {x - r},{y} Z ");

    const string Corners = "M3,8 V3 H8 M16,3 H21 V8 M21,16 V21 H16 M8,21 H3 V16 ";

    static readonly Dictionary<string, Geometry> Cache = [];

    static string Path(string name) => name switch
    {
        nameof(Category.Screenshots) => Corners + Box(8, 8.5, 16, 15.5, 1.6) + "M8,11 H16",
        nameof(Category.ScreenRecordings) => Corners + Ring(12, 12, 4) + Ring(12, 12, 1),
        nameof(Category.Images) => Box(3, 4.5, 21, 19.5, 3) + "M3.6,17 L9,11.5 L13,15.4 L15.5,13 L20.4,17.4 " + Ring(16, 9, 1.4),
        nameof(Category.Documents) => "M6,3 H14 L19,8 V21 H6 Z M14,3 V8 H19 M9.5,12.5 H15.5 M9.5,16.5 H13.5",
        nameof(Category.Spreadsheets) => Box(3, 4, 21, 20, 3) + "M3,9.5 H21 M3,14.75 H21 M9.5,4 V20",
        nameof(Category.Presentations) => Box(3, 3.5, 21, 15, 2.5) + "M12,15 V18.5 M8,21 L12,18.5 L16,21 M8,11.5 V10 M12,11.5 V7.5 M16,11.5 V9",
        nameof(Category.Video) => Box(3, 5, 21, 19, 3.5) + "M10,9 V15 L15.4,12 Z",
        nameof(Category.Audio) => "M4.5,9.5 V14.5 M8.25,6.5 V17.5 M12,4 V20 M15.75,7.5 V16.5 M19.5,10 V14",
        nameof(Category.Archives) => Box(3, 4, 21, 8.5, 1.5) + "M4.5,8.5 V18 A2,2 0 0 0 6.5,20 H17.5 A2,2 0 0 0 19.5,18 V8.5 M10,12.5 H14",
        nameof(Category.Installers) => "M12,3 V13.5 M8,9.7 L12,13.7 L16,9.7 M4,14 V20 H20 V14",
        nameof(Category.Code) => "M8,6.5 L2.8,12 L8,17.5 M16,6.5 L21.2,12 L16,17.5 M13.6,5 L10.4,19",
        nameof(Category.Fonts) => "M2.5,19.5 L7.5,4.5 L12.5,19.5 M4.6,14 H10.4 " + Ring(17.1, 15.85, 3.4) + "M20.6,11.8 V19.6",
        nameof(Category.Other) => Ring(5.5, 12, .5) + Ring(12, 12, .5) + Ring(18.5, 12, .5),
        "Desktop" => Box(3, 4, 21, 16, 2.5) + "M9,20 H15 M12,16 V20",
        "Downloads" => "M12,4 V15 M7.5,10.5 L12,15 L16.5,10.5 M5,19.5 H19",
        "Folder" => "M3,7 A2,2 0 0 1 5,5 H9.5 L11.5,7.5 H19 A2,2 0 0 1 21,9.5 V17 A2,2 0 0 1 19,19 H5 A2,2 0 0 1 3,17 Z",
        "Recent" => Ring(12, 12, 8.5) + "M12,7.5 V12 L15,14",
        "Settings" => "M4,8 H13.2 M18.8,8 H20 M4,16 H6.2 M11.8,16 H20 " + Ring(16, 8, 2.8) + Ring(9, 16, 2.8),
        "Bin" => "M4.5,6.5 H19.5 M9,6.5 V4.5 H15 V6.5 M6.5,6.5 L7.4,20 H16.6 L17.5,6.5 M10.3,10.5 V16 M13.7,10.5 V16",
        "Rename" => "M9,6 H4.5 A1.5,1.5 0 0 0 3,7.5 V16.5 A1.5,1.5 0 0 0 4.5,18 H9 M15,6 H19.5 A1.5,1.5 0 0 1 21,7.5 V16.5 A1.5,1.5 0 0 1 19.5,18 H15 M12,3.5 V20.5 M10,3.5 H14 M10,20.5 H14",
        "Check" => "M5,12.5 L10,17.5 L19.5,7",
        "Close" => "M7,7 L17,17 M17,7 L7,17",
        _ => throw new ArgumentException(name),
    };

    public static Geometry Of(string name) => Cache.TryGetValue(name, out var g) ? g : Cache[name] = Geometry.Parse(Path(name));
}

/// One line icon in the current text color.
public sealed class Icon : Control
{
    public static readonly StyledProperty<IBrush?> InkProperty = AvaloniaProperty.Register<Icon, IBrush?>(nameof(Ink));
    readonly Geometry _shape;
    readonly double _weight;

    static Icon() => AffectsRender<Icon>(InkProperty, TextElement.ForegroundProperty);

    public IBrush? Ink { get => GetValue(InkProperty); set => SetValue(InkProperty, value); }

    public Icon(string name, double size = 18, double weight = 1.4)
    {
        (_shape, _weight) = (Icons.Of(name), weight);
        (Width, Height) = (size, size);
    }

    public override void Render(DrawingContext c)
    {
        var u = Width / 24;
        using (c.PushTransform(Matrix.CreateScale(u, u)))
            c.DrawGeometry(null, new Pen(Ink ?? GetValue(TextElement.ForegroundProperty), _weight / u, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), _shape);
    }
}

/// Tidy's folder: flat and two-tone, a darker back with a tab, a front in the lid's blue, and the kind
/// of file it holds drawn on the front one shade darker.
public sealed class FolderArt : Control
{
    static readonly IBrush Front = Brush("#0A84FF"), Back = Brush("#086FD6"), Mark = Brush("#075CB3");
    static IBrush Brush(string hex) => new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse(hex));
    readonly Geometry? _mark;

    public FolderArt(string? kind = null, double width = 56)
    {
        _mark = kind is null ? null : Icons.Of(kind);
        (Width, Height) = (width, Math.Round(width * .76));
    }

    public override void Render(DrawingContext c)
    {
        double w = Width, h = Height, r = w * .085, tab = h * .11, top = h * .22;
        c.DrawRectangle(Back, null, new RoundedRect(new(0, 0, w * .42, tab + r * 2), r * .9));
        c.DrawRectangle(Back, null, new RoundedRect(new(0, tab, w, h - tab), r));
        c.DrawRectangle(Front, null, new RoundedRect(new(0, top, w, h - top), r));
        if (_mark is null) return;
        double size = w * .34, u = size / 24;
        using (c.PushTransform(Matrix.CreateScale(u, u) * Matrix.CreateTranslation((w - size) / 2, top + (h - top - size) / 2)))
            c.DrawGeometry(null, new Pen(Mark, Math.Max(1.3, size / 24 * 2.1) / u, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), _mark);
    }
}

/// The bin, in the folder's flat two-tone, grey so it never reads as a place files are kept.
public sealed class BinArt : Control
{
    static readonly Color Body = Color.Parse("#A9ADB3"), Lid = Color.Parse("#8E939A"), Rib = Color.Parse("#868B92");

    public BinArt(double width = 56) => (Width, Height) = (width, Math.Round(width * .76));

    public override void Render(DrawingContext c)
    {
        double w = Width, h = Height, bw = h * .78, x = (w - bw) / 2, lid = h * .13;
        var lidBrush = new SolidColorBrush(Lid);
        c.DrawRectangle(lidBrush, null, new RoundedRect(new(w / 2 - bw * .19, 0, bw * .38, lid * 1.4), h * .05));
        var body = new StreamGeometry();
        using (var g = body.Open())
        {
            double y = h * .16, r = h * .1, inset = bw * .1;
            g.BeginFigure(new(x + bw * .04, y), true);
            g.LineTo(new(x + bw * .96, y));
            g.LineTo(new(x + bw - inset, h - r));
            g.QuadraticBezierTo(new(x + bw - inset, h), new(x + bw - inset - r, h));
            g.LineTo(new(x + inset + r, h));
            g.QuadraticBezierTo(new(x + inset, h), new(x + inset, h - r));
            g.EndFigure(true);
        }
        c.DrawGeometry(new SolidColorBrush(Body), null, body);
        c.DrawRectangle(lidBrush, null, new RoundedRect(new(x - bw * .05, h * .08, bw * 1.1, lid), lid / 2));
        var pen = new Pen(new SolidColorBrush(Rib), Math.Max(1.3, w * .034), lineCap: PenLineCap.Round);
        foreach (var t in new[] { .34, .5, .66 })
            c.DrawLine(pen, new(x + bw * (.5 + (t - .5) * 1.08), h * .38), new(x + bw * t, h * .82));
    }
}

/// The Tidy mark: a lid laid across three upright files.
public sealed class TidyMark : Control
{
    public static readonly StyledProperty<IBrush?> FilesProperty = AvaloniaProperty.Register<TidyMark, IBrush?>(nameof(Files));
    static readonly IBrush Lid = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#0A84FF"));

    static TidyMark() => AffectsRender<TidyMark>(FilesProperty);
    public IBrush? Files { get => GetValue(FilesProperty); set => SetValue(FilesProperty, value); }

    public TidyMark(double width) => (Width, Height) = (width, Math.Round(width * 544 / 640));

    public override void Render(DrawingContext c)
    {
        var s = Width / 640;
        foreach (var x in new[] { 260.0, 348, 436 })
            c.DrawRectangle(Files, null, new RoundedRect(new((x - 64) * s, 160 * s, 72 * s, 384 * s), 24 * s));
        c.DrawRectangle(Lid, null, new RoundedRect(new(0, 0, 640 * s, 144 * s), 48 * s));
    }
}
