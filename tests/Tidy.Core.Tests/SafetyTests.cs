using Tidy.Core;

namespace Tidy.Core.Tests;

public class SafetyTests
{
    /// A Windows PC's folders, checked as text, so this runs on any computer.
    static readonly FolderGuard Pc = new(@"C:\Users\Dana", [@"C:\Users\Dana", @"C:\Users"],
        [@"C:\Windows", @"C:\Program Files", @"C:\Program Files (x86)", @"C:\ProgramData", @"C:\Users\Dana\AppData", @"C:\Users\Public"], [@"C:\Users\Dana\AppData\Local\Temp\"]);

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"D:\")]
    [InlineData(@"C:\Users")]
    [InlineData(@"c:\users\dana\")]
    [InlineData(@"C:\Windows\System32")]
    [InlineData(@"C:\WINDOWS")]
    [InlineData(@"C:\Program Files (x86)\Steam")]
    [InlineData(@"C:\Users\Dana\AppData\Roaming\Code")]
    [InlineData(@"C:\Users\Public\Desktop")]
    [InlineData(@"C:\$Recycle.Bin\S-1-5-21")]
    [InlineData(@"C:\Users\Dana\.ssh")]
    [InlineData(@"\\server\share")]
    [InlineData(@"\\?\C:\Windows")]
    public void NeverOrganizes(string path) => Assert.True(Pc.Refuses(path));

    [Theory]
    [InlineData(@"C:\Users\Dana\Downloads")]
    [InlineData(@"C:\Users\Dana\OneDrive\Desktop")]
    [InlineData(@"C:\Users\Dana\OneDrive - Harbor Studio\Desktop")]
    [InlineData(@"D:\Projects")]
    [InlineData(@"C:\Windows Photos")]
    [InlineData(@"C:\Users\Dana\AppData\Local\Temp\tidy-test")]
    [InlineData(@"\\server\share\Scans")]
    public void OrdinaryFoldersAreFine(string path) => Assert.False(Pc.Refuses(path));

    [Theory]
    [InlineData("report.pdf", true)]
    [InlineData("a/b", false)]
    [InlineData("a\\b", false)]
    [InlineData("what?.txt", false)]
    [InlineData("time 9:41.png", false)]
    [InlineData("ends with dot.", false)]
    [InlineData("ends with space ", false)]
    [InlineData("two\nlines.png", false)]
    [InlineData(".hidden", false)]
    [InlineData("aux.txt", false)]
    [InlineData("auxiliary.txt", true)]
    [InlineData("..", false)]
    public void NamesWindowsTakes(string name, bool ok) => Assert.Equal(ok, Safety.IsSafeName(name));

    [Fact]
    public void NeverOverwrites()
    {
        using var f = new Folder();
        f.Put("notes.txt", "mine"); f.Put("Documents/notes.txt", "existing"); f.Put("taken.pdf", "b"); f.Put("a.pdf", "a");
        Assert.EndsWith("notes (2).txt", f.Mover.Move(f.P("notes.txt"), "Documents")[^1].To);
        Assert.Equal("existing", f.Read("Documents/notes.txt"));
        Assert.EndsWith("taken (2).pdf", f.Mover.Rename(f.P("a.pdf"), "taken.pdf").To);
        Assert.Equal("b", f.Read("taken.pdf"));
    }

    [Fact]
    public void StaysInsideTheFolder()
    {
        using var f = new Folder();
        var outside = Path.Combine(f.Base, "outside.txt");
        File.WriteAllText(outside, "x");
        f.Put("notes.txt");
        File.CreateSymbolicLink(f.P("link-out"), outside);
        Directory.CreateSymbolicLink(f.P("Documents"), f.BinDir);
        Assert.Throws<TidyException>(() => f.Mover.Recycle(outside));
        Assert.Throws<TidyException>(() => f.Mover.Move(f.P("link-out"), "Other"));
        Assert.Throws<TidyException>(() => f.Mover.Move(f.P("notes.txt"), "../escape"));
        // a "Documents" that is really a link to somewhere else is never moved into
        Assert.Throws<TidyException>(() => f.Mover.Move(f.P("notes.txt"), "Documents"));
        Assert.Throws<TidyException>(() => Safety.CheckRoot(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        Assert.True(f.Has("notes.txt"));
    }

    [Fact]
    public void OnlyTheCapitalsChange()
    {
        using var f = new Folder();
        f.Put("stripe-invoice.pdf");
        var op = f.Mover.Rename(f.P("stripe-invoice.pdf"), "Stripe-Invoice.pdf");
        Assert.Equal(["Stripe-Invoice.pdf"], Directory.GetFiles(f.Root).Select(Path.GetFileName));
        Undo.Reverse([op], f.Root, f.Bin);
        Assert.Equal(["stripe-invoice.pdf"], Directory.GetFiles(f.Root).Select(Path.GetFileName));
    }

    /// history.json could be edited by another app: Undo never moves anything from or to outside the run's folder.
    [Fact]
    public void UndoNeverTrustsAPath()
    {
        using var f = new Folder();
        var secret = Path.Combine(f.Base, "Private", "taxes.pdf");
        Directory.CreateDirectory(Path.GetDirectoryName(secret)!);
        File.WriteAllText(secret, "x");
        Assert.Equal(0, Undo.Reverse([new(OpKind.Move, f.P("taxes.pdf"), secret)], f.Root, f.Bin).Restored);
        Assert.Equal(0, Undo.Reverse([new(OpKind.Bin, f.P("taxes.pdf"), secret)], f.Root, f.Bin).Restored);
        Assert.Equal(0, Undo.Reverse([new(OpKind.Move, secret, f.Put("a.txt"))], f.Root, f.Bin).Restored);
        Assert.True(File.Exists(secret) && f.Has("a.txt"));
    }

    [Fact]
    public void UndoLeavesAFolderThatGotAFile()
    {
        using var f = new Folder();
        f.Put("Images/arrived-later.png"); f.Put("Video/desktop.ini");
        Undo.Reverse([new(OpKind.MakeFolder, f.P("Images")), new(OpKind.MakeFolder, f.P("Video"))], f.Root, f.Bin);
        Assert.True(f.Has("Images/arrived-later.png"));
        // only Explorer's own file was in it
        Assert.False(Directory.Exists(f.P("Video")));
    }

    [Fact]
    public void ProblemsInPlainWords()
    {
        var log = new List<string>();
        FileProblem.Log = l => { lock (log) log.Add(l); };
        var open = new IOException("used by another process", unchecked((int)0x80070020));
        Assert.Equal("budget.xlsx is open in another app. Close it there, then tidy again.", FileProblem.Plain(open, "budget.xlsx", FileProblem.Doing.Moving, "Spreadsheets"));
        Assert.Contains("Recycle Bin", FileProblem.Plain(new UnauthorizedAccessException(), "a.pdf", FileProblem.Doing.Binning));
        Assert.StartsWith("a.pdf wasn’t there", FileProblem.Plain(new FileNotFoundException(), "a.pdf", FileProblem.Doing.Binning));
        lock (log) Assert.Contains(log, l => l.Contains("0x80070020"));
        FileProblem.Log = null;
    }
}

public class HistoryTests
{
    [Fact]
    public void SurvivesARestart()
    {
        using var f = new Folder();
        var h = new History(f.Base) { Keep = 3 };
        for (var i = 0; i < 5; i++) h.Add(new(RunKind.Cleanup, $"run {i}", f.Root, [new(OpKind.Move, "a", "b", 12)]));
        h.MarkUndone(h.Runs[1].Id);
        var again = new History(f.Base).Runs;
        Assert.Equal(["run 4", "run 3", "run 2"], again.Select(r => r.Title));
        Assert.Equal([false, true, false], again.Select(r => r.Undone));
        Assert.Equal(new Operation(OpKind.Move, "a", "b", 12), again[0].Ops[0]);
    }

    [Fact]
    public void ADamagedLogIsKeptAside()
    {
        using var f = new Folder();
        File.WriteAllText(Path.Combine(f.Base, "history.json"), "{ not json");
        Assert.Empty(new History(f.Base).Runs);
        Assert.Single(Directory.GetFiles(f.Base, "history-unreadable-*.json"));
    }
}
