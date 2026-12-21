namespace Tidy.Core;

/// What one tidy will do. Built from a scan; you untick what you like; Apply does exactly this.
public sealed class CleanupPlan
{
    public ScanResult Scan { get; }
    /// Flagged files on their way to the Recycle Bin.
    public HashSet<string> Bin { get; } = new(Safety.PathComparer);
    /// Files that stay exactly where they are.
    public HashSet<string> Stay { get; } = new(Safety.PathComparer);

    public CleanupPlan(ScanResult scan)
    {
        Scan = scan;
        foreach (var it in scan.Flagged.Where(i => i.Flag!.Suggest)) Bin.Add(it.Path);
    }

    /// Tidy in one click, with no review: everything goes into its folder and duplicates go to the bin.
    /// The other suggestions (an app already installed, a zip already unzipped, a download that never
    /// finished) stay where they are, for the review to ask about.
    public static CleanupPlan Quick(ScanResult scan)
    {
        var p = new CleanupPlan(scan);
        foreach (var it in scan.Flagged.Where(i => !i.Flag!.IsDuplicate && i.Flag.Suggest)) { p.Bin.Remove(it.Path); p.Stay.Add(it.Path); }
        return p;
    }

    public IReadOnlyList<FileItem> ToBin => [.. Scan.Items.Where(i => Bin.Contains(i.Path)).OrderBy(i => i.Flag?.Kind).ThenByDescending(i => i.Bytes)];
    public IReadOnlyList<FileItem> ToMove => [.. Scan.Items.Where(i => i.Category is not null && !Bin.Contains(i.Path) && !Stay.Contains(i.Path))];
    public long BinBytes => ToBin.Sum(i => i.OnlineOnly ? 0 : i.Bytes);
    public bool IsEmpty => ToBin.Count == 0 && ToMove.Count == 0;

    /// Files to sort, ticked or not, folder by folder.
    public IReadOnlyList<(Category Folder, IReadOnlyList<FileItem> Files)> ByFolder =>
        [.. Scan.Items.Where(i => i.Category is not null && !Bin.Contains(i.Path)).GroupBy(i => i.Category!.Value).OrderBy(g => g.Key)
            .Select(g => (g.Key, (IReadOnlyList<FileItem>)[.. g.OrderBy(i => i.Name, Scanner.ByName)]))];
}

public sealed class CleanupResult
{
    public List<Operation> Ops { get; } = [];
    public int Moved { get; internal set; }
    public int Binned { get; internal set; }
    public long BinnedBytes { get; internal set; }
    public int Duplicates { get; internal set; }
    public HashSet<string> Folders { get; } = [];
    public List<string> Problems { get; } = [];
}

public static class Cleanup
{
    /// The bin first, then sorting. Every change is recorded for Undo.
    ///
    /// A likely duplicate (only in OneDrive, so never read) goes only once `confirm` says it's byte for
    /// byte the same as the copy that stays. Without a confirm, or if they differ, it's put away like any
    /// other file: Tidy never throws anything out on a guess.
    public static CleanupResult Apply(CleanupPlan plan, Mover mover, Func<FileItem, bool>? confirm = null, Action<int, int>? progress = null)
    {
        var r = new CleanupResult();
        var bin = plan.ToBin;
        var going = bin.Select(i => i.Path).ToHashSet(Safety.PathComparer);
        var moves = plan.ToMove.ToList();
        int total = bin.Count + moves.Count, done = 0;
        void Step() => progress?.Invoke(++done, total);

        foreach (var it in bin)
        {
            var other = it.Flag?.Original is { } o ? Path.GetFileName(o) : null;
            if (Changed(it)) r.Problems.Add($"{it.Name} changed since the scan, left alone");
            // a copy only goes because another copy stays: that one must still be there, and not be on
            // its way to the bin in this same tidy
            else if (it.Flag is { IsDuplicate: true, Original: { } orig } && (!File.Exists(orig) || going.Contains(orig)))
                r.Problems.Add($"{it.Name} left alone: the copy it matches (“{other}”) isn’t staying");
            else if (it.Flag?.Kind == FlagKind.LikelyDuplicate && confirm?.Invoke(it) != true)
            {
                if (it.Category is not null)
                {
                    r.Problems.Add($"{it.Name} isn’t the same as “{other}”, so it was put away instead");
                    moves.Add(it);
                    continue;
                }
                r.Problems.Add($"{it.Name} isn’t the same as “{other}”, left alone");
            }
            else
            {
                try
                {
                    r.Ops.Add(mover.Recycle(it.Path, it.Bytes));
                    r.Binned++;
                    if (!it.OnlineOnly) r.BinnedBytes += it.Bytes;
                    if (it.Flag?.IsDuplicate == true) r.Duplicates++;
                }
                catch (Exception e) when (FileProblem.IsExpected(e)) { r.Problems.Add(FileProblem.Plain(e, it.Name, FileProblem.Doing.Binning)); }
            }
            Step();
        }

        foreach (var it in moves)
        {
            var folder = it.Category!.Value.FolderName();
            if (Changed(it)) r.Problems.Add($"{it.Name} changed since the scan, left alone");
            else
            {
                try
                {
                    r.Ops.AddRange(mover.Move(it.Path, folder, it.Bytes));
                    r.Moved++;
                    r.Folders.Add(folder);
                }
                catch (Exception e) when (FileProblem.IsExpected(e)) { r.Problems.Add(FileProblem.Plain(e, it.Name, FileProblem.Doing.Moving, folder)); }
            }
            Step();
        }
        return r;
    }

    /// Never touches a file that changed since the scan.
    static bool Changed(FileItem it) => File.Exists(it.Path) && Math.Abs((File.GetLastWriteTime(it.Path) - it.Modified).TotalSeconds) > 1;

    /// Reads both files to the last byte. One that's only in OneDrive is downloaded first; if that takes
    /// longer than `timeout`, the answer is no.
    public static bool SameContent(string a, string b, TimeSpan? timeout = null)
    {
        if (!File.Exists(a) || !File.Exists(b) || new FileInfo(a).Length != new FileInfo(b).Length) return false;
        var check = Task.Run(() => Hashing.Full(a) is { } h && h == Hashing.Full(b));
        return check.Wait(timeout ?? TimeSpan.FromSeconds(30)) && check.Result;
    }

    public static bool Confirm(FileItem it) => it.Flag?.Original is { } o && SameContent(it.Path, o);

    /// "Tidied Downloads · 34 sorted · 5 duplicates to the Recycle Bin"
    public static string Title(CleanupResult r, string place)
    {
        var parts = new List<string> { $"Tidied {place}" };
        if (r.Moved > 0) parts.Add($"{r.Moved:N0} sorted");
        if (r.Binned > 0) parts.Add($"{Fmt.BinCount(r.Binned, r.Duplicates)} to the Recycle Bin");
        return string.Join(" · ", parts);
    }
}
