using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Tidy.Core;

/// A file's identity on disk. It stays the same when the file is renamed, moved out and back, or
/// restored by Undo, so a file that returns is never mistaken for a new one.
public static class FileIdentity
{
    public static string? Of(string path)
    {
        try
        {
            if (OperatingSystem.IsWindows()) return OnWindows(path);
            var f = new FileInfo(path);
            return f.Exists ? $"{f.CreationTimeUtc.Ticks}-{f.Length}" : null;
        }
        catch (Exception e) when (FileProblem.IsExpected(e)) { return null; }
    }

    [SupportedOSPlatform("windows")]
    static string? OnWindows(string path)
    {
        using var h = CreateFile(path, 0, 7, 0, 3, 0x00200000 | 0x02000000, 0);
        return !h.IsInvalid && GetFileInformationByHandle(h, out var i) ? $"{i.Volume:x}-{i.IndexHigh:x}{i.IndexLow:x8}" : null;
    }

    // Pack 4: Windows leaves no gap after Attributes. Without it the volume and half the file's number were read from the wrong place
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct ByHandle { public uint Attributes; public long Created, Accessed, Written; public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow; }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint mode, uint flags, nint template);
    [DllImport("kernel32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, out ByHandle info);
}

/// New files in one folder, once they've finished arriving. What was there at the start is never touched.
public sealed class Arrivals
{
    sealed record Waiting(DateTime First, long Size, DateTime Since);

    static readonly string[] Partials = [".part", ".crdownload", ".download", ".partial"];
    readonly string _root;
    readonly TimeSpan _settle;
    readonly HashSet<string> _known = new(Safety.PathComparer);
    readonly HashSet<string> _seen = [];
    bool _started;
    readonly Dictionary<string, Waiting> _waiting = new(Safety.PathComparer);

    public Arrivals(string root, TimeSpan settle)
    {
        (_root, _settle) = (root, settle);
        Start();
    }

    /// Everything that's here already is yours. If the folder can't be read yet, this waits until it can,
    /// so old files are never mistaken for new ones.
    void Start()
    {
        if (Names() is not { } names) return;
        _known.UnionWith(names);
        _seen.UnionWith(names.Where(n => !Rules.PartialExts.Contains(Rules.SplitExt(n).Ext)).Select(n => FileIdentity.Of(Path.Combine(_root, n))).OfType<string>());
        _started = true;
    }

    public bool IsWaiting => _waiting.Count > 0;

    /// A file Undo just put back: it's yours to place now, not a new arrival.
    public void Ignore(string path)
    {
        if (FileIdentity.Of(path) is { } id) _seen.Add(id);
        _waiting.Remove(Path.GetFileName(path));
        _known.Add(Path.GetFileName(path));
    }

    /// null when the folder can't be read. A folder that isn't there has nothing in it: Windows only makes
    /// Screenshots when you take your first one.
    HashSet<string>? Names()
    {
        try { return new(Directory.EnumerateFiles(_root).Select(p => Path.GetFileName(p)!), Safety.PathComparer); }
        catch (DirectoryNotFoundException) { return new(Safety.PathComparer); }
        catch (Exception e) when (FileProblem.IsExpected(e)) { return null; }
    }

    /// Files that finished since the last look, by path.
    public List<string> Look(DateTime now)
    {
        if (!_started) { Start(); return []; }
        if (Names() is not { } names) return [];
        foreach (var n in names.Where(n => !_known.Contains(n))) _waiting.TryAdd(n, new(now, -1, now));
        _known.Clear();
        _known.UnionWith(names);

        var done = new List<string>();
        foreach (var (name, w) in _waiting.ToList())
        {
            var path = Path.Combine(_root, name);
            var f = new FileInfo(path);
            if (!f.Exists || name.StartsWith('.') || (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || f.LinkTarget is not null
                || Rules.PartialExts.Contains(Rules.SplitExt(name).Ext) || Rules.LeaveAloneExts.Contains(Rules.SplitExt(name).Ext)) { _waiting.Remove(name); continue; }
            if (f.Length != w.Size) { _waiting[name] = w with { Size = f.Length, Since = now }; continue; }
            // Firefox keeps a partial next to the final name while downloading; an empty file may still be starting
            if (now - w.Since < _settle || Partials.Any(p => File.Exists(path + p)) || (f.Length == 0 && now - w.First < TimeSpan.FromSeconds(90)) || !IsFree(path)) continue;
            _waiting.Remove(name);
            // a file that comes back (Undo, dragged out of a folder, renamed in Explorer) isn't new
            if (FileIdentity.Of(path) is { } id && _seen.Add(id)) done.Add(path);
        }
        return done;
    }

    /// Nothing is still writing to it.
    static bool IsFree(string path)
    {
        try { using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete); return true; }
        catch (Exception e) when (FileProblem.IsExpected(e)) { return false; }
    }
}

public sealed record AutomaticOptions(bool NameScreenshots, bool RenameDownloads, bool SortDownloads, TimeSpan SortAfter);

/// The switches that work on their own: name screenshots, rename downloads, sort downloads as they
/// arrive. They only move and rename, never throw anything out, and only touch files that arrive after
/// they're switched on.
public sealed class Automatic(string downloads, string screenshots, IPageReader pages, IRecycleBin bin)
{
    readonly Mover _downloads = new(downloads, bin), _shots = new(screenshots, bin);
    Arrivals? _newDownloads, _newShots;
    readonly List<(string Path, DateTime Arrived)> _toSort = [];

    public AutomaticOptions Options { get; private set; } = new(false, false, false, TimeSpan.FromSeconds(30));
    /// A file got a name: the run, and where the file is now.
    public event Action<Run, string>? Named;
    /// New downloads went into their folders.
    public event Action<Run>? Sorted;

    public void Set(AutomaticOptions o)
    {
        var watch = o.RenameDownloads || o.SortDownloads;
        _newDownloads = !watch ? null : _newDownloads ?? new(downloads, TimeSpan.FromSeconds(2));
        // screenshots are saved in one go, so they settle faster
        _newShots = !o.NameScreenshots ? null : _newShots ?? new(screenshots, TimeSpan.FromSeconds(0.4));
        if (!o.SortDownloads) _toSort.Clear();
        Options = o;
    }

    /// Undo put these back, so the switches leave them where they are.
    public void Ignore(IEnumerable<string> paths)
    {
        foreach (var p in paths) { _newDownloads?.Ignore(p); _newShots?.Ignore(p); _toSort.RemoveAll(t => Safety.PathComparer.Equals(t.Path, p)); }
    }

    public bool IsBusy => _toSort.Count > 0 || _newDownloads?.IsWaiting == true || _newShots?.IsWaiting == true;

    public async Task Look(DateTime now)
    {
        foreach (var path in _newShots?.Look(now) ?? []) await NameScreenshot(path, now);
        foreach (var path in _newDownloads?.Look(now) ?? [])
        {
            var at = Options.RenameDownloads ? await NameDownload(path) : path;
            if (Options.SortDownloads) _toSort.Add((at, now));
        }
        SortDue(now);
    }

    async Task NameScreenshot(string path, DateTime now)
    {
        var name = Path.GetFileName(path);
        if (!Rules.IsScreenshotName(name, Rules.SplitExt(name).Ext)) return;
        // one copied in from long ago isn't a screenshot you just took
        if (ScreenshotNames.CaptureDate(name) is { } taken && now - taken > TimeSpan.FromHours(6)) return;
        if (await Try(() => pages.ReadImage(path)) is not { } lines || WordNamer.Screenshot(lines) is not { } slug) return;
        Rename(_shots, path, ScreenshotNames.FileName(name, slug, File.GetCreationTime(path)), RunKind.ScreenshotName);
    }

    async Task<string> NameDownload(string path)
    {
        var name = Path.GetFileName(path);
        if (!DocText.CanRead(name) || !NameRules.NeedsName(name) || Rules.IsScreenshotName(name, Rules.SplitExt(name).Ext)) return path;
        if (await Try(() => DocText.Read(path, pages)) is not { } content || WordNamer.Download(content) is not { } slug) return path;
        return Rename(_downloads, path, NameRules.FileName(slug, name), RunKind.DownloadName);
    }

    /// Reading can fail on a damaged file or a slow disk. The file then keeps its name.
    static async Task<T?> Try<T>(Func<Task<T?>> read) where T : class
    {
        try { return await read().WaitAsync(TimeSpan.FromSeconds(20)); }
        catch (Exception e) when (FileProblem.IsExpected(e) || e is TimeoutException) { FileProblem.Log?.Invoke($"read | {e.GetType().Name} | {e.Message}"); return null; }
    }

    string Rename(Mover mover, string path, string newName, RunKind kind)
    {
        try
        {
            var op = mover.Rename(path, newName);
            Named?.Invoke(new(kind, $"{Path.GetFileName(path)} → {Path.GetFileName(op.To)}", mover.Root, [op]), op.To!);
            return op.To!;
        }
        catch (Exception e) when (FileProblem.IsExpected(e)) { FileProblem.Plain(e, Path.GetFileName(path), FileProblem.Doing.Renaming); return path; }
    }

    /// Files that land together are sorted together, as one line in Recent with one Undo.
    void SortDue(DateTime now)
    {
        var due = _toSort.Where(t => now - t.Arrived >= Options.SortAfter).ToList();
        var ops = new List<Operation>();
        var done = new List<(string Name, string Folder)>();
        foreach (var t in due)
        {
            var name = Path.GetFileName(t.Path);
            if (!File.Exists(t.Path) || Rules.CategoryOf(name, Rules.SplitExt(name).Ext) is not { } cat) { _toSort.Remove(t); continue; }
            try
            {
                ops.AddRange(_downloads.Move(t.Path, cat.FolderName(), new FileInfo(t.Path).Length));
                done.Add((name, cat.FolderName()));
                _toSort.Remove(t);
            }
            catch (Exception e) when (FileProblem.IsExpected(e))
            {
                FileProblem.Plain(e, name, FileProblem.Doing.Moving, cat.FolderName());
                // open in another app: try again later, and give up after an hour
                if (!FileProblem.IsInUse(e) || now - t.Arrived > TimeSpan.FromHours(1)) _toSort.Remove(t);
            }
        }
        if (done.Count == 0) return;
        var title = done.Count == 1 ? $"{done[0].Name} → {done[0].Folder}" : $"{Fmt.Count(done.Count, "download")} sorted";
        Sorted?.Invoke(new(RunKind.AutoSort, title, _downloads.Root, ops));
    }
}
