using System.Text.RegularExpressions;

namespace Tidy.Core;

/// The folders Tidy sorts into, in order.
public enum Category
{
    Screenshots, ScreenRecordings, Images, Documents, Spreadsheets, Presentations,
    Video, Audio, Archives, Installers, Code, Fonts, Other,
}

public static class Categories
{
    public static readonly Category[] All = Enum.GetValues<Category>();

    public static string FolderName(this Category c) => c == Category.ScreenRecordings ? "Screen Recordings" : c.ToString();

    public static Category? FromFolderName(string name)
    {
        foreach (var c in All)
            if (string.Equals(c.FolderName(), name, StringComparison.OrdinalIgnoreCase)) return c;
        return null;
    }
}

public static partial class Rules
{
    static readonly Dictionary<Category, string> ExtTable = new()
    {
        [Category.Images] = "png jpg jpeg jfif heic heif gif webp avif tif tiff bmp svg ico icns raw dng cr2 cr3 nef arw orf rw2 psd ai eps sketch fig xd afphoto afdesign",
        [Category.Documents] = "pdf doc docx docm dotx pages rtf txt text md markdown odt epub mobi tex xps one",
        [Category.Spreadsheets] = "xls xlsx xlsm xlsb numbers csv tsv ods",
        [Category.Presentations] = "ppt pptx pptm ppsx key odp",
        [Category.Video] = "mp4 mov m4v avi mkv webm wmv flv mpg mpeg 3gp mts",
        [Category.Audio] = "mp3 m4a wav wma aif aiff flac aac ogg oga opus mid midi m4r",
        [Category.Archives] = "zip rar 7z tar gz tgz bz2 tbz tbz2 xz txz zst lz lzma cab",
        [Category.Installers] = "exe msi msix msixbundle appx appxbundle msp iso img dmg pkg apk",
        [Category.Code] = "py js mjs cjs ts tsx jsx json html htm css scss sass less sh bat cmd ps1 rb go rs java kt swift c h cc cpp hpp cs vb php sql yml yaml toml xml ipynb lua r pl cfg conf reg",
        [Category.Fonts] = "ttf otf woff woff2 ttc",
    };

    public static readonly IReadOnlyDictionary<string, Category> ExtCategory = BuildMap();

    static Dictionary<string, Category> BuildMap()
    {
        var map = new Dictionary<string, Category>(StringComparer.OrdinalIgnoreCase);
        foreach (var (cat, exts) in ExtTable)
            foreach (var e in exts.Split(' ')) map[e] = cat;
        return map;
    }

    public static readonly HashSet<string> PartialExts = Set("crdownload download part partial opdownload");
    /// Installers whose app can be found in Windows' own list of installed apps.
    public static readonly HashSet<string> InstallerExts = Set("exe msi msix msixbundle appx appxbundle");
    public static readonly HashSet<string> ShotExts = Set("png jpg jpeg heic tif tiff gif webp bmp");
    static readonly HashSet<string> RecordingExts = Set("mp4 mov mkv webm");
    /// Shortcuts are how a Windows desktop works, and the rest belong to a program next to them.
    public static readonly HashSet<string> LeaveAloneExts = Set("lnk url website appref-ms dll sys ini tmp");

    internal static HashSet<string> Set(string words) => new(words.Split(' '), StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"^(screen ?shot|screenshot|cleanshot|screen capture|snip(ping)?\b|capture d.?.cran|bildschirmfoto|captura de (pantalla|tela)|schermata|schermopname|zrzut ekranu|\u30b9\u30af\u30ea\u30fc\u30f3\u30b7\u30e7\u30c3\u30c8)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ShotRegex();
    /// Snipping Tool and macOS recording names, in the languages they ship most.
    [GeneratedRegex(@"^(screen recording|bildschirmaufnahme|bildschirmaufzeichnung|enregistrement de l.?.cran|grabaci.n de pantalla|registrazione schermo|grava..o de (tela|ecr.)|\u753B\u9762\u53CE\u9332|\u753B\u9762\u9332\u753B)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RecordingRegex();
    /// "(1)" from a browser, " - Copy" and " - Copy (2)" from Explorer, " copy 2" and " 2" from a Mac.
    [GeneratedRegex(@"(?: \(\d+\)| - copy(?: \(\d+\))?| copy(?: \d+)?| \d{1,2}|-\d{1,2})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CopyRegex();
    [GeneratedRegex(@"^(v?\d+[a-z]{0,3}\d*|b\d+|r\d+|rc\d*|build\d*|beta\d*|alpha\d*|[0-9a-f]{7,})$", RegexOptions.CultureInvariant)]
    private static partial Regex Versionish();
    [GeneratedRegex(@"(?<![\d.])(\d+(?:\.\d+){1,3})")]
    private static partial Regex VersionRegex();
    /// "ChromeSetup", "DiscordSetup", "SteamInstaller": the word is glued to the app's name.
    [GeneratedRegex(@"(user|system|web|full|online|offline)?(setup|installer)$", RegexOptions.CultureInvariant)]
    private static partial Regex GluedSetup();

    static readonly HashSet<string> PlatformWords = Set(
        "win win32 win64 windows win10 win11 mac macos osx darwin apple silicon arm arm64 aarch64 x64 x86 x32 amd64 ia32 intel universal univ setup installer install latest release stable beta alpha signed full en us enus user system update desktop app client exe msi x86_64 64bit 32bit 64 32 86 bit per machine");
    static readonly HashSet<string> LeadNoise = Set("install setup installer get download");
    static readonly HashSet<string> GenericAppKeys = Set("install setup installer app win windows update download file untitled archive test demo");

    /// ("Report", "pdf"). Folders have no extension.
    public static (string Stem, string Ext) SplitExt(string name, bool isDirectory = false)
    {
        var dot = name.LastIndexOf('.');
        if (dot <= 0 || isDirectory) return (name, "");
        var ext = name[(dot + 1)..];
        if (ext.Length == 0 || ext.Contains(' ') || ext.Length > 12) return (name, "");
        return (name[..dot], ext.ToLowerInvariant());
    }

    /// "lease-renewal (1)" -> "lease-renewal"; "Report - Copy (2)" -> "Report".
    public static string BaseStem(string stem)
    {
        var s = stem;
        for (var i = 0; i < 3; i++)
        {
            var t = CopyRegex().Replace(s, "");
            if (t == s || t.Length == 0) break;
            s = t;
        }
        return s;
    }

    public static bool HasCopySuffix(string stem) => CopyRegex().IsMatch(stem);

    /// "Lumen-4.2" -> "lumen"; "Obsidian-1.7.7" -> "obsidian"; "ChromeSetup" -> "chrome".
    /// null when anything left over is not a version or platform word (be conservative).
    public static string? InstallerKey(string stem)
    {
        var toks = Tokens(stem.ToLowerInvariant().Replace("x86_64", "x64")).ToList();
        while (toks.Count > 0 && LeadNoise.Contains(toks[0])) toks.RemoveAt(0);
        bool Noise(string t) => Versionish().IsMatch(t) || PlatformWords.Contains(t);
        // the first word is always part of the name ("7zip"), unless it's a plain number
        var lead = new List<string>();
        var i = 0;
        while (i < toks.Count && !Noise(toks[i])) lead.Add(toks[i++]);
        if (lead.Count == 0 || toks.Skip(i).Any(t => !Noise(t))) return null;
        var key = string.Concat(lead);
        var bare = GluedSetup().Replace(key, "");
        if (bare.Length > 0) key = bare;
        return key.Length < 3 || GenericAppKeys.Contains(key) ? null : key;
    }

    internal static IEnumerable<string> Tokens(string s)
    {
        var start = -1;
        for (var i = 0; i <= s.Length; i++)
        {
            var ok = i < s.Length && char.IsAsciiLetterOrDigit(s[i]);
            if (ok && start < 0) start = i;
            if (!ok && start >= 0) { yield return s[start..i]; start = -1; }
        }
    }

    /// The version in an installer's name ("Obsidian-1.7.7.exe" -> 1.7.7), when it has one.
    public static Version? VersionIn(string text)
    {
        var m = VersionRegex().Match(text);
        return m.Success && Version.TryParse(m.Groups[1].Value, out var v) ? v : null;
    }

    public static bool IsScreenshotName(string name, string ext) => ShotExts.Contains(ext) && ShotRegex().IsMatch(name);

    public static bool IsRecordingName(string name, string ext) => RecordingExts.Contains(ext) && RecordingRegex().IsMatch(name);

    /// Where a file belongs. Folders and shortcuts have no category: they stay where they are.
    public static Category? CategoryOf(string name, string ext, bool isDirectory = false)
    {
        if (isDirectory || LeaveAloneExts.Contains(ext)) return null;
        if (IsScreenshotName(name, ext)) return Category.Screenshots;
        if (IsRecordingName(name, ext)) return Category.ScreenRecordings;
        return ExtCategory.TryGetValue(ext, out var c) ? c : Category.Other;
    }
}
