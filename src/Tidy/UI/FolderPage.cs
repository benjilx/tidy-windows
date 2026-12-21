using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Tidy.App;
using Tidy.Core;

namespace Tidy.UI;

/// One folder: what goes where, the files inside each pile, and one button that does it.
public sealed class FolderPage : UserControl
{
    readonly AppState _state;
    readonly string _name;
    readonly DockPanel _body = new() { Margin = new(32, 24, 32, 0) };
    readonly TextBlock _title, _line = Ui.Text("", "soft");
    readonly Button _tidy;
    readonly StackPanel _actions = new() { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new(16, 0, 0, 0) };
    readonly ProgressBar _bar = new() { Height = 3, MinHeight = 3, Opacity = 0, Margin = new(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly ContentControl _rest = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    readonly Dictionary<string, (Button Tile, TextBlock Count)> _tiles = [];
    ContentControl _list = new();
    PilesAndList? _both;
    CleanupPlan? _plan;
    string _picked = "";
    bool _busy;

    public string Root { get; }
    /// For the preview pictures and tests: the look or the tidy that's under way.
    public Task Work { get => _work; private set { _work = value; _ = Note(value); } }
    Task _work = Task.CompletedTask;

    /// Nothing waits for the work in the real app, so anything unexpected goes in the problems log
    /// instead of vanishing.
    static async Task Note(Task work)
    {
        try { await work; }
        catch (Exception e) { FileProblem.Log?.Invoke($"window | {e.GetType().Name} | {e.Message} | {e.StackTrace?.ReplaceLineEndings(" ")}"); }
    }

    public FolderPage(AppState state, string root)
    {
        (_state, Root, _name) = (state, root, state.Places.NameOf(root));
        _title = Ui.Text(_name, "h1");
        _line.Margin = new(0, 2, 0, 0);
        _tidy = Ui.Button(_name is "Desktop" or "Downloads" ? $"Tidy {_name}" : "Tidy this folder", () => Work = Apply(), "main");
        var head = Ui.Columns("*,Auto", Ui.Stack(0, _title, _line), _actions);
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(_bar, Dock.Top);
        _body.Children.AddRange([head, _bar, _rest]);
        Content = _body;
        Look();
    }

    public void Look() { if (!_busy) Work = LookNow(); }

    async Task LookNow()
    {
        _busy = true;
        _actions.IsHitTestVisible = false;
        try
        {
            var scan = _state.Scan(Root);
            // most looks are over before you'd notice, so only a slow one says so
            if (await Task.WhenAny(scan, Task.Delay(250)) != scan)
            {
                _title.Text = _name;
                _line.Text = "Looking through your files…";
                _actions.Children.Clear();
                Progress(null);
            }
            _plan = new(await scan);
            ShowPlan();
        }
        catch (Exception e) when (FileProblem.IsExpected(e))
        {
            _line.Text = "";
            _rest.Content = Empty("Tidy can’t read this folder", e.Message);
        }
        finally { _busy = false; _actions.IsHitTestVisible = true; Progress(0); }
    }

    /// null: working, no telling how long. 0: hidden.
    void Progress(double? part)
    {
        _bar.IsIndeterminate = part is null;
        _bar.Value = (part ?? 0) * 100;
        _bar.Opacity = part == 0 ? 0 : 1;
    }

    // ---- what will happen

    void ShowPlan()
    {
        _title.Text = _name;
        _tiles.Clear();
        _picked = "";
        if (_plan is null || (_plan.IsEmpty && !_plan.Scan.Flagged.Any()))
        {
            _line.Text = "Nothing to sort";
            _actions.Children.Clear();
            _actions.Children.Add(Ui.Button("Open folder", () => Platform.Shell.OpenFolder(Root)));
            _rest.Content = Empty(_state.Places.IsTidy(Root), "New files will show up here.");
            return;
        }
        _actions.Children.Clear();
        _actions.Children.Add(_tidy);
        var tiles = new TilePanel { Margin = new(0, 10, 0, 16) };
        if (_plan.Scan.Flagged.Any()) tiles.Children.Add(Tile("Recycle Bin", new BinArt(52)));
        // every folder a file could still go to. One with nothing in it stays hidden, so a file you take
        // out of the Recycle Bin pile always has a folder to show up in
        foreach (var c in Categories.All.Where(c => _plan.Scan.Items.Any(i => i.Category == c))) tiles.Children.Add(Tile(c.FolderName(), new FolderArt(c.ToString(), 52)));
        // a new one every time: the last look's page still holds the old one
        _list = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
        _rest.Content = _both = new PilesAndList(tiles, _list);
        Count();
        Pick(_tiles.First(t => t.Value.Tile.IsVisible).Key);
    }

    Button Tile(string name, Control art)
    {
        art.HorizontalAlignment = HorizontalAlignment.Center;
        var count = Ui.Text("", "small soft");
        count.HorizontalAlignment = HorizontalAlignment.Center;
        var label = Ui.Text(name, "small");
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.Margin = new(0, 8, 0, 0);
        var b = Ui.Wire(new Button { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Content = new StackPanel { Children = { art, label, count }, VerticalAlignment = VerticalAlignment.Center } }, () => Pick(name), "tile");
        _tiles[name] = (b, count);
        return b;
    }

    IReadOnlyList<FileItem> FilesIn(string pile) => pile == "Recycle Bin"
        ? [.. _plan!.Scan.Flagged.OrderBy(i => i.Flag!.Kind).ThenByDescending(i => i.Bytes)]
        : _plan!.ByFolder.FirstOrDefault(f => f.Folder.FolderName() == pile).Files ?? [];

    bool Ticked(FileItem it, string pile) => pile == "Recycle Bin" ? _plan!.Bin.Contains(it.Path) : !_plan!.Stay.Contains(it.Path);

    void Tick(FileItem it, string pile, bool on)
    {
        var set = pile == "Recycle Bin" ? _plan!.Bin : _plan!.Stay;
        if (on == (pile == "Recycle Bin")) set.Add(it.Path); else set.Remove(it.Path);
        Count();
    }

    /// The numbers under each pile and the line under the title always say what the button will do.
    void Count()
    {
        int sort = _plan!.ToMove.Count, bin = _plan.ToBin.Count;
        foreach (var (name, (tile, count)) in _tiles)
        {
            var files = FilesIn(name);
            var on = files.Count(f => Ticked(f, name));
            tile.IsVisible = files.Count > 0;
            count.Text = on == files.Count ? Fmt.Count(on, "file") : $"{on:N0} of {files.Count:N0}";
            AutomationProperties.SetName(tile, $"{name}, {count.Text}");
        }
        var parts = new List<string>();
        if (sort > 0) parts.Add($"{Fmt.Count(sort, "file")} to sort");
        if (bin > 0) parts.Add($"{bin:N0} for the Recycle Bin ({Fmt.Bytes(_plan.BinBytes)})");
        _line.Text = parts.Count == 0 ? "Nothing checked" : string.Join(" · ", parts);
        _tidy.IsEnabled = !_plan.IsEmpty;
    }

    void Pick(string pile)
    {
        if (_picked == pile) return;
        _picked = pile;
        foreach (var (name, (tile, _)) in _tiles) tile.Classes.Set("on", name == pile);
        var files = FilesIn(pile);
        var rows = new ItemsControl
        {
            ItemsSource = files,
            ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel()),
            ItemTemplate = new FuncDataTemplate<FileItem>((it, _) => it is null ? null : FileRow(it, pile)),
        };
        var head = Ui.Text(pile == "Recycle Bin" ? "Going to the Recycle Bin. Uncheck anything you want to keep." : $"Going into {pile}. Uncheck anything you want to leave here.", "small soft");
        (head.Height, head.Margin) = (16, new(16, 11));
        var line = new Border { Classes = { "line" } };
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(line, Dock.Top);
        var card = Ui.Card(new DockPanel { Children = { head, line, new ScrollViewer { Content = rows, Padding = new(0, 4) } } });
        // the words on top (38), the line (1), the room around the rows (8), and the card's edge (2)
        _list.Content = new WholeRows(files.Count, 49, card) { VerticalAlignment = VerticalAlignment.Top };
        _both?.InvalidateMeasure();
    }

    Control FileRow(FileItem it, string pile)
    {
        var box = new CheckBox { IsChecked = Ticked(it, pile), Margin = new(0, 0, 12, 0) };
        AutomationProperties.SetName(box, it.Name);
        box.IsCheckedChanged += (_, _) => Tick(it, pile, box.IsChecked == true);
        var words = Ui.Stack(0, Ui.Text(it.Name, "file"), Ui.Text(pile == "Recycle Bin" ? it.Flag!.Detail : $"From {Fmt.Day(it.Created < it.Modified ? it.Modified : it.Created)}", "small soft"));
        words.VerticalAlignment = VerticalAlignment.Center;
        var size = Ui.Text(it.OnlineOnly ? "In OneDrive" : Fmt.Bytes(it.Bytes), "small soft");
        size.VerticalAlignment = VerticalAlignment.Center;
        size.Margin = new(16, 0, 0, 0);
        var row = Ui.Columns("Auto,*,Auto", box, words, size);
        row.Background = Brushes.Transparent;
        row.Margin = new(16, 0);
        row.Height = WholeRows.RowHeight;
        // the whole row ticks, not just the box
        row.PointerPressed += (_, e) => { if (e.GetCurrentPoint(row).Properties.IsLeftButtonPressed) box.IsChecked = box.IsChecked != true; };
        return row;
    }

    static Control Empty(string title, string detail)
    {
        var art = new FolderArt(null, 72) { HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 16) };
        var t = Ui.Text(title, "h2"); t.HorizontalAlignment = HorizontalAlignment.Center;
        var d = Ui.Text(detail, "soft", wrap: true); d.HorizontalAlignment = HorizontalAlignment.Center; d.TextAlignment = TextAlignment.Center; d.MaxWidth = 420;
        var s = Ui.Stack(4, art, t, d);
        s.VerticalAlignment = VerticalAlignment.Center;
        s.Margin = new(0, 0, 0, 80);
        return s;
    }

    // ---- doing it

    async Task Apply()
    {
        if (_busy || _plan is null || _plan.IsEmpty) return;
        _busy = true;
        _tidy.IsEnabled = false;
        _rest.IsHitTestVisible = false;
        try
        {
            var (r, run) = await _state.Apply(_plan, (done, total) =>
            {
                if (!_busy) return;
                _line.Text = $"Sorting {done:N0} of {total:N0}";
                Progress((double)done / total);
            });
            ShowDone(r, run);
        }
        finally { _busy = false; _rest.IsHitTestVisible = true; Progress(0); }
    }

    void ShowDone(CleanupResult r, Run? run)
    {
        _title.Text = r.Ops.Count == 0 ? _name : _state.Places.IsTidy(Root);
        var parts = new List<string>();
        if (r.Moved > 0) parts.Add($"{Fmt.Count(r.Moved, "file")} sorted into {Fmt.Count(r.Folders.Count, "folder")}");
        if (r.Binned > 0) parts.Add($"{r.Binned:N0} in the Recycle Bin");
        _line.Text = parts.Count == 0 ? "Nothing was moved" : string.Join(" · ", parts);

        _actions.Children.Clear();
        if (run is not null) _actions.Children.Add(Ui.Button("Undo", () => Work = Undo(run)));
        _actions.Children.Add(Ui.Button("Open folder", () => Platform.Shell.OpenFolder(Root), "main"));

        var piles = new TilePanel { Margin = new(0, 10, 0, 16) };
        var into = r.Ops.Where(o => o.Op == OpKind.Move).GroupBy(o => Path.GetFileName(Path.GetDirectoryName(o.To!)!)).ToDictionary(g => g.Key, g => g.Count());
        _tiles.Clear();
        if (r.Binned > 0) piles.Children.Add(Result("Recycle Bin", new BinArt(52), r.Binned, null));
        foreach (var c in Categories.All)
            if (into.TryGetValue(c.FolderName(), out var n)) piles.Children.Add(Result(c.FolderName(), new FolderArt(c.ToString(), 52), n, Path.Combine(Root, c.FolderName())));
        DockPanel.SetDock(piles, Dock.Top);
        var body = new DockPanel { Children = { piles }, Margin = new(0, 0, 0, 32) };
        if (r.Problems.Count > 0)
        {
            var title = Ui.Text($"{Fmt.Count(r.Problems.Count, "file")} left alone", "h2");
            title.Margin = new(0, 0, 0, 8);
            DockPanel.SetDock(title, Dock.Top);
            body.Children.Add(title);
            var rows = Ui.Rows([.. r.Problems.Select(p => { var t = Ui.Text(p, wrap: true); t.Margin = new(16, 12); return t; })]);
            rows.VerticalAlignment = VerticalAlignment.Top;
            body.Children.Add(new ScrollViewer { Content = rows });
        }
        else body.Children.Add(new Panel());
        _rest.Content = body;
    }

    Button Result(string name, Control art, int n, string? open)
    {
        var b = Tile(name, art);
        _tiles[name].Count.Text = Fmt.Count(n, "file");
        AutomationProperties.SetName(b, $"{name}, {Fmt.Count(n, "file")}");
        if (open is null) b.IsHitTestVisible = b.Focusable = false; else b.Click += (_, _) => Platform.Shell.OpenFolder(open);
        return b;
    }

    async Task Undo(Run run)
    {
        if (_busy) return;
        _busy = true;
        _actions.Children.Clear();
        _line.Text = "Putting everything back…";
        Progress(null);
        UndoReport back;
        try { back = await _state.Undo(run); }
        finally { _busy = false; }
        await LookNow();
        if (!back.Clean) _state.Tell(AppState.After(back));
    }
}
