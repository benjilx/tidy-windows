using System.Globalization;
using System.Security.Cryptography;

namespace Tidy.Core;

public enum FlagKind { Installed, Unzipped, Duplicate, LikelyDuplicate, Partial, OldBig }

/// Why a file is suggested for the Recycle Bin. Only the scanner's rules flag files.
public sealed record Flag(FlagKind Kind, string Detail, bool Suggest, string? Original = null)
{
    public bool IsDuplicate => Kind is FlagKind.Duplicate or FlagKind.LikelyDuplicate;
}

public sealed record FileItem(string Path, string Name, string Ext, long Bytes, DateTime Created, DateTime Modified, DateTime LastOpened, bool OnlineOnly, Category? Category)
{
    public Flag? Flag { get; set; }
    public string Stem => Rules.SplitExt(Name).Stem;
}

public sealed record ExistingFolder(string Name, int Items);

public sealed record ScanResult(string Root, IReadOnlyList<FileItem> Items, IReadOnlyList<(string Name, string Reason)> Skipped, IReadOnlyList<ExistingFolder> Existing)
{
    public IEnumerable<FileItem> Flagged => Items.Where(i => i.Flag is not null);
}

public sealed class Scanner
{
    public AppIndex Apps { get; init; } = AppIndex.Empty;
    public DateTime Now { get; init; } = DateTime.Now;
    public TimeSpan Fresh { get; init; } = TimeSpan.FromMinutes(2);
    public TimeSpan PartialAge { get; init; } = TimeSpan.FromHours(24);
    public int OldDays { get; init; } = 90;
    public long BigBytes { get; init; } = 500L << 20;
    /// Whether a file is only in OneDrive, not on this PC. Swappable for tests.
    public Func<string, bool> IsOnlineOnly { get; init; } = OnlineOnly;

    /// "file 2" before "file 10", like Explorer.
    public static readonly StringComparer ByName = StringComparer.Create(CultureInfo.CurrentCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);

    const FileAttributes RecallOnOpen = (FileAttributes)0x40000, RecallOnData = (FileAttributes)0x400000;

    public static bool OnlineOnly(string path)
    {
        try { return (File.GetAttributes(path) & (FileAttributes.Offline | RecallOnOpen | RecallOnData)) != 0; }
        catch (Exception e) when (FileProblem.IsExpected(e)) { return false; }
    }

    static bool IsHidden(FileSystemInfo f) => f.Name.StartsWith('.') || (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0;

    public ScanResult Scan(string root)
    {
        root = Path.GetFullPath(root);
        Safety.CheckRoot(root);
        var items = new List<FileItem>();
        var skipped = new List<(string, string)>();
        var existing = new List<ExistingFolder>();
        var entries = new DirectoryInfo(root).GetFileSystemInfos().Where(f => !IsHidden(f)).OrderBy(f => f.Name, ByName).ToList();
        // a program sitting next to its own parts ("Game.exe" beside "engine.dll") runs from here
        var programHere = entries.Any(f => f.Extension.Equals(".dll", StringComparison.OrdinalIgnoreCase));

        foreach (var f in entries)
        {
            if (f.LinkTarget is not null) { skipped.Add((f.Name, "A link to somewhere else, left alone")); continue; }
            if (f is DirectoryInfo dir) { existing.Add(new(f.Name, CountTop(dir))); continue; }
            var ext = Rules.SplitExt(f.Name).Ext;
            if (Rules.LeaveAloneExts.Contains(ext) || (programHere && ext == "exe")) { skipped.Add((f.Name, ext is "lnk" or "url" or "website" or "appref-ms" ? "A shortcut, left alone" : "Part of a program, left alone")); continue; }
            if (Item(f as FileInfo) is not { } it) continue;
            var age = Now - it.Modified;
            // a copy keeps its old "modified" time, so look at when it got here too
            if (age < Fresh || Now - it.Created < Fresh) { skipped.Add((f.Name, "Changed in the last 2 minutes, may still be downloading")); continue; }
            if (Rules.PartialExts.Contains(ext) && age < PartialAge) { skipped.Add((f.Name, "Download in progress")); continue; }
            items.Add(it);
        }

        AddFlags(items, root, existing);
        items.AddRange(DuplicatesInsideFolders(root, existing));
        return new(root, items, skipped, existing);
    }

    FileItem? Item(FileInfo? f, bool filed = false)
    {
        if (f is null) return null;
        try
        {
            var ext = Rules.SplitExt(f.Name).Ext;
            return new(f.FullName, f.Name, ext, f.Length, f.CreationTime, f.LastWriteTime, f.LastAccessTime, IsOnlineOnly(f.FullName), filed ? null : Rules.CategoryOf(f.Name, ext));
        }
        catch (Exception e) when (FileProblem.IsExpected(e)) { return null; }
    }

    static int CountTop(DirectoryInfo d)
    {
        try { return d.EnumerateFileSystemInfos().Count(f => !IsHidden(f)); }
        catch (Exception e) when (FileProblem.IsExpected(e)) { return 0; }
    }

    // ---- flags

    void AddFlags(List<FileItem> items, string root, List<ExistingFolder> existing)
    {
        var folders = existing.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var it in items)
        {
            if (Rules.PartialExts.Contains(it.Ext)) it.Flag = new(FlagKind.Partial, $"Stopped {Fmt.Day(it.Modified, Now)}", true);
            else if (Rules.InstallerExts.Contains(it.Ext) && Apps.For(it.Stem) is { } app) it.Flag = new(FlagKind.Installed, $"{app.ShortName} is already installed", true);
            else if (it.Ext is "zip" or "rar" or "7z")
            {
                var hit = new[] { it.Stem, Rules.BaseStem(it.Stem) }.Select(s => folders.GetValueOrDefault(s)).FirstOrDefault(f => f is { Items: > 0 });
                if (hit is not null) it.Flag = new(FlagKind.Unzipped, $"The folder “{hit.Name}” is right next to it", true);
            }
        }
        FlagDuplicates(items);
        FlagLikelyDuplicates(items);
        FlagAlreadyFiled(items, root, existing);
        foreach (var it in items.Where(i => i.Flag is null && i.Bytes >= BigBytes))
        {
            var last = it.LastOpened > it.Modified ? it.LastOpened : it.Modified;
            if ((Now - last).TotalDays > OldDays) it.Flag = new(FlagKind.OldBig, $"Not opened since {Fmt.Day(last, Now)}", false);
        }
    }

    static void FlagDuplicates(List<FileItem> items, string? place = null)
    {
        var at = place is null ? "" : $" in {place}";
        var hashes = items.Where(i => i.Flag is null && !i.OnlineOnly && i.Bytes > 0).GroupBy(i => i.Bytes).Where(g => g.Skip(1).Any())
            .SelectMany(g => g.GroupBy(i => Hashing.Quick(i.Path)).Where(q => q.Key is not null && q.Skip(1).Any()))
            .SelectMany(q => q.GroupBy(i => Hashing.Full(i.Path)).Where(h => h.Key is not null && h.Skip(1).Any())).ToList();
        foreach (var same in hashes)
        {
            var ordered = KeepFirst(same);
            foreach (var it in ordered.Skip(1)) it.Flag = new(FlagKind.Duplicate, $"Same file as “{ordered[0].Name}”{at}", true, ordered[0].Path);
        }
    }

    /// Which of several identical files stays: the one without a copy ending, then the first to arrive,
    /// then the shortest name.
    static List<FileItem> KeepFirst(IEnumerable<FileItem> same) =>
        [.. same.OrderBy(i => Rules.HasCopySuffix(i.Stem)).ThenBy(i => i.Created < i.Modified ? i.Created : i.Modified).ThenBy(i => i.Name.Length)];

    static string LikeKey(FileItem i) => $"{Rules.BaseStem(i.Stem)}|{i.Ext}|{i.Bytes}".ToLowerInvariant();

    /// Files only in OneDrive can't be read without downloading them, so the exact check can't see them.
    /// Same size and the same name apart from a copy ending makes a likely duplicate. It never goes on
    /// that alone: Cleanup.Apply reads both files byte for byte first and puts it away if they differ.
    static void FlagLikelyDuplicates(List<FileItem> items, string? place = null)
    {
        var at = place is null ? "" : $" in {place}";
        foreach (var g in items.Where(i => i.Flag is null && i.Bytes > 0).GroupBy(LikeKey).Where(g => g.Skip(1).Any() && g.Any(i => i.OnlineOnly)).ToList())
        {
            var ordered = KeepFirst(g);
            var keep = ordered[0];
            foreach (var it in ordered.Skip(1).Where(i => keep.OnlineOnly || i.OnlineOnly))
                it.Flag = new(FlagKind.LikelyDuplicate, $"Same name and size as “{keep.Name}”{at}, checked before it goes", true, keep.Path);
        }
    }

    /// A file that's already in the folder it would go to goes to the bin instead of moving in as "name (2)".
    void FlagAlreadyFiled(List<FileItem> items, string root, List<ExistingFolder> existing)
    {
        var folders = existing.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var indexes = new Dictionary<string, ILookup<long, FileItem>>();
        foreach (var it in items.Where(i => i.Flag is null && i.Bytes > 0 && i.Category is not null))
        {
            var folder = it.Category!.Value.FolderName();
            if (!folders.Contains(folder)) continue;
            if (!indexes.TryGetValue(folder, out var index)) indexes[folder] = index = TopFiles(Path.Combine(root, folder), all: true).ToLookup(f => f.Bytes);
            foreach (var other in index[it.Bytes])
            {
                if (!it.OnlineOnly && !other.OnlineOnly)
                {
                    if (Hashing.Quick(it.Path) is not { } q || q != Hashing.Quick(other.Path) || Hashing.Full(it.Path) is not { } h || h != Hashing.Full(other.Path)) continue;
                    it.Flag = new(FlagKind.Duplicate, $"Already in {folder} as “{other.Name}”", true, other.Path);
                    break;
                }
                if (LikeKey(it) != LikeKey(other)) continue;
                it.Flag = new(FlagKind.LikelyDuplicate, $"Same name and size as “{other.Name}” in {folder}, checked before it goes", true, other.Path);
                break;
            }
        }
    }

    /// Duplicates inside the folders Tidy sorts into, one folder at a time. They're filed already, so
    /// they never move (no category); they only ever go to the bin.
    IEnumerable<FileItem> DuplicatesInsideFolders(string root, List<ExistingFolder> existing)
    {
        foreach (var f in existing.Where(f => f.Items > 1 && Categories.FromFolderName(f.Name) is not null))
        {
            var files = TopFiles(Path.Combine(root, f.Name), all: false);
            FlagDuplicates(files, f.Name);
            FlagLikelyDuplicates(files, f.Name);
            foreach (var it in files.Where(i => i.Flag is not null)) yield return it;
        }
    }

    List<FileItem> TopFiles(string dir, bool all)
    {
        try
        {
            return [.. new DirectoryInfo(dir).EnumerateFiles().Where(f => !IsHidden(f) && f.LinkTarget is null).OrderBy(f => f.Name, ByName)
                .Select(f => Item(f, filed: true)).OfType<FileItem>()
                .Where(i => i.Bytes > 0 && (all || (!Rules.PartialExts.Contains(i.Ext) && Now - i.Modified >= Fresh)))];
        }
        catch (Exception e) when (FileProblem.IsExpected(e)) { return []; }
    }
}

public static class Hashing
{
    static FileStream? Open(string path)
    {
        try { return new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan); }
        catch (Exception e) when (FileProblem.IsExpected(e)) { return null; }
    }

    /// The first and last 64 KB: a cheap first pass before a full read.
    public static string? Quick(string path)
    {
        using var s = Open(path);
        if (s is null) return null;
        try
        {
            using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buf = new byte[65536];
            h.AppendData(buf, 0, s.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false));
            if (s.Length > 131072)
            {
                s.Seek(-65536, SeekOrigin.End);
                h.AppendData(buf, 0, s.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false));
            }
            return Convert.ToHexString(h.GetHashAndReset());
        }
        catch (IOException) { return null; }
    }

    public static string? Full(string path)
    {
        using var s = Open(path);
        try { return s is null ? null : Convert.ToHexString(SHA256.HashData(s)); }
        catch (IOException) { return null; }
    }
}
