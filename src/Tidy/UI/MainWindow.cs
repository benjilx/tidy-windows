using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Tidy.App;

namespace Tidy.UI;

/// Tidy's one window: your folders on the left, the one you picked on the right.
public sealed class MainWindow : Window
{
    readonly AppState _state;
    readonly ContentControl _page = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    readonly StackPanel _places = new() { Spacing = 2 };
    readonly Dictionary<string, Button> _nav = [];
    readonly Border _side;
    string? _otherFolder;

    public MainWindow(AppState state)
    {
        _state = state;
        Title = "Tidy";
        (Width, Height, MinWidth, MinHeight) = (1020, 720, 880, 600);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (Screens.Primary is { } s) Fit(s.WorkingArea.Size.ToSize(s.Scaling));
        Icon = new WindowIcon(AssetLoader.Open(new("avares://Tidy/Assets/Tidy.ico")));

        var top = new StackPanel { Children = { _places } };
        AddNav(_places, "Desktop", "Desktop", () => ShowFolder(state.Places.Desktop));
        AddNav(_places, "Downloads", "Downloads", () => ShowFolder(state.Places.Downloads));
        AddNav(top, "Folder", "Another folder…", async () => await PickFolder());
        var bottom = new StackPanel { Spacing = 2 };
        AddNav(bottom, "Recent", "Recent", ShowRecent);
        AddNav(bottom, "Settings", "Settings", ShowSettings);
        top.Spacing = 2;
        DockPanel.SetDock(bottom, Dock.Bottom);
        _side = new Border { Width = 220, Padding = new(8, 12), Child = new DockPanel { LastChildFill = true, Children = { bottom, top } } };
        _side.Themed(Border.BackgroundProperty, "Side");
        Content = Ui.Columns("Auto,*", _side, _page);

        KeyDown += (_, e) => { if (e.Key == Key.F5 && _page.Content is FolderPage p) p.Look(); };
        ActualThemeVariantChanged += (_, _) => MatchTitleBar();
        Opened += (_, _) => MatchTitleBar();

        if (state.Settings.Welcomed) ShowFolder(state.Places.Downloads); else ShowWelcome();
    }

    /// A small laptop, or a big text size, leaves less room than Tidy would like. The title bar and the
    /// edges always stay on the screen.
    public void Fit(Size screen)
    {
        double w = screen.Width - 32, h = screen.Height - 56;
        (MinWidth, MinHeight) = (Math.Min(880, w), Math.Min(600, h));
        (Width, Height) = (Math.Min(1020, w), Math.Min(720, h));
    }

    void AddNav(Panel to, string icon, string name, Action go)
    {
        var b = Ui.Wire(new Button { Content = Ui.Row(12, new Icon(icon, 18) { VerticalAlignment = VerticalAlignment.Center }, Centered(Ui.Text(name))) }, go, "nav");
        AutomationProperties.SetName(b, name);
        _nav[name] = b;
        to.Children.Add(b);
    }

    static TextBlock Centered(TextBlock t) { t.VerticalAlignment = VerticalAlignment.Center; return t; }

    void Show(Control page, string? nav)
    {
        foreach (var (name, b) in _nav) b.Classes.Set("on", name == nav);
        _side.IsVisible = page is not WelcomePage;
        _page.Content = page;
        MatchTitleBar();
    }

    public void ShowFolder(string root)
    {
        // already looking at it: look again, unless it's in the middle of something
        if (_page.Content is FolderPage p && p.Root == root) { p.Look(); return; }
        var name = _state.Places.NameOf(root);
        if (root == _otherFolder) name = "Another folder…";
        Show(new FolderPage(_state, root), name);
    }

    public void ShowRecent() => Show(new RecentPage(_state), "Recent");
    public void ShowSettings() => Show(new SettingsPage(_state), "Settings");

    public void ShowWelcome() => Show(new WelcomePage(_state, then: tidy =>
    {
        _state.Change(_state.Settings with { Welcomed = true });
        ShowFolder(_state.Places.Downloads);
    }), null);

    async Task PickFolder()
    {
        var picked = await StorageProvider.OpenFolderPickerAsync(new() { Title = "Pick a folder to tidy" });
        if (picked.Count == 0 || picked[0].TryGetLocalPath() is not { } path) return;
        _otherFolder = path;
        ShowFolder(path);
    }

    void MatchTitleBar()
    {
        if (TryGetPlatformHandle() is { } h && this.TryFindResource("WindowColor", ActualThemeVariant, out var c) && c is Color color)
            Platform.Shell.MatchTitleBar(h.Handle, color, ActualThemeVariant == ThemeVariant.Dark);
    }
}
