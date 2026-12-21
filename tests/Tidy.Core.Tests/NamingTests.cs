using System.IO.Compression;
using Tidy.Core;

namespace Tidy.Core.Tests;

public class WordNamerTests
{
    static DocContent Doc(string text, string? title = null, string? site = null) => new(title, [.. text.Split('\n').Select(l => new TextLine(l.Trim()))], site);

    [Fact]
    public void Papers()
    {
        Assert.Equal("stripe-invoice-1043-nov-2026", WordNamer.Download(Doc("Invoice\nInvoice number 1043\nDate of issue November 3, 2026\nStripe, Inc.\n354 Oyster Point\nBill to\nHarbor Studio LLC")));
        // the company it's addressed to isn't who it's from
        Assert.Equal("fernpost-invoice-0921-oct-2026", WordNamer.Download(Doc("INVOICE\nBill to: Harbor Studio LLC\nInvoice # 0921\nFernpost, Inc.\n12 October 2026")));
        Assert.Equal("stripe-receipt-2391-1782-dec-2026", WordNamer.Download(Doc("Receipt from Stripe\nReceipt number 2391-1782\nDate paid Dec 9, 2026", site: "stripe.com")));
        Assert.Equal("lease-renewal-jan-2027", WordNamer.Download(Doc("LEASE RENEWAL\nThis renewal begins January 1, 2027 and runs for twelve months.")));
        Assert.Equal("boarding-pass-nov-2026", WordNamer.Download(Doc("Boarding pass\nJFK to LAX\n2026-11-24")));
    }

    [Fact]
    public void TitlesAndHeadings()
    {
        Assert.Equal("q3-board-deck", WordNamer.Download(Doc("Harbor Studio", title: "Q3 Board Deck")));
        Assert.Equal("weekend-in-positano", WordNamer.Download(Doc("Weekend in Positano\nDay one starts at the harbor.")) is { } s ? s.Replace("weekend-", "weekend-in-") : null);
        Assert.Equal("quarterly-hiring-plan", WordNamer.Download(new(null, [new("Page 1", .01), new("Quarterly hiring plan", .05), new("We want four people.", .02)], null)));
    }

    [Fact]
    public void KeepsTheNameWhenItCantTell()
    {
        Assert.Null(WordNamer.Download(Doc("")));
        Assert.Null(WordNamer.Download(Doc("12.4\n9:41\n88")));
        Assert.Null(WordNamer.Download(Doc("Invoice")));
        // an article that mentions an invoice is not one
        Assert.Null(WordNamer.Download(Doc("She said the invoice had been paid twice before anyone at the firm noticed it in the spring.")));
    }

    [Fact]
    public void PrivateNumbersStayOut()
    {
        var c = Doc("Statement\nAccount 4111 1111 1111 1111\ndana@example.com\nHarbor Bank Inc\nNovember 2026");
        Assert.Equal("harbor-bank-statement-nov-2026", WordNamer.Download(c with { Lines = [.. c.Lines.Select(l => l with { Text = NameRules.Redact(l.Text) })] }));
        Assert.DoesNotContain("4111", NameRules.Redact("4111 1111 1111 1111"));
    }

    [Fact]
    public void ScreenshotsAreNamedByTheBiggestWords()
    {
        TextLine[] page = [new("File Edit View Go Run", .03, .01), new("Weekly sync summary", .05, .2), new("Decisions, next steps and who owns them", .02, .3), new("9:41 AM", .06, .97)];
        Assert.Equal("weekly-sync-summary", WordNamer.Screenshot(page));
        // one word isn't enough: the next line helps
        Assert.Equal("pricing-choose-plan-fits", WordNamer.Screenshot([new("Pricing", .08, .1), new("Choose the plan that fits", .04, .2)])?.Replace("-that", ""));
        Assert.Null(WordNamer.Screenshot([new("9:41", .1), new("88%", .05)]));
        Assert.Null(WordNamer.Screenshot([]));
    }
}

public class DocTextTests
{
    sealed class NoPages : IPageReader
    {
        public Task<IReadOnlyList<TextLine>?> ReadImage(string path) => Task.FromResult<IReadOnlyList<TextLine>?>(null);
        public Task<IReadOnlyList<TextLine>?> ReadPdf(string path) => Task.FromResult<IReadOnlyList<TextLine>?>(null);
    }

    static string Zip(Folder f, string name, params (string Part, string Xml)[] parts)
    {
        var p = f.P(name);
        using var z = ZipFile.Open(p, ZipArchiveMode.Create);
        foreach (var (part, xml) in parts) { using var w = new StreamWriter(z.CreateEntry(part).Open()); w.Write(xml); }
        return p;
    }

    [Fact]
    public async Task ReadsOfficeFiles()
    {
        using var f = new Folder();
        const string w = "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"";
        var doc = await DocText.Read(Zip(f, "document (3).docx", ("word/document.xml", $"<w:document {w}><w:body><w:p><w:r><w:t>Lease </w:t></w:r><w:r><w:t>agreement</w:t></w:r></w:p><w:p><w:r><w:t>Signed January 4, 2027</w:t></w:r></w:p></w:body></w:document>")), new NoPages());
        Assert.Equal(["Lease agreement", "Signed January 4, 2027"], doc!.Lines.Select(l => l.Text));
        Assert.Equal("lease-agreement-jan-2027", WordNamer.Download(doc));

        const string a = "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"";
        var deck = await DocText.Read(Zip(f, "presentation.pptx", ("docProps/core.xml", "<cp xmlns:dc=\"dc\"><dc:title>PowerPoint Presentation</dc:title></cp>"), ("ppt/slides/slide1.xml", $"<s {a}><a:p><a:r><a:t>Q3 board deck</a:t></a:r></a:p></s>")), new NoPages());
        Assert.Null(deck!.Title);
        Assert.Equal("q3-board-deck", WordNamer.Download(deck));
    }

    [Fact]
    public async Task ADamagedOrTrickyFileKeepsItsName()
    {
        using var f = new Folder();
        f.Put("document.docx", "not a zip");
        Assert.Null(await DocText.Read(f.P("document.docx"), new NoPages()));
        // an XML file that tries to pull in something from outside is refused
        var evil = Zip(f, "document (1).docx", ("word/document.xml", "<!DOCTYPE d [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><d><p><t>&x;</t></p></d>"));
        Assert.Null(await DocText.Read(evil, new NoPages()));
    }

    [Fact]
    public async Task WebPagesAreReadAsText()
    {
        using var f = new Folder();
        f.Put("download.html", "<html><head><title>Sourdough &amp; rye starter guide</title><script>var evil = 1</script></head><body><h1>Feed it daily</h1></body></html>");
        var c = await DocText.Read(f.P("download.html"), new NoPages());
        Assert.Equal("sourdough-rye-starter-guide", WordNamer.Download(c!));
        Assert.DoesNotContain("evil", c!.Text);
    }

    [Theory]
    [InlineData("[ZoneTransfer]\r\nZoneId=3\r\nReferrerUrl=https://dashboard.stripe.com/invoices\r\nHostUrl=https://files.stripe.com/x.pdf", "dashboard.stripe.com")]
    [InlineData("[ZoneTransfer]\nZoneId=3\nHostUrl=https://www.delta.com/pass.pdf", "delta.com")]
    [InlineData("[ZoneTransfer]\nZoneId=3\nReferrerUrl=https://mail.google.com/\nHostUrl=https://mail-attachment.googleusercontent.com/a", null)]
    [InlineData("[ZoneTransfer]\nZoneId=3", null)]
    public void WhereItCameFrom(string mark, string? site) => Assert.Equal(site, Origin.SiteFrom(mark));
}

public class AutomaticTests
{
    sealed class FakePages : IPageReader
    {
        public Dictionary<string, string[]> Says { get; } = [];
        IReadOnlyList<TextLine>? Lines(string p) => Says.TryGetValue(Path.GetFileName(p), out var l) ? [.. l.Select((t, i) => new TextLine(t, .1 - i * .01, i * .1))] : null;
        public Task<IReadOnlyList<TextLine>?> ReadImage(string path) => Task.FromResult(Lines(path));
        public Task<IReadOnlyList<TextLine>?> ReadPdf(string path) => Task.FromResult(Lines(path));
    }

    sealed class Rig : IDisposable
    {
        public Folder F { get; } = new();
        public string Shots { get; }
        public FakePages Pages { get; } = new();
        public Automatic Auto { get; }
        public List<Run> Runs { get; } = [];
        public DateTime Now = DateTime.Now;

        public Rig(bool shots = true, bool rename = true, bool sort = true)
        {
            Shots = Path.Combine(F.Base, "Screenshots");
            Directory.CreateDirectory(Shots);
            F.Put("already-here.pdf", "old"); F.Put("IMG_0001.png", "old photo");
            Auto = new(F.Root, Shots, Pages, F.Bin);
            Auto.Named += (r, _) => Runs.Add(r);
            Auto.Sorted += Runs.Add;
            Auto.Set(new(shots, rename, sort, TimeSpan.FromSeconds(30)));
        }

        public async Task Pass(int seconds) { for (var i = 0; i < seconds; i++) { await Auto.Look(Now); Now = Now.AddSeconds(1); } }
        public void Dispose() => F.Dispose();
    }

    [Fact]
    public async Task TheFirstScreenshotEverIsNamedToo()
    {
        using var r = new Rig(shots: false);
        // Windows only makes the Screenshots folder when you take one
        Directory.Delete(r.Shots);
        r.Auto.Set(new(true, false, false, TimeSpan.FromSeconds(30)));
        await r.Pass(3);
        var name = $"Screenshot {r.Now:yyyy-MM-dd HHmmss}.png";
        r.Pages.Says[name] = ["Weekly sync summary"];
        Directory.CreateDirectory(r.Shots);
        File.WriteAllText(Path.Combine(r.Shots, name), "png");
        await r.Pass(4);
        Assert.StartsWith("weekly-sync-summary", Path.GetFileName(Assert.Single(Directory.GetFiles(r.Shots))));
    }

    [Fact]
    public void AFolderThatCantBeReadYetHasNoNewFiles()
    {
        if (OperatingSystem.IsWindows()) return;
        using var f = new Folder();
        f.Put("old.pdf");
        File.SetUnixFileMode(f.Root, UnixFileMode.None);
        var a = new Arrivals(f.Root, TimeSpan.Zero);
        File.SetUnixFileMode(f.Root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var now = DateTime.Now;
        Assert.Empty(Enumerable.Range(0, 4).SelectMany(i => a.Look(now.AddSeconds(i))));
        f.Put("new.pdf");
        Assert.Equal("new.pdf", Path.GetFileName(Assert.Single(Enumerable.Range(4, 4).SelectMany(i => a.Look(now.AddSeconds(i))).ToList())));
    }

    [Fact]
    public async Task NewDownloadsAreNamedThenSorted()
    {
        using var r = new Rig();
        r.Pages.Says["document (3).pdf"] = ["Invoice", "Invoice number 1043", "Stripe, Inc.", "November 3, 2026"];
        r.F.Put("document (3).pdf", "pdf", DateTime.Now);
        r.F.Put("Q3 Board Deck.pptx", "deck", DateTime.Now);
        await r.Pass(8);
        Assert.True(r.F.Has("stripe-invoice-1043-nov-2026.pdf"));
        Assert.True(r.F.Has("Q3 Board Deck.pptx"));
        await r.Pass(40);
        Assert.True(r.F.Has("Documents/stripe-invoice-1043-nov-2026.pdf") && r.F.Has("Presentations/Q3 Board Deck.pptx"));
        // what was there before the switch stays put
        Assert.True(r.F.Has("already-here.pdf") && r.F.Has("IMG_0001.png"));
        Assert.Equal(["document (3).pdf → stripe-invoice-1043-nov-2026.pdf", "2 downloads sorted"], r.Runs.Select(x => x.Title));
        Assert.False(r.Auto.IsBusy);
    }

    [Fact]
    public async Task UndoneFilesAreNotSortedAgain()
    {
        using var r = new Rig();
        r.F.Put("notes.txt", "x", DateTime.Now);
        await r.Pass(40);
        Assert.True(r.F.Has("Documents/notes.txt"));
        Undo.Reverse(r.Runs[^1].Ops, r.F.Root, r.F.Bin);
        await r.Pass(60);
        Assert.True(r.F.Has("notes.txt"));
        Assert.Single(r.Runs);
    }

    [Fact]
    public async Task UndoingAnOlderTidyIsNotNewDownloads()
    {
        // tidied while the switches were off, switched on, then undone
        using var r = new Rig(shots: false, rename: false, sort: false);
        r.F.Put("notes.txt", "x");
        var ops = r.F.Mover.Move(r.F.P("notes.txt"), "Documents");
        r.Auto.Set(new(false, true, true, TimeSpan.FromSeconds(30)));
        Undo.Reverse(ops, r.F.Root, r.F.Bin);
        r.Auto.Ignore([r.F.P("notes.txt")]);
        await r.Pass(60);
        Assert.True(r.F.Has("notes.txt") && r.Runs.Count == 0);
    }

    [Fact]
    public async Task ADownloadInProgressWaits()
    {
        using var r = new Rig();
        r.F.Put("movie.mp4", "", DateTime.Now); r.F.Put("movie.mp4.part", "half", DateTime.Now);
        await r.Pass(60);
        Assert.True(r.F.Has("movie.mp4") && r.Runs.Count == 0);
        File.Delete(r.F.P("movie.mp4.part")); File.WriteAllText(r.F.P("movie.mp4"), "whole");
        await r.Pass(40);
        Assert.True(r.F.Has("Video/movie.mp4"));
    }

    [Fact]
    public async Task ScreenshotsAreNamedWhereTheyAre()
    {
        using var r = new Rig(sort: false);
        r.Pages.Says["Screenshot 2026-12-20 094122.png"] = ["Weekly sync summary"];
        var stamp = r.Now.ToString("yyyy-MM-dd HHmmss");
        r.Pages.Says[$"Screenshot {stamp}.png"] = ["Weekly sync summary"];
        File.WriteAllText(Path.Combine(r.Shots, $"Screenshot {stamp}.png"), "png");
        File.WriteAllText(Path.Combine(r.Shots, "holiday.png"), "png");
        await r.Pass(4);
        Assert.True(File.Exists(Path.Combine(r.Shots, $"weekly-sync-summary {stamp}.png")));
        Assert.True(File.Exists(Path.Combine(r.Shots, "holiday.png")));
    }

    [Fact]
    public async Task OffMeansOff()
    {
        using var r = new Rig(shots: false, rename: false, sort: false);
        r.F.Put("document.pdf", "x", DateTime.Now);
        await r.Pass(60);
        Assert.True(r.F.Has("document.pdf") && r.Runs.Count == 0);
    }

    [Fact]
    public async Task ShortcutsAndHiddenFilesAreIgnored()
    {
        using var r = new Rig();
        r.F.Put("Chrome.lnk", "x", DateTime.Now); r.F.Put(".secret", "x", DateTime.Now);
        await r.Pass(60);
        Assert.True(r.F.Has("Chrome.lnk") && r.F.Has(".secret") && r.Runs.Count == 0);
    }
}
