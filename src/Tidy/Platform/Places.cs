using System.Runtime.InteropServices;

namespace Tidy.Platform;

/// Where this PC keeps things. People move these folders, and OneDrive moves the Desktop, so Windows is asked.
public sealed record Places(string Desktop, string Downloads, string Screenshots, string Support)
{
    public static Places OnThisPc()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        return new(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Known("374DE290-123F-4565-9164-39C4925E467B") ?? Path.Combine(home, "Downloads"),
            Known("b7bede81-df94-4682-a7d8-57a52620b86f") ?? Path.Combine(pictures, "Screenshots"),
            Tidy.Core.History.DefaultDirectory);
    }

    /// "Downloads", "Desktop", or the folder's own name.
    public string NameOf(string root) =>
        Same(root, Desktop) ? "Desktop" : Same(root, Downloads) ? "Downloads" : Path.GetFileName(Path.TrimEndingDirectorySeparator(root));

    /// "Downloads are tidy", "Desktop is tidy". Any other folder can be called anything, so it's "This folder is tidy".
    public string IsTidy(string root, string how = "tidy") => NameOf(root) switch
    {
        "Downloads" => $"Downloads are {how}",
        "Desktop" => $"Desktop is {how}",
        _ => $"This folder is {how}",
    };

    static bool Same(string a, string b) => string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);

    static string? Known(string id)
    {
        if (!OperatingSystem.IsWindows()) return null;
        // 0x4000: the path even when the folder hasn't been made yet
        if (SHGetKnownFolderPath(new(id), 0x4000, 0, out var p) != 0) return null;
        try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
    }

    [DllImport("shell32")]
    static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, nint token, out nint path);
}
