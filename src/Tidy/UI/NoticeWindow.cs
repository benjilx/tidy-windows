using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Tidy.App;
using Tidy.Core;

namespace Tidy.UI;

/// A note in the bottom right corner, above the clock: what Tidy did, with Undo. It never takes the
/// keyboard from what you're doing, and goes by itself unless you're pointing at it.
public sealed class NoticeWindow : Window
{
    static NoticeWindow? _up;
    readonly AppState _state;
    readonly DispatcherTimer _leave = new() { Interval = TimeSpan.FromSeconds(7) };
    readonly ContentControl _inside = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    Notice _notice;

    public static void Say(AppState state, Notice n)
    {
        _up?.Close();
        _up = new(state, n);
        _up.Closed += (w, _) => { if (ReferenceEquals(_up, w)) _up = null; };
        _up.Show();
    }

    public NoticeWindow(AppState state, Notice notice)
    {
        (_state, _notice) = (state, notice);
        Title = "Tidy";
        (Width, SizeToContent) = (384, SizeToContent.Height);
        (ShowInTaskbar, Topmost, ShowActivated, CanResize) = (false, true, false, false);
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];

        var card = Ui.Card(_inside, new(14, 12, 10, 12));
        card.BoxShadow = BoxShadows.Parse("0 6 18 0 #38000000");
        card.Margin = new(12, 8, 12, 16);
        Content = card;
        Fill();

        _leave.Tick += (_, _) => Close();
        PointerEntered += (_, _) => _leave.Stop();
        PointerExited += (_, _) => { if (!IsKeyboardFocusWithin) _leave.Start(); };
        SizeChanged += (_, _) => Place();
        Opened += (_, _) => { Place(); _leave.Start(); };
        Closed += (_, _) => _leave.Stop();
    }

    void Place()
    {
        if ((Screens.ScreenFromWindow(this) ?? Screens.Primary) is not { } s) return;
        var size = PixelSize.FromSize(ClientSize, s.Scaling);
        Position = new(s.WorkingArea.Right - size.Width, s.WorkingArea.Bottom - size.Height);
    }

    void Fill()
    {
        // "Tidied Downloads · 34 sorted · ..." reads better as a title with the numbers under it
        var cut = _notice.File is null ? _notice.Text.IndexOf(" · ", StringComparison.Ordinal) : -1;
        var title = Ui.Text(cut < 0 ? _notice.Text : _notice.Text[..cut], "strong", wrap: true);
        title.MaxLines = 2;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        var words = Ui.Stack(1, title);
        if (cut >= 0) words.Children.Add(Ui.Text(_notice.Text[(cut + 3)..], "small soft", wrap: true));
        if (_notice.Detail is { } d) words.Children.Add(Ui.Text(d, "small soft", wrap: true));
        words.VerticalAlignment = VerticalAlignment.Center;
        var close = Ui.IconButton("Close", "Close", Close, 14);
        close.VerticalAlignment = VerticalAlignment.Top;
        close.Margin = new(8, 0, 0, 0);
        var top = Ui.Columns("Auto,*,Auto", Picture(), words, close);
        var all = Ui.Stack(10, top);
        if (_notice.Run is not null)
        {
            var buttons = Ui.Row(8);
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            buttons.Margin = new(0, 0, 4, 0);
            if (_notice.File is not null) buttons.Children.Add(Ui.Button("Name it myself", StartNaming));
            buttons.Children.Add(Ui.Button("Undo", async () => await Undo()));
            all.Children.Add(buttons);
        }
        _inside.Content = all;
    }

    /// The picture itself when a picture was named, so you can see it got it right.
    Control Picture()
    {
        if (_notice.File is { } f && DocText.ImageExts.Contains(Rules.SplitExt(Path.GetFileName(f)).Ext))
        {
            try
            {
                using var s = File.OpenRead(f);
                var picture = Bitmap.DecodeToWidth(s, 288);
                // most screenshots are as white as the note, so the picture gets an edge
                var image = new Border { CornerRadius = new(4), ClipToBounds = true, Child = new Image { Source = picture, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top } };
                var edge = new Border { CornerRadius = new(4), BorderThickness = new(1) }.Themed(Border.BorderBrushProperty, "Edge");
                return new Panel { Width = 72, Height = 48, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 2, 12, 0), Children = { image, edge } };
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { }
        }
        return new TidyMark(24) { Margin = new(2, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center }.Themed(TidyMark.FilesProperty, "Ink");
    }

    async Task Undo()
    {
        if (_notice.Run is not { } run) return;
        _leave.Stop();
        _notice = AppState.After(await _state.Undo(run));
        Fill();
        _leave.Start();
    }

    // ---- your own name

    void StartNaming()
    {
        _leave.Stop();
        var file = _notice.File!;
        var name = Path.GetFileName(file);
        var box = new TextBox { Text = ScreenshotNames.Split(Rules.SplitExt(name).Stem).Words };
        AutomationProperties.SetName(box, "New name");
        async void Save()
        {
            if (await _state.NameIt(file, box.Text ?? "") is not { } now) { box.SelectAll(); box.Focus(); return; }
            _notice = new(Rules.SplitExt(Path.GetFileName(now)).Stem, Detail: "Named by you");
            Fill();
            _leave.Start();
        }
        void Cancel() { Fill(); _leave.Start(); }
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Save(); } else if (e.Key == Key.Escape) { e.Handled = true; Cancel(); } };
        var buttons = Ui.Row(8, Ui.Button("Cancel", Cancel), Ui.Button("Save", Save, "main"));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        var all = Ui.Stack(10, Ui.Text("Name it yourself", "strong"), box, buttons);
        all.Margin = new(0, 0, 4, 0);
        _inside.Content = all;
        Activate();
        box.Focus();
        box.SelectAll();
    }
}
