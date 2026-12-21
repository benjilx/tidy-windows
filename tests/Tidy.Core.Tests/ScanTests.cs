using Tidy.Core;

namespace Tidy.Core.Tests;

public class ScanTests
{
    static readonly AppIndex Apps = new([new("Lumen", "Lumen Labs", "4.2"), new("Paperline", "Paperline Inc", "2.0")]);

    static Folder Downloads()
    {
        var f = new Folder();
        var old = DateTime.Now.AddDays(-3);
        f.Put("Lumen-4.2.exe", "exe-bytes-lumen");
        f.Put("PaperlineSetup-x64.msi", "msi-paperline");
        f.Put("Setup-4.2.1.exe", "generic-setup");
        f.Put("Photos from Dana.zip", "zip-bytes");
        f.Put("Photos from Dana/1.jpg", "jpeg");
        f.Put("lease-renewal.pdf", "lease pdf body", old.AddSeconds(-100));
        f.Put("lease-renewal (1).pdf", "lease pdf body");
        f.Put("lease-renewal - Copy.pdf", "lease pdf body");
        f.Put("notes.txt", "different body same len");
        f.Put("big-video.crdownload", "partial");
        f.Put("Screenshot 2026-11-26 094112.png", "png");
        f.Put("budget.csv", "a,b");
        f.Put("Chrome.lnk", "shortcut");
        f.Put("fresh.pdf", "just arrived", DateTime.Now);
        f.Put(".hidden", "hidden");
        File.WriteAllText(Path.Combine(f.Base, "outside.txt"), "outside");
        File.CreateSymbolicLink(f.P("link-out"), Path.Combine(f.Base, "outside.txt"));
        return f;
    }

    [Fact]
    public void FlagsOnlyWhatItCanBackUp()
    {
        using var f = Downloads();
        var scan = f.Scan(Apps);
        FlagKind? Flag(string n) => scan.Items.First(i => i.Name == n).Flag?.Kind;

        Assert.Equal(FlagKind.Installed, Flag("Lumen-4.2.exe"));
        Assert.Equal(FlagKind.Installed, Flag("PaperlineSetup-x64.msi"));
        Assert.Null(Flag("Setup-4.2.1.exe"));
        Assert.Equal(FlagKind.Unzipped, Flag("Photos from Dana.zip"));
        Assert.Equal(FlagKind.Partial, Flag("big-video.crdownload"));
        Assert.Null(Flag("lease-renewal.pdf"));
        Assert.Equal(FlagKind.Duplicate, Flag("lease-renewal (1).pdf"));
        Assert.Equal(FlagKind.Duplicate, Flag("lease-renewal - Copy.pdf"));
        Assert.Null(Flag("notes.txt"));
        foreach (var never in new[] { "fresh.pdf", ".hidden", "link-out", "Photos from Dana", "Chrome.lnk" })
            Assert.DoesNotContain(scan.Items, i => i.Name == never);
        Assert.Contains(scan.Skipped, s => s.Name == "Chrome.lnk" && s.Reason == "A shortcut, left alone");
    }

    [Fact]
    public void UndoPutsEverythingBackExactly()
    {
        using var f = Downloads();
        var before = f.Snapshot();
        var r = Cleanup.Apply(new(f.Scan(Apps)), f.Mover);

        Assert.Empty(r.Problems);
        Assert.Equal(6, r.Binned);
        Assert.True(f.Has("Documents/lease-renewal.pdf") && !f.Has("lease-renewal.pdf"));
        Assert.True(f.Has("fresh.pdf") && f.Has("Chrome.lnk") && f.Has("Photos from Dana/1.jpg"));

        var undo = Undo.Reverse(r.Ops, f.Root, f.Bin);
        Assert.True(undo.Clean);
        Assert.Equal(before, f.Snapshot());
        Assert.Equal("outside", File.ReadAllText(Path.Combine(f.Base, "outside.txt")));
        Assert.Empty(Directory.GetFiles(f.BinDir));
    }

    [Fact]
    public void AKeptFileIsSorted()
    {
        using var f = Downloads();
        var plan = new CleanupPlan(f.Scan(Apps));
        plan.Bin.Remove(f.P("Lumen-4.2.exe"));
        Assert.Equal(5, Cleanup.Apply(plan, f.Mover).Binned);
        Assert.True(f.Has("Installers/Lumen-4.2.exe"));
    }

    [Fact]
    public void AProgramKeepsItsParts()
    {
        using var f = new Folder("Desktop");
        f.Put("Game.exe"); f.Put("engine.dll", "x"); f.Put("notes.txt", "y");
        var scan = f.Scan();
        Assert.Equal(["notes.txt"], scan.Items.Select(i => i.Name));
    }

    [Fact]
    public void QuickTidyOnlySortsAndDropsDuplicates()
    {
        using var f = Downloads();
        var r = Cleanup.Apply(CleanupPlan.Quick(f.Scan(Apps)), f.Mover);
        Assert.Equal((2, 2), (r.Binned, r.Duplicates));
        // left for the review to ask about
        Assert.True(f.Has("Lumen-4.2.exe") && f.Has("Photos from Dana.zip") && f.Has("big-video.crdownload"));
        Assert.Equal("Tidied Downloads · 5 sorted · 2 duplicates to the Recycle Bin", Cleanup.Title(r, "Downloads"));
    }

    [Fact]
    public void AFileChangedAfterTheScanIsLeftAlone()
    {
        using var f = new Folder();
        f.Put("a.txt", "one"); f.Put("a (1).txt", "one"); f.Put("b.txt", "two");
        var plan = new CleanupPlan(f.Scan());
        File.WriteAllText(f.P("a (1).txt"), "edited since"); File.WriteAllText(f.P("b.txt"), "edited since");
        var r = Cleanup.Apply(plan, f.Mover);
        Assert.Equal(0, r.Binned);
        Assert.True(f.Has("a (1).txt") && f.Has("b.txt"));
        Assert.Equal(2, r.Problems.Count);
    }

    [Fact]
    public void ACopyStaysWhenTheOriginalIsGone()
    {
        using var f = new Folder();
        f.Put("a.txt", "one"); f.Put("a (1).txt", "one");
        var plan = new CleanupPlan(f.Scan());
        File.Delete(f.P("a.txt"));
        var r = Cleanup.Apply(plan, f.Mover);
        Assert.Equal(0, r.Binned);
        Assert.True(f.Has("a (1).txt"));
    }

    [Fact]
    public void BigOldFilesAreOnlyEverYourPick()
    {
        using var f = new Folder();
        var p = f.Put("movie.mkv", "x");
        File.SetLastWriteTime(p, DateTime.Now.AddDays(-200)); File.SetLastAccessTime(p, DateTime.Now.AddDays(-200));
        var scan = new Scanner { BigBytes = 1 }.Scan(f.Root);
        Assert.Equal(FlagKind.OldBig, scan.Items[0].Flag?.Kind);
        Assert.Empty(new CleanupPlan(scan).ToBin);
    }

    // ---- OneDrive and duplicates

    [Fact]
    public void OnlineOnlyCopiesAreLikelyDuplicates()
    {
        using var f = new Folder();
        f.Put("chart.png", "same-size-body"); f.Put("chart (1).png", "same-size-body");
        f.Put("draft.txt", "first version!"); f.Put("draft (1).txt", "second version");
        f.Put("other.png", "same-size-bodX");
        var scan = f.Scan(null, "chart (1).png");
        Flag? Flag(string n) => scan.Items.First(i => i.Name == n).Flag;
        Assert.Equal(FlagKind.LikelyDuplicate, Flag("chart (1).png")?.Kind);
        Assert.Equal(f.P("chart.png"), Flag("chart (1).png")?.Original);
        Assert.Null(Flag("chart.png"));
        Assert.Null(Flag("draft (1).txt"));
        Assert.Null(Flag("other.png"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    public void ALikelyDuplicateIsReadBeforeItGoes(bool? same)
    {
        using var f = new Folder();
        f.Put("chart.png", "same-size-body"); f.Put("chart (1).png", "same-size-body");
        var r = Cleanup.Apply(new(f.Scan(null, "chart (1).png")), f.Mover, same is null ? null : _ => same.Value);
        Assert.Equal(same == true ? 1 : 0, r.Binned);
        Assert.Equal(same != true, f.Has("Images/chart (1).png"));
        Assert.True(f.Has("Images/chart.png"));
    }

    [Fact]
    public void AlreadyFiledGoesInsteadOfMovingInTwice()
    {
        using var f = new Folder();
        const string shot = "Screenshot 2026-11-26 094112.png";
        f.Put(shot, "the same picture"); f.Put("Screenshots/" + shot, "the same picture");
        f.Put("photo.jpg", "jpeg body one"); f.Put("Images/photo.jpg", "jpeg body two");
        var scan = f.Scan();
        Assert.Equal($"Already in Screenshots as “{shot}”", scan.Items.First(i => i.Name == shot).Flag?.Detail);
        Assert.Equal(1, Cleanup.Apply(new(scan), f.Mover).Duplicates);
        Assert.False(f.Has("Screenshots/Screenshot 2026-11-26 094112 (2).png"));
        // same size, different picture: both stay
        Assert.Equal(("jpeg body two", "jpeg body one"), (f.Read("Images/photo.jpg"), f.Read("Images/photo (2).jpg")));
    }

    [Fact]
    public void AlreadyFiledMeansTheWholeFileMatches()
    {
        using var f = new Folder();
        // same size, same start, same end: only the middle differs
        var a = new string('a', 300_000);
        f.Put("report.pdf", a); f.Put("Documents/report.pdf", a[..150_000] + "b" + a[150_001..]);
        Assert.Null(Assert.Single(f.Scan().Items).Flag);
    }

    [Fact]
    public void DuplicatesInsideTidyFoldersOnly()
    {
        using var f = new Folder();
        f.Put("Images/pic.png", "picture body"); f.Put("Images/pic (1).png", "picture body"); f.Put("Images/other.png", "picture bodY");
        f.Put("Projects/a.txt", "same words"); f.Put("Projects/a (1).txt", "same words");
        var scan = f.Scan();
        var only = Assert.Single(scan.Items);
        Assert.Equal(("pic (1).png", null), (only.Name, only.Category));
        Assert.Equal("Same file as “pic.png” in Images", only.Flag?.Detail);
        var r = Cleanup.Apply(new(scan), f.Mover);
        Assert.Equal((1, 0), (r.Binned, r.Moved));
        Assert.True(Undo.Reverse(r.Ops, f.Root, f.Bin).Clean && f.Has("Images/pic (1).png"));
    }

    [Fact]
    public void ReadsEveryByte()
    {
        using var f = new Folder();
        var big = new string('a', 300_000);
        f.Put("a.txt", big); f.Put("b.txt", big);
        // same length, same start and end: only a full read tells them apart
        f.Put("c.txt", big[..150_000] + "b" + big[150_001..]);
        Assert.True(Cleanup.SameContent(f.P("a.txt"), f.P("b.txt")));
        Assert.Equal(Hashing.Quick(f.P("a.txt")), Hashing.Quick(f.P("c.txt")));
        Assert.False(Cleanup.SameContent(f.P("a.txt"), f.P("c.txt")));
        Assert.False(Cleanup.SameContent(f.P("a.txt"), f.P("missing.txt")));
        Assert.Equal(["b.txt"], f.Scan().Flagged.Select(i => i.Name));
    }

    [Theory]
    [InlineData("Mozilla Firefox (x64 en-US)", "Mozilla Firefox")]
    [InlineData("7-Zip 24.08 (x64)", "7-Zip")]
    [InlineData("Obsidian", "Obsidian")]
    [InlineData("Microsoft Visual Studio Code (User)", "Microsoft Visual Studio Code")]
    [InlineData("Node.js", "Node.js")]
    [InlineData("Python 3.13.1 (64-bit)", "Python")]
    [InlineData("Office 365", "Office 365")]
    [InlineData("(x64)", "(x64)")]
    public void AppsAreCalledWhatPeopleCallThem(string windows, string people) => Assert.Equal(people, new InstalledApp(windows).ShortName);
}
