using System.Diagnostics;
#if WINDOWS
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
#endif

namespace Tidy.Platform;

/// The few places Tidy touches Windows itself.
public static class Shell
{
    public static void OpenFolder(string path)
    {
        if (OperatingSystem.IsWindows()) Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { path } });
    }

    /// Opens File Explorer with the file selected.
    public static void ShowFile(string path)
    {
        if (OperatingSystem.IsWindows()) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\""));
    }

#if WINDOWS
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// From the Microsoft Store, or its own file. An app from the Store asks Windows for a few things differently.
    public static bool FromStore { get; } = IsPackaged();
    static bool IsPackaged() { var n = 0u; return GetCurrentPackageFullName(ref n, null) != 15700; }

    /// True when it was Windows that opened Tidy, at sign in, and not a person.
    public static bool StartedByWindows => FromStore && AppInstance.GetActivatedEventArgs()?.Kind == ActivationKind.StartupTask;

    /// Starts with Windows, quietly, in the notification area. Switched off in Task Manager, it stays off
    /// until it's switched on there: ask again after setting it.
    public static bool StartsWithWindows
    {
        get
        {
            if (FromStore) return Task.Run(async () => (await StartupTask.GetAsync("Tidy")).State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy).GetAwaiter().GetResult();
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue("Tidy") is string;
        }
        set
        {
            if (FromStore)
            {
                Task.Run(async () => { var t = await StartupTask.GetAsync("Tidy"); if (value) await t.RequestEnableAsync(); else t.Disable(); }).GetAwaiter().GetResult();
                return;
            }
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue("Tidy", $"\"{Environment.ProcessPath}\" --quiet"); else k.DeleteValue("Tidy", throwOnMissingValue: false);
        }
    }

    /// Makes the title bar the window's own color, so the window reads as one surface (Windows 11).
    public static void MatchTitleBar(nint window, Avalonia.Media.Color c, bool dark)
    {
        var on = dark ? 1 : 0;
        var color = c.R | c.G << 8 | c.B << 16;
        DwmSetWindowAttribute(window, 20, ref on, 4);
        DwmSetWindowAttribute(window, 35, ref color, 4);
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetCurrentPackageFullName(ref uint length, StringBuilder? name);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
#else
    public static bool StartedByWindows => false;
    public static bool StartsWithWindows { get; set; }
    public static void MatchTitleBar(nint window, Avalonia.Media.Color c, bool dark) { }
#endif
}
