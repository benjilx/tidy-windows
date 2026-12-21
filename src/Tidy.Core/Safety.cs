namespace Tidy.Core;

public sealed class TidyException(string message) : Exception(message)
{
    public static TidyException Refused(string path) => new($"Tidy won’t organize {path}.");
    public static TidyException Outside(string name) => new($"{name} is outside the folder.");
    public static TidyException Missing(string name) => new($"{name} isn’t there anymore.");
    public static TidyException UnsafeName(string name) => new($"“{name}” can’t be used as a name.");
}

/// The folders Tidy never organizes, on this PC.
public sealed record FolderGuard(string Home, IReadOnlyList<string> Refused, IReadOnlyList<string> RefusedTrees, IReadOnlyList<string> AllowedInside)
{
    public static FolderGuard Current { get; } = Make();

    static FolderGuard Make()
    {
        static string F(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        var home = F(Environment.SpecialFolder.UserProfile);
        var temp = Path.GetTempPath();
        if (OperatingSystem.IsWindows())
        {
            string[] trees = [F(Environment.SpecialFolder.Windows), F(Environment.SpecialFolder.ProgramFiles), F(Environment.SpecialFolder.ProgramFilesX86),
                F(Environment.SpecialFolder.CommonApplicationData), Path.Combine(home, "AppData"), Path.Combine(Path.GetDirectoryName(home) ?? @"C:\Users", "Public")];
            return new(home, [home, Path.GetDirectoryName(home) ?? @"C:\Users"], trees.Where(t => t.Length > 0).ToArray(), [temp]);
        }
        // a Mac, for building and testing
        return new(home, [home, "/Users"], [home + "/Library", home + "/Applications", "/Applications", "/System", "/Library", "/usr", "/bin", "/sbin", "/private", "/opt", "/etc", "/var"], [temp, "/private" + temp]);
    }

    /// Whether Tidy refuses this folder. Text only, so Windows paths can be checked on any computer.
    public bool Refuses(string path)
    {
        var p = Norm(path);
        var parts = p.Split('/', StringSplitOptions.RemoveEmptyEntries);
        // a whole drive ("C:"), a network computer or its top folder ("\\server\share")
        if (parts.Length == 0 || (parts.Length == 1 && parts[0].EndsWith(':')) || (p.StartsWith("//") && parts.Length <= 2)) return true;
        if (Refused.Any(r => Same(Norm(r), p))) return true;
        if (parts.Any(s => s.StartsWith('.') || s.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase) || s.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase))) return true;
        return RefusedTrees.Any(t => Same(Norm(t), p) || Under(Norm(t), p)) && !AllowedInside.Any(a => Under(Norm(a), p));
    }

    static string Norm(string p)
    {
        var s = p.Replace('\\', '/');
        if (s.StartsWith("//?/")) s = s[4..];
        return s.Length > 1 ? s.TrimEnd('/') : s;
    }
    static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
    static bool Under(string root, string p) => p.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase);
}

public static class Safety
{
    public static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    public static void CheckRoot(string root)
    {
        // where it really is: a folder that is a link into Windows' own folders is refused too
        if (FolderGuard.Current.Refuses(Path.GetFullPath(root)) || FolderGuard.Current.Refuses(Resolve(root))) throw TidyException.Refused(root);
    }

    /// The real place of a folder, following links in any part of the path.
    public static string Resolve(string dir)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
        var parent = Path.GetDirectoryName(full);
        if (parent is null) return full;
        var info = new DirectoryInfo(full);
        try
        {
            if (info.LinkTarget is not null && info.ResolveLinkTarget(returnFinalTarget: true) is { } t) return Resolve(t.FullName);
        }
        catch (IOException) { }
        return Path.Combine(Resolve(parent), Path.GetFileName(full));
    }

    /// The parent is resolved, the item itself is never followed.
    public static bool IsWithin(string root, string path)
    {
        var full = Path.GetFullPath(path);
        var parent = Path.GetDirectoryName(full);
        if (parent is null) return false;
        return (Resolve(parent) + Path.DirectorySeparatorChar).StartsWith(Path.TrimEndingDirectorySeparator(Resolve(root)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    public static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    /// A shortcut-like link to somewhere else. OneDrive's online-only files are not links.
    public static bool IsLink(string path)
    {
        FileSystemInfo i = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
        return i.LinkTarget is not null;
    }

    /// "name.pdf" -> "name (2).pdf" -> "name (3).pdf" until free, the way Explorer numbers them. Never overwrites.
    public static string UniquePath(string path)
    {
        if (!Exists(path) && !IsLink(path)) return path;
        var dir = Path.GetDirectoryName(path)!;
        var (stem, ext) = Rules.SplitExt(Path.GetFileName(path), Directory.Exists(path));
        if (ext.Length > 0) ext = Path.GetExtension(path);
        for (var n = 2; ; n++)
        {
            var cand = Path.Combine(dir, $"{stem} ({n}){ext}");
            if (!Exists(cand) && !IsLink(cand)) return cand;
        }
    }

    static readonly HashSet<string> Reserved = Rules.Set("con prn aux nul com1 com2 com3 com4 com5 com6 com7 com8 com9 lpt1 lpt2 lpt3 lpt4 lpt5 lpt6 lpt7 lpt8 lpt9");

    /// A name Windows takes: no \ / : * ? " < > |, no space or dot at the end, not one of its reserved words.
    public static bool IsSafeName(string name) =>
        name.Length is > 0 and <= 240 && !name.StartsWith('.') && name[^1] is not ('.' or ' ')
        && !name.Any(c => char.IsControl(c) || "<>:\"/\\|?*".Contains(c))
        && !Reserved.Contains(name.Split('.')[0].TrimEnd());

    /// Only the capitals change, and nothing else is already called that.
    public static bool IsCaseOnlyRename(string from, string to)
    {
        if (!PathComparer.Equals(from, to) || from == to) return false;
        var dir = Path.GetDirectoryName(to)!;
        return !Directory.EnumerateFileSystemEntries(dir).Any(e => Path.GetFileName(e) == Path.GetFileName(to));
    }
}
