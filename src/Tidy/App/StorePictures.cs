#if PREVIEW
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Tidy.Core;
using Tidy.UI;

namespace Tidy.App;

/// The pictures for the Microsoft Store page, 3840 x 2160: the real screens, in a Windows 11 window.
/// The ones that count are drawn on Windows, with its own font.
static class StorePictures
{
    const double Wide = 1920, High = 1080, Scale = 1.25;
    static string _out = "";

    public static async Task All(string folder)
    {
        _out = folder;

        Look(ThemeVariant.Light);
        var s = Preview.Pc("store");
        var w = await Open(s);
        await Save("1-look-first", InWindow(w));

        w = await Open(s);
        await Preview.Click(w, Preview.Named(w, "Tidy Downloads"));
        await Preview.Settled(w);
        await Save("2-tidied", InWindow(w));

        // the note, big enough to read, with the screenshot it named
        s = Preview.Pc("store-note");
        var shot = Path.Combine(s.Places.Screenshots, "weekly-sync-summary 2026-12-20 094122.png");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "store-screenshot.png"), shot);
        var named = new Run(RunKind.ScreenshotName, "x", s.Places.Screenshots, [new(OpKind.Rename, Path.Combine(s.Places.Screenshots, "Screenshot 2026-12-20 094122.png"), shot)]);
        var n = new NoticeWindow(s, new(Path.GetFileNameWithoutExtension(shot), named, shot, "Was Screenshot 2026-12-20 094122"));
        n.Show();
        var card = Take(n);
        (card.Width, card.Margin) = (360, new(0));
        await Save("3-names-screenshots", Bigger(card, 3));

        s = Preview.Pc("store-welcome", welcomed: false);
        s.Change(s.Settings with { NameScreenshots = true, RenameDownloads = true, SortDownloads = true });
        w = new MainWindow(s);
        w.Show();
        await Save("4-on-its-own", InWindow(w));

        s = Preview.Pc("store-recent");
        void Did(RunKind kind, string title, double hoursAgo, bool undone = false) => s.History.Add(new(kind, title, s.Places.Downloads, []) { Date = DateTime.Now.AddHours(-hoursAgo), Undone = undone });
        Did(RunKind.Cleanup, "Tidied Desktop · 5 sorted", 50);
        Did(RunKind.DownloadName, "document (3).pdf → stripe-invoice-1043-nov-2026.pdf", 27);
        Did(RunKind.AutoSort, "podcast-ep-12.mp3 → Audio", 26, undone: true);
        Did(RunKind.ScreenshotName, "Screenshot 2026-12-20 094122.png → weekly-sync-summary 2026-12-20 094122.png", 5);
        Did(RunKind.AutoSort, "3 downloads sorted", 2);
        Did(RunKind.Cleanup, "Tidied Downloads · 20 sorted · 6 to the Recycle Bin", .2);
        w = await Open(s);
        await Preview.Click(w, Preview.Named(w, "Recent"));
        await Save("5-undo-anything", InWindow(w));

        Look(ThemeVariant.Dark);
        w = await Open(Preview.Pc("store-dark"));
        await Preview.Click(w, Preview.Named(w, "Documents"));
        await Save("6-dark", InWindow(w));
    }

    static void Look(ThemeVariant v) => Application.Current!.RequestedThemeVariant = v;

    static async Task<MainWindow> Open(AppState s)
    {
        var w = new MainWindow(s);
        w.Show();
        await Preview.Settled(w);
        return w;
    }

    /// What's inside a window, out of it, so it can be drawn at any size without going soft.
    static Control Take(Window w)
    {
        var inside = (Control)w.Content!;
        w.Content = null;
        w.Close();
        return inside;
    }

    static Control Bigger(Control c, double by) => new LayoutTransformControl
    {
        LayoutTransform = new ScaleTransform(by, by), Child = c,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    static Control InWindow(MainWindow w)
    {
        using var icon = AssetLoader.Open(new("avares://Tidy/Assets/Tidy.png"));
        var name = Ui.Text("Tidy", "small");
        name.VerticalAlignment = VerticalAlignment.Center;
        var mark = new Image { Source = new Bitmap(icon), Width = 16, Height = 16, Margin = new(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapInterpolationMode(mark, BitmapInterpolationMode.HighQuality);
        var bar = Ui.Columns("Auto,*,Auto,Auto,Auto", mark, name, Glyph("M0,5 H10"), Glyph("M1.5,0.5 H8.5 A1,1 0 0 1 9.5,1.5 V8.5 A1,1 0 0 1 8.5,9.5 H1.5 A1,1 0 0 1 0.5,8.5 V1.5 A1,1 0 0 1 1.5,0.5 Z"), Glyph("M0,0 L10,10 M10,0 L0,10"));
        bar.Height = 32;
        DockPanel.SetDock(bar, Dock.Top);
        var inside = new Border { CornerRadius = new(8), ClipToBounds = true, Child = new DockPanel { Children = { bar, Take(w) } } }.Themed(Border.BackgroundProperty, "Window");
        var edge = new Border { CornerRadius = new(8), BorderThickness = new(1), BorderBrush = new SolidColorBrush(Color.Parse("#30000000")), IsHitTestVisible = false };
        return Bigger(new Border { Width = 1020, Height = 752, CornerRadius = new(8), BoxShadow = BoxShadows.Parse("0 24 56 0 #59000A2E, 0 2 12 0 #33000A2E"), Child = new Panel { Children = { inside, edge } } }, Scale);
    }

    static Control Glyph(string path) => new Panel
    {
        Width = 46,
        Children = { new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(path), StrokeThickness = 1, Width = 10, Height = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }.Themed(Avalonia.Controls.Shapes.Shape.StrokeProperty, "Ink") },
    };

    static async Task Save(string name, Control what)
    {
        var stage = new Window { Width = Wide, Height = High, Content = new Panel { Children = { new Hills(), what } } };
        stage.Show();
        stage.SetRenderScaling(2);
        for (var i = 0; i < 12; i++) { await Task.Delay(20); Dispatcher.UIThread.RunJobs(); }
        WriteableBitmap? picture = null;
        for (var i = 0; i < 50 && picture is null; i++)
        {
            stage.InvalidateVisual();
            await Task.Delay(20); Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            picture = stage.CaptureRenderedFrame();
        }
        if (picture is null) throw new InvalidOperationException($"{name} was never drawn");
        picture.Save(Path.Combine(_out, name + ".png"), PngBitmapEncoderOptions.Default);
        Console.WriteLine($"{name}: {picture.PixelSize}");
        stage.Close();
    }

    /// Tidy's blue hills, the same mood as the pictures on tidy.here.
    sealed class Hills : Control
    {
        public override void Render(DrawingContext c)
        {
            var dark = ActualThemeVariant == ThemeVariant.Dark;
            c.FillRectangle(Down(dark ? "#050B1F" : "#0B2A7A", dark ? "#12357F" : "#4F8FE8"), new(Bounds.Size));
            Hill(c, 430, -120, 150, dark ? "#0E2C70" : "#3E7CE0", dark ? "#081A48" : "#1B4FC0");
            Hill(c, 690, 110, -130, dark ? "#0B2666" : "#2F6CDB", dark ? "#06143A" : "#123FA8");
            Hill(c, 900, -90, 80, dark ? "#0A215A" : "#2560D2", dark ? "#040E2A" : "#0B2F8C");
        }

        void Hill(DrawingContext c, double y, double rise, double fall, string top, string bottom)
        {
            var g = new StreamGeometry();
            using (var p = g.Open())
            {
                p.BeginFigure(new(0, y), true);
                p.CubicBezierTo(new(Bounds.Width * .33, y + rise), new(Bounds.Width * .62, y + fall), new(Bounds.Width, y + (rise + fall) / 2));
                p.LineTo(new(Bounds.Width, Bounds.Height));
                p.LineTo(new(0, Bounds.Height));
                p.EndFigure(true);
            }
            c.DrawGeometry(Down(top, bottom), null, g);
        }

        static LinearGradientBrush Down(string top, string bottom) => new()
        {
            StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(0, 1, RelativeUnit.Relative),
            GradientStops = { new(Color.Parse(top), 0), new(Color.Parse(bottom), 1) },
        };
    }
}
#endif
