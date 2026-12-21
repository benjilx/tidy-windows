namespace Tidy.Core;

public interface IRecycleBin
{
    /// Moves the file to the bin and returns where it landed. Never deletes: when the bin can't take
    /// it (some network and USB drives have none), it throws and the file stays.
    string? Send(string path);
    /// Whether this path is inside this bin: Undo only brings binned things back out of one.
    bool Holds(string path);
    /// Called once a file has been put back from `landed`.
    void Restored(string landed) { }
}

/// For tests and demos: a plain folder stands in for the Recycle Bin.
public sealed class FolderBin(string dir) : IRecycleBin
{
    public string? Send(string path)
    {
        Directory.CreateDirectory(dir);
        var dst = Safety.UniquePath(Path.Combine(dir, Path.GetFileName(path)));
        Mover.MoveEntry(path, dst);
        return dst;
    }
    public bool Holds(string path) => Safety.IsWithin(dir, path);
}

/// Does the moving. Every change comes back as an Operation so it can be undone.
public sealed class Mover(string root, IRecycleBin bin)
{
    public string Root { get; } = Path.GetFullPath(root);
    public IRecycleBin Bin { get; } = bin;

    /// File.Move refuses to replace anything, so a file that lands a moment later is never lost.
    internal static void MoveEntry(string from, string to)
    {
        if (Directory.Exists(from)) Directory.Move(from, to); else File.Move(from, to, overwrite: false);
    }

    void CheckSource(string path)
    {
        var name = Path.GetFileName(path);
        if (!Safety.IsWithin(Root, path)) throw TidyException.Outside(name);
        if (Safety.IsLink(path)) throw TidyException.Outside(name);
        if (!Safety.Exists(path)) throw TidyException.Missing(name);
    }

    /// Moves a file into root\folder\, making the folder if needed.
    public List<Operation> Move(string path, string folder, long bytes = 0)
    {
        CheckSource(path);
        if (!Safety.IsSafeName(folder)) throw TidyException.UnsafeName(folder);
        var ops = new List<Operation>();
        var dir = Path.Combine(Root, folder);
        if (File.Exists(dir)) throw TidyException.UnsafeName(folder);
        if (!Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
            ops.Add(new(OpKind.MakeFolder, dir));
        }
        var dst = Safety.UniquePath(Path.Combine(dir, Path.GetFileName(path)));
        try
        {
            if (!Safety.IsWithin(Root, dst)) throw TidyException.Outside(folder);
            MoveEntry(path, dst);
        }
        catch when (ops.Count > 0)
        {
            // the move didn't happen: don't leave an empty folder behind
            try { Directory.Delete(dir); } catch (IOException) { }
            throw;
        }
        ops.Add(new(OpKind.Move, path, dst, bytes));
        return ops;
    }

    public Operation Rename(string path, string newName)
    {
        CheckSource(path);
        if (!Safety.IsSafeName(newName)) throw TidyException.UnsafeName(newName);
        var target = Path.Combine(Path.GetDirectoryName(path)!, newName);
        var dst = Safety.IsCaseOnlyRename(path, target) ? target : Safety.UniquePath(target);
        MoveEntry(path, dst);
        return new(OpKind.Rename, path, dst);
    }

    public Operation Recycle(string path, long bytes = 0)
    {
        CheckSource(path);
        return new(OpKind.Bin, path, Bin.Send(path), bytes);
    }
}

public sealed class UndoReport
{
    public int Restored { get; internal set; }
    /// Files in the Recycle Bin that Tidy can't find there, because Windows never said where they went.
    public List<string> ByHand { get; } = [];
    public List<string> Problems { get; } = [];
    public bool Clean => ByHand.Count == 0 && Problems.Count == 0;
    /// Why something didn't come back, in one line. null when everything did.
    public string? Why => (Problems.Count, ByHand.Count) switch
    {
        (0, 0) => null,
        (1, 0) => Problems[0],
        (0, 1) => $"{ByHand[0]} is in the Recycle Bin. Restore it from there",
        (0, var n) => $"{n:N0} files are in the Recycle Bin. Restore them from there",
        var (p, n) => $"{p + n:N0} files couldn’t be put back",
    };
}

public static class Undo
{
    /// Folders Explorer drops its own files into; one with only these is empty.
    static readonly HashSet<string> ExplorerFiles = Rules.Set("desktop.ini thumbs.db .ds_store");

    /// Reverses a run's operations, newest first. An operation that reaches outside the folder the run
    /// tidied is left alone: history is a file another app could edit, so its paths are never trusted.
    public static UndoReport Reverse(IReadOnlyList<Operation> ops, string root, IRecycleBin bin)
    {
        var rep = new UndoReport();
        try { Safety.CheckRoot(root); }
        catch (TidyException e) { rep.Problems.Add(e.Message); return rep; }

        foreach (var op in ops.Reverse())
        {
            var name = Path.GetFileName(op.From);
            if (!Allowed(op, root, bin)) { rep.Problems.Add($"{name}: outside {Path.GetFileName(root)}, left alone"); continue; }
            if (op.Op == OpKind.MakeFolder) { RemoveIfEmpty(op.From); continue; }
            if (op.To is null) { rep.ByHand.Add(name); continue; }
            if (!Safety.Exists(op.To))
            {
                rep.Problems.Add(op.Op == OpKind.Bin ? $"{name} isn’t in the Recycle Bin anymore" : $"{Path.GetFileName(op.To)} was moved or renamed since, so it stays where it is");
                continue;
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(op.From)!);
                var dst = Safety.IsCaseOnlyRename(op.To, op.From) ? op.From : Safety.UniquePath(op.From);
                Mover.MoveEntry(op.To, dst);
                if (op.Op == OpKind.Bin) bin.Restored(op.To);
                rep.Restored++;
            }
            catch (Exception e) when (FileProblem.IsExpected(e)) { rep.Problems.Add(FileProblem.Plain(e, name, FileProblem.Doing.Moving, Path.GetFileName(root))); }
        }
        return rep;
    }

    static void RemoveIfEmpty(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return;
            var left = Directory.GetFileSystemEntries(dir);
            if (left.Any(f => !ExplorerFiles.Contains(Path.GetFileName(f)))) return;
            foreach (var f in left) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); }
            // only ever removes an empty folder, even if a file lands in it a moment later
            Directory.Delete(dir, recursive: false);
        }
        catch (Exception e) when (FileProblem.IsExpected(e)) { }
    }

    /// Where an operation may put things back from and to: inside the run's folder, or out of the bin.
    public static bool Allowed(Operation op, string root, IRecycleBin bin)
    {
        if (!Safety.IsWithin(root, op.From)) return false;
        if (op.To is null) return true;
        return op.Op == OpKind.Bin ? bin.Holds(op.To) : Safety.IsWithin(root, op.To);
    }
}
