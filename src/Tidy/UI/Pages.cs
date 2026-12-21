using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Tidy.App;
using Tidy.Core;

namespace Tidy.UI;

/// Everything Tidy did, newest first, each with its own Undo.
public sealed class RecentPage : UserControl
{
    readonly AppState _state;
    readonly ContentControl _list = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Top };
    /// Why an Undo didn't bring everything back, said right where you clicked.
    readonly Dictionary<Guid, string> _why = [];

    public RecentPage(AppState state)
    {
        _state = state;
        var head = Ui.Stack(2, Ui.Text("Recent", "h1"), Ui.Text("Undo puts files back where they were, with their old names", "soft"));
        head.Margin = new(32, 24, 32, 16);
        DockPanel.SetDock(head, Dock.Top);
        Content = new DockPanel { Children = { head, new ScrollViewer { Content = _list, Padding = new(32, 0, 32, 32) } } };
        Fill();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); _state.History.Changed += Later; }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); _state.History.Changed -= Later; }
    void Later() => Dispatcher.UIThread.Post(Fill);

    void Fill()
    {
        var runs = _state.History.Runs.Take(100).ToList();
        _list.Content = runs.Count == 0 ? Ui.Card(Ui.Setting("Recent", "Nothing yet", "What Tidy sorts, names, and clears shows up here.", null)) : Ui.Rows([.. runs.Select(Row)]);
    }

    Control Row(Run run)
    {
        Control right = run.Undone ? Ui.Text("Undone", "small soft") : new Button { Content = "Undo" };
        if (right is Button b) Ui.Wire(b, async () => { b.IsEnabled = false; if ((await _state.Undo(run)).Why is { } why) _why[run.Id] = why; Fill(); }, "");
        var icon = run.Kind switch { RunKind.Cleanup => "Check", RunKind.AutoSort => "Downloads", RunKind.ScreenshotName => nameof(Category.Screenshots), _ => "Rename" };
        return Ui.Setting(icon, run.Title, _why.GetValueOrDefault(run.Id) ?? Fmt.Ago(run.Date), right);
    }
}

/// The three switches, the same on the welcome and in Settings.
static class Switches
{
    public static Control[] All(AppState s) =>
    [
        Ui.Setting(nameof(Category.Screenshots), "Name screenshots", "“Screenshot 2026-12-20” becomes “weekly-sync-summary”, from the words in it",
            Ui.Switch(s.Settings.NameScreenshots, on => s.Change(s.Settings with { NameScreenshots = on }))),
        Ui.Setting("Rename", "Rename downloads", "“document (3)” gets a real name. Good names are left alone",
            Ui.Switch(s.Settings.RenameDownloads, on => s.Change(s.Settings with { RenameDownloads = on }))),
        Ui.Setting("Downloads", "Sort new downloads", "New downloads go into folders by kind",
            Ui.Switch(s.Settings.SortDownloads, on => s.Change(s.Settings with { SortDownloads = on }))),
    ];
}

public sealed class SettingsPage : UserControl
{
    static readonly (int Seconds, string Name)[] Waits = [(10, "10 seconds"), (30, "30 seconds"), (60, "1 minute"), (300, "5 minutes")];

    public SettingsPage(AppState state)
    {
        var wait = new ComboBox { ItemsSource = Waits.Select(w => w.Name).ToList(), SelectedIndex = Math.Max(0, Array.FindIndex(Waits, w => w.Seconds == state.Settings.SortAfterSeconds)), MinWidth = 140 };
        wait.SelectionChanged += (_, _) => state.Change(state.Settings with { SortAfterSeconds = Waits[Math.Max(0, wait.SelectedIndex)].Seconds });
        ToggleSwitch start = null!;
        start = Ui.Switch(Platform.Shell.StartsWithWindows, on =>
        {
            Platform.Shell.StartsWithWindows = on;
            if (Platform.Shell.StartsWithWindows == on) return;
            start.IsChecked = !on;
            NoticeWindow.Say(state, new("Windows kept this off", Detail: "It was switched off in Task Manager. You can switch it back on there, under Startup apps."));
        });
        var version = typeof(SettingsPage).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0];

        var body = Ui.Stack(8,
            Ui.Text("Settings", "h1"),
            Head("On its own"),
            Ui.Rows([.. Switches.All(state), Ui.Setting("Recent", "Sort after", "How long a finished download stays put first", wait)]),
            Head("Tidy"),
            Ui.Rows(
                Ui.Setting(null, "Start with Windows", "Waits quietly beside the clock", start),
                Ui.Setting(null, "Say what it did", "A small note in the corner, with Undo", Ui.Switch(state.Settings.ShowNotices, on => state.Change(state.Settings with { ShowNotices = on })))),
            Head("Folders"),
            Ui.Rows(Place("Desktop", state.Places.Desktop), Place("Downloads", state.Places.Downloads), Place("Screenshots", state.Places.Screenshots)),
            Foot($"Tidy {version}. Everything runs on this PC, and nothing is uploaded. Files are only ever moved, renamed, or put in the Recycle Bin."));
        body.Margin = new(32, 24, 32, 32);
        Content = new ScrollViewer { Content = body };
    }

    static Control Head(string text) { var t = Ui.Text(text, "h2"); t.Margin = new(0, 16, 0, 0); return t; }
    static Control Foot(string text) { var t = Ui.Text(text, "small soft", wrap: true); t.Margin = new(0, 8, 0, 0); return t; }
    static Control Place(string name, string path)
    {
        var shown = path;
#if PREVIEW
        shown = Preview.AsOnWindows(path);
#endif
        return Ui.Setting(null, name, shown, Ui.Button("Open", () => Platform.Shell.OpenFolder(path)));
    }
}

/// The first time Tidy opens. Nothing is switched on, and nothing moves, until you say so.
public sealed class WelcomePage : UserControl
{
    public WelcomePage(AppState state, Action<bool> then)
    {
        var mark = new TidyMark(52) { HorizontalAlignment = HorizontalAlignment.Left }.Themed(TidyMark.FilesProperty, "Ink");
        var head = Ui.Stack(4, Ui.Text("Welcome to Tidy", "h1"), Ui.Text("Sorts your Desktop and Downloads into folders in one click.", "soft", wrap: true));
        head.Margin = new(0, 20, 0, 24);
        var sub = Ui.Text("On its own", "h2");
        sub.Margin = new(0, 0, 0, 8);
        var note = Ui.Text("Everything runs on this PC. Nothing is deleted, and everything can be undone.", "small soft", wrap: true);
        note.Margin = new(0, 12, 0, 24);
        var go = Ui.Button("Look at Downloads", () => then(true), "main");
        go.HorizontalAlignment = HorizontalAlignment.Left;
        go.IsDefault = true;
        var body = Ui.Stack(0, mark, head, sub, Ui.Rows(Switches.All(state)), note, go);
        (body.Width, body.VerticalAlignment, body.HorizontalAlignment, body.Margin) = (600, VerticalAlignment.Center, HorizontalAlignment.Center, new(24));
        Content = new ScrollViewer { Content = body };
    }
}
