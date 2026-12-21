using System.Diagnostics;
#if WINDOWS
using System.Runtime.InteropServices;
using Microsoft.Win32;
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

    /// Starts with Windows, quietly, in the notification area.
    public static bool StartsWithWindows
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("Tidy") is string; }
        set
        {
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

    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
#else
    public static bool StartsWithWindows { get; set; }
    public static void MatchTitleBar(nint window, Avalonia.Media.Color c, bool dark) { }
#endif
}
