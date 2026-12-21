using Tidy.Core;

namespace Tidy.Core.Tests;

/// A throwaway folder with files dated three days ago (fresh files are skipped by the scan).
/// Nothing outside it is touched.
public sealed class Folder : IDisposable
{
    public string Base { get; } = Path.Combine(Path.GetTempPath(), "tidy-test-" + Guid.NewGuid().ToString("N"));
    public string Root { get; }
    public string BinDir { get; }
    public FolderBin Bin { get; }
    public Mover Mover { get; }

    public Folder(string name = "Downloads")
    {
        Root = Path.Combine(Base, name);
        BinDir = Path.Combine(Base, "Bin");
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(BinDir);
        Bin = new(BinDir);
        Mover = new(Root, Bin);
    }

    public string P(string rel) => Path.Combine([Root, .. rel.Split('/')]);
    public bool Has(string rel) => File.Exists(P(rel));
    public string Read(string rel) => File.ReadAllText(P(rel));

    public string Put(string rel, string body = "body", DateTime? at = null)
    {
        var p = P(rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, body);
        var d = at ?? DateTime.Now.AddDays(-3);
        File.SetCreationTime(p, d);
        File.SetLastWriteTime(p, d);
        return p;
    }

    /// Every file and folder, with what's in it.
    public Dictionary<string, string> Snapshot() => Directory.EnumerateFileSystemEntries(Root, "*", SearchOption.AllDirectories)
        .ToDictionary(p => Path.GetRelativePath(Root, p), p => Directory.Exists(p) ? "folder" : File.ReadAllText(p));

    public ScanResult Scan(AppIndex? apps = null, params string[] online) =>
        new Scanner { Apps = apps ?? AppIndex.Empty, IsOnlineOnly = p => online.Contains(Path.GetFileName(p)) }.Scan(Root);

    public void Dispose() => Directory.Delete(Base, recursive: true);
}
