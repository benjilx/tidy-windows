using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using Tidy.App;

namespace Tidy.UI;

public partial class TidyApplication : Application
{
    MainWindow? _window;
    IClassicDesktopStyleApplicationLifetime? _life;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime life)
        {
            _life = life;
            life.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var state = AppState.Current;
            state.Said += n => NoticeWindow.Say(state, n);
            MakeTray(state);
            Instance.Shown += () => Dispatcher.UIThread.Post(ShowWindow);
            state.Run();
            if (life.Args?.Contains("--quiet") != true && !Platform.Shell.StartedByWindows) ShowWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }

    void ShowWindow()
    {
        if (_window is null)
        {
            _window = new(AppState.Current);
            _window.Closed += (_, _) =>
            {
                _window = null;
                // stay by the clock only while there's something to keep doing
                if (!AppState.Current.Settings.AnythingAutomatic) _life?.Shutdown();
            };
        }
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    void MakeTray(AppState state)
    {
        NativeMenuItem Item(string name, Action go) { var i = new NativeMenuItem(name); i.Click += (_, _) => go(); return i; }
        var undo = Item("Undo last", async () => { if (state.History.Runs.FirstOrDefault(r => !r.Undone) is { } r) await state.Undo(r); });
        void Refresh() => undo.IsEnabled = state.History.Runs.Any(r => !r.Undone);
        state.History.Changed += () => Dispatcher.UIThread.Post(Refresh);
        Refresh();
        var tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new("avares://Tidy/Assets/Tidy.ico"))),
            ToolTipText = "Tidy",
            Menu = new NativeMenu
            {
                Items =
                {
                    Item("Tidy Desktop", async () => await state.QuickTidy(state.Places.Desktop)),
                    Item("Tidy Downloads", async () => await state.QuickTidy(state.Places.Downloads)),
                    undo,
                    new NativeMenuItemSeparator(),
                    Item("Open Tidy", ShowWindow),
                    Item("Settings", () => { ShowWindow(); _window?.ShowSettings(); }),
                    Item("Quit", () => _life?.Shutdown()),
                },
            },
        };
        tray.Clicked += (_, _) => ShowWindow();
        TrayIcon.SetIcons(this, [tray]);
    }
}
