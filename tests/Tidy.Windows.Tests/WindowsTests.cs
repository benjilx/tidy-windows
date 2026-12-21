using Tidy.Core;
using Tidy.Platform;

namespace Tidy.Windows.Tests;

/// Files in a throwaway folder, sent to the real Recycle Bin and brought back. Nothing of yours is touched.
public sealed class BinTests : IDisposable
{
    readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "tidy-win-" + Guid.NewGuid().ToString("N"))).FullName;
    readonly WindowsBin _bin = new();
    public void Dispose() => Directory.Delete(_root, recursive: true);

    string Put(string name, string body = "body")
    {
        var p = Path.Combine(_root, name);
        File.WriteAllText(p, body);
        return p;
    }

    [Theory]
    [InlineData("resume (1).pdf")]
    [InlineData("résumé – final 履歴書.pdf")]
    [InlineData("no extension")]
    public void GoesToTheBinAndComesBack(string name)
    {
        var p = Put(name, "the very same words");
        var op = new Mover(_root, _bin).Recycle(p);
        Assert.False(File.Exists(p));
        Assert.NotNull(op.To);
        Assert.True(File.Exists(op.To), op.To);
        Assert.True(_bin.Holds(op.To!), op.To);

        var back = Undo.Reverse([op], _root, _bin);
        Assert.True(back.Clean, string.Join("; ", back.Problems.Concat(back.ByHand)));
        Assert.Equal("the very same words", File.ReadAllText(p));
        // and the bin doesn't keep an empty entry for it
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(op.To!)!, "$I" + Path.GetFileName(op.To!)[2..])));
    }

    [Fact]
    public void AFileInUseStaysPut()
    {
        var p = Put("open.docx");
        using (new FileStream(p, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var e = Assert.ThrowsAny<Exception>(() => new Mover(_root, _bin).Recycle(p));
            Assert.True(FileProblem.IsExpected(e), e.ToString());
            Assert.True(FileProblem.IsInUse(e), e.ToString());
        }
        Assert.Equal("body", File.ReadAllText(p));
    }

    [Fact]
    public void AWholeTidyAndItsUndo()
    {
        foreach (var (name, body) in new[] { ("resume.pdf", "a"), ("resume (1).pdf", "a"), ("notes.txt", "b"), ("cat.jpg", "c"), ("Steam.lnk", "d") })
        {
            var p = Put(name, body);
            File.SetCreationTime(p, DateTime.Now.AddDays(-3));
            File.SetLastWriteTime(p, DateTime.Now.AddDays(-3));
        }
        var before = Directory.GetFileSystemEntries(_root, "*", SearchOption.AllDirectories).Order().ToList();
        var r = Cleanup.Apply(CleanupPlan.Quick(new Scanner().Scan(_root)), new Mover(_root, _bin), Cleanup.Confirm);
        Assert.Empty(r.Problems);
        Assert.Equal((3, 1), (r.Moved, r.Binned));
        Assert.True(File.Exists(Path.Combine(_root, "Documents", "resume.pdf")));
        Assert.True(File.Exists(Path.Combine(_root, "Steam.lnk")));
        Assert.True(Undo.Reverse(r.Ops, _root, _bin).Clean);
        Assert.Equal(before, Directory.GetFileSystemEntries(_root, "*", SearchOption.AllDirectories).Order());
    }
}

public class ReaderTests
{
    static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
    readonly WindowsReader _reader = new();

    [Fact]
    public async Task NamesAScreenshotFromItsWords()
    {
        Assert.True(_reader.CanRead, "Windows has no text reader for this PC's languages");
        var lines = await _reader.ReadImage(Fixture("screenshot.png"));
        Assert.NotNull(lines);
        Assert.Equal("weekly-sync-summary", WordNamer.Screenshot(lines));
    }

    [Fact]
    public async Task NamesAScannedPdfFromItsFirstPage()
    {
        Assert.True(_reader.CanRead, "Windows has no text reader for this PC's languages");
        var doc = await DocText.Read(Fixture("scan.pdf"), _reader);
        Assert.NotNull(doc);
        Assert.Equal("stripe-invoice-1043-nov-2026", WordNamer.Download(doc));
    }
}

public class PcTests
{
    [Fact]
    public void KnowsWhereThingsAre()
    {
        var p = Places.OnThisPc();
        Assert.All([p.Desktop, p.Downloads, p.Screenshots, p.Support], x => Assert.True(Path.IsPathFullyQualified(x), x));
        Assert.Equal(("Desktop", "Downloads"), (p.NameOf(p.Desktop), p.NameOf(p.Downloads)));
    }

    [Fact]
    public void ReadsWhichAppsAreInstalled() => Assert.NotNull(AppIndex.FromWindows());

    [Fact]
    public void KnowsWhichSiteADownloadCameFrom()
    {
        var p = Path.Combine(Path.GetTempPath(), "tidy-win-" + Guid.NewGuid().ToString("N") + ".pdf");
        File.WriteAllText(p, "x");
        try
        {
            File.WriteAllText(p + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\nReferrerUrl=https://dashboard.stripe.com/invoices\r\n");
            Assert.Equal("dashboard.stripe.com", Origin.Site(p));
        }
        finally { File.Delete(p); }
    }

    [Fact]
    public void StartsWithWindowsOnlyWhenAsked()
    {
        var was = Shell.StartsWithWindows;
        try
        {
            Shell.StartsWithWindows = true; Assert.True(Shell.StartsWithWindows);
            Shell.StartsWithWindows = false; Assert.False(Shell.StartsWithWindows);
        }
        finally { Shell.StartsWithWindows = was; }
    }
}
