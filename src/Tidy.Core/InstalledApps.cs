using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Tidy.Core;

/// An app Windows says is installed.
public sealed partial record InstalledApp(string Name, string? Publisher = null, string? Version = null)
{
    /// Windows' list says "Mozilla Firefox (x64 en-US)" and "7-Zip 24.08 (x64)"; people say Mozilla Firefox and 7-Zip.
    public string ShortName => Extra().Replace(Name, "") is { Length: > 0 } s ? s : Name;

    [System.Text.RegularExpressions.GeneratedRegex(@"(\s+(\([^)]*\)|v?\d+(\.\d+)+|version|-|x64|64-bit))+\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex Extra();
}

/// Finds the app an installer belongs to, from Windows' own list of installed apps.
public sealed class AppIndex
{
    readonly Dictionary<string, InstalledApp> _byKey = new(StringComparer.Ordinal);

    /// Installers that go by a short name their app doesn't use.
    static readonly Dictionary<string, string> Aliases = new()
    {
        ["vscode"] = "visualstudiocode", ["npp"] = "notepad", ["vlc"] = "vlcmediaplayer", ["7z"] = "7zip",
        ["obs"] = "obsstudio", ["obsstudio"] = "obsstudio", ["zoom"] = "zoomworkplace", ["msedge"] = "microsoftedge",
    };

    public AppIndex(IEnumerable<InstalledApp> apps)
    {
        foreach (var app in apps)
        {
            var words = Words(app.Name);
            Add(words, app);
            // "Mozilla Firefox" by Mozilla is "Firefox Setup 133.exe": the maker's name is optional
            var maker = app.Publisher is { } p ? Rules.Tokens(p.ToLowerInvariant()).FirstOrDefault() : null;
            if (maker is not null && words.Count > 1 && words[0] == maker) Add(words.Skip(1).ToList(), app);
        }
    }

    void Add(List<string> words, InstalledApp app)
    {
        var key = string.Concat(words);
        if (key.Length >= 3) _byKey.TryAdd(key, app);
    }

    /// "7-Zip 24.08 (x64)" -> ["7", "zip"]; "Visual Studio Code (User)" -> ["visual", "studio", "code"].
    static List<string> Words(string name)
    {
        var cut = name.IndexOf('(');
        var s = (cut > 0 ? name[..cut] : name).ToLowerInvariant();
        if (Rules.VersionIn(s) is not null) s = System.Text.RegularExpressions.Regex.Replace(s, @"\bv?\d+(\.\d+)+.*$", "");
        return Rules.Tokens(s).ToList();
    }

    /// The installed app this installer is for. null when there isn't one, when it's a guess, or when
    /// the installer is newer than what's installed (you may not have run it yet).
    public InstalledApp? For(string installerStem)
    {
        if (Rules.InstallerKey(installerStem) is not { } key) return null;
        if (!_byKey.TryGetValue(key, out var app) && !(Aliases.TryGetValue(key, out var other) && _byKey.TryGetValue(other, out app))) return null;
        if (Rules.VersionIn(installerStem) is { } mine && app.Version is { } v && Rules.VersionIn(v) is { } have && mine > have) return null;
        return app;
    }

    public static AppIndex Empty { get; } = new([]);

    /// Windows' list, the one Settings > Apps shows.
    public static AppIndex FromWindows() => OperatingSystem.IsWindows() ? new(ReadRegistry()) : Empty;

    [SupportedOSPlatform("windows")]
    static List<InstalledApp> ReadRegistry()
    {
        var apps = new List<InstalledApp>();
        const string path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var list = root.OpenSubKey(path);
                foreach (var id in list?.GetSubKeyNames() ?? [])
                {
                    using var k = list!.OpenSubKey(id);
                    if (k?.GetValue("DisplayName") is not string name || name.Length == 0) continue;
                    if (k.GetValue("SystemComponent") is 1 || k.GetValue("ParentKeyName") is string) continue;
                    apps.Add(new(name, k.GetValue("Publisher") as string, k.GetValue("DisplayVersion") as string));
                }
            }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        }
        return apps;
    }
}
