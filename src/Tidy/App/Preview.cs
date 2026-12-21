#if PREVIEW
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tidy.Core;
using Tidy.Platform;
using Tidy.UI;

namespace Tidy.App;

/// Draws every screen to pictures on a made-up PC, and clicks through them, on any computer:
///   dotnet run -f net10.0 -- <folder for the pictures> [light | dark | store]
static class Preview
{
    sealed class NoPages : IPageReader
    {
        public Task<IReadOnlyList<TextLine>?> ReadImage(string path) => Task.FromResult<IReadOnlyList<TextLine>?>(null);
        public Task<IReadOnlyList<TextLine>?> ReadPdf(string path) => Task.FromResult<IReadOnlyList<TextLine>?>(null);
    }

    static string _out = "";
    static int _failed;

    public static int Run(string[] args)
    {
        if (args.Length == 0) { Console.WriteLine("Say where the pictures go."); return 2; }
        _out = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(_out);
        AppBuilder.Configure<TidyApplication>().UseSkia().WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
        var all = args.ElementAtOrDefault(1) == "store" ? StorePictures.All(_out) : All(args.ElementAtOrDefault(1) switch { "light" => [ThemeVariant.Light], "dark" => [ThemeVariant.Dark], _ => [ThemeVariant.Light, ThemeVariant.Dark] });
        while (!all.IsCompleted) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(5); }
        all.GetAwaiter().GetResult();
        Console.WriteLine(_failed == 0 ? "All good" : $"{_failed} failed");
        return _failed == 0 ? 0 : 1;
    }

    static void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) _failed++; }

    internal static AppState Pc(string name, bool welcomed = true)
    {
        var pc = Path.Combine(Path.GetTempPath(), "tidy-preview", name);
        if (Directory.Exists(pc)) Directory.Delete(pc, recursive: true);
        var places = new Places(Path.Combine(pc, "Desktop"), Path.Combine(pc, "Downloads"), Path.Combine(pc, "Pictures", "Screenshots"), Path.Combine(pc, "Support"));
        foreach (var d in new[] { places.Desktop, places.Downloads, places.Screenshots, places.Support }) Directory.CreateDirectory(d);
        if (welcomed) (new Settings { Welcomed = true }).Save(places.Support);
        Demo.Fill(places);
        var apps = new AppIndex([new("Obsidian", "Obsidian", "1.7.7"), new("Zoom Workplace", "Zoom", "6.2"), new("Mozilla Firefox (x64 en-US)", "Mozilla", "133.0")]);
        return AppState.Current = new(places, new FolderBin(Path.Combine(pc, "Bin")), new NoPages(), () => apps);
    }

    /// The made-up PC's folders, written the way Windows writes them.
    public static string AsOnWindows(string path)
    {
        var pc = Path.Combine(Path.GetTempPath(), "tidy-preview");
        var rest = Path.GetRelativePath(pc, path).Split(Path.DirectorySeparatorChar).Skip(1);
        return @"C:\Users\Dana\" + string.Join('\\', rest);
    }

    static async Task Shot(Window w, string name)
    {
        w.SetRenderScaling(2);
        for (var i = 0; i < 12; i++) { await Task.Delay(20); Dispatcher.UIThread.RunJobs(); }
        // a file's own name may be too long for its row; nothing Tidy says may be
        var cut = w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !t.Classes.Contains("file") && t.TextLayout.TextLines.Any(l => l.HasCollapsed)).Select(t => t.Text).ToList();
        Check($"{name}: no words cut off{(cut.Count > 0 ? ": " + string.Join(" | ", cut) : "")}", cut.Count == 0);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        w.CaptureRenderedFrame()?.Save(Path.Combine(_out, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }

    internal static T Find<T>(Visual root, Func<T, bool> which) where T : Visual => root.GetVisualDescendants().OfType<T>().First(which);
    static CheckBox Box(Visual root, string file) => Find<CheckBox>(root, b => Avalonia.Automation.AutomationProperties.GetName(b) == file);
    static bool Says(Visual root, string text) => root.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text?.Contains(text) == true);
    internal static Button Named(Visual root, string text) => Find<Button>(root, b => b.IsEffectivelyVisible && (b.Content as string == text || b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text)));

    /// A real click with the pointer in the middle of a control, so anything covering it shows up.
    internal static async Task Click(Window w, Visual c)
    {
        await Task.Delay(30); Dispatcher.UIThread.RunJobs();
        var p = c.TranslatePoint(new(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;
        w.MouseMove(p); w.MouseDown(p, MouseButton.Left); w.MouseUp(p, MouseButton.Left);
        w.MouseMove(new(1, 1));
        await Task.Delay(30); Dispatcher.UIThread.RunJobs();
    }

    internal static FolderPage Page(Window w) => Find<FolderPage>(w, _ => true);
    /// The page's work is done and its new screen is drawn, however slow this computer is.
    internal static async Task Settled(Window w) { await Page(w).Work; await Task.Delay(30); Dispatcher.UIThread.RunJobs(); }

    static async Task All(ThemeVariant[] themes)
    {
        foreach (var theme in themes)
        {
            var t = theme == ThemeVariant.Light ? "light" : "dark";
            Application.Current!.RequestedThemeVariant = theme;

            var s = Pc("welcome-" + t, welcomed: false);
            var w = new MainWindow(s);
            w.Show();
            await Shot(w, $"{t}-1-welcome");
            Check("nothing is switched on to start with", !s.Settings.AnythingAutomatic);
            await Click(w, Named(w, "Look at Downloads"));
            Check("the welcome leads to Downloads", s.Settings.Welcomed && w.GetVisualDescendants().OfType<FolderPage>().Any());
            w.Close();

            s = Pc("main-" + t);
            var before = Snapshot(s.Places.Downloads);
            w = new MainWindow(s);
            w.Show();
            await Settled(w);
            await Shot(w, $"{t}-2-downloads");
            await Click(w, Named(w, "Documents"));
            await Shot(w, $"{t}-3-documents");
            // untick by clicking the row, not the box
            var row = Find<TextBlock>(w, x => x.Text == "Harbor Studio lease.pdf");
            await Click(w, row);
            Check("unticking a file changes the count", Says(w, "7 of 8"));
            await Click(w, Named(w, "Recycle Bin"));
            await Click(w, Find<TextBlock>(w, x => x.Text == "Obsidian-1.7.7.exe"));
            // the box itself counts once, not twice, and a file kept from the bin gets a folder to go to
            var stopped = "Unconfirmed 88213.crdownload";
            Check("a folder with nothing going to it is hidden", !Says(w, "Other"));
            await Click(w, Box(w, stopped));
            Check("unchecking with the box works too", Says(w, "4 of 6"));
            Check("a file kept from the bin gets its folder", Says(w, "Other") && Says(w, "21 files to sort"));
            await Click(w, Box(w, stopped));
            Check("checking it again puts it back", Says(w, "5 of 6") && !Says(w, "Other"));

            await Click(w, Named(w, "Tidy Downloads"));
            await Settled(w);
            await Shot(w, $"{t}-4-done");
            var d = s.Places.Downloads;
            Check("it says Downloads are tidy", Says(w, "Downloads are tidy") && !Says(w, "Downloads is"));
            Check("and one folder is tidy", s.Places.IsTidy(s.Places.Desktop) == "Desktop is tidy" && s.Places.IsTidy("/x/Taxes") == "This folder is tidy");
            Check("files went into folders", File.Exists(Path.Combine(d, "Documents", "resume.pdf")) && File.Exists(Path.Combine(d, "Images", "cat-on-windowsill.jpg")));
            Check("the unticked file stayed", File.Exists(Path.Combine(d, "Harbor Studio lease.pdf")));
            Check("the kept installer was filed, not binned", File.Exists(Path.Combine(d, "Installers", "Obsidian-1.7.7.exe")));
            Check("the shortcut stayed", File.Exists(Path.Combine(d, "Steam.lnk")));
            await Click(w, Named(w, "Recent"));
            await Shot(w, $"{t}-5-recent");
            await Click(w, Named(w, "Undo"));
            for (var i = 0; i < 100 && !Says(w, "Undone"); i++) await Task.Delay(20);
            Check("Undo puts everything back exactly", before.SequenceEqual(Snapshot(d)));
            Check("Recent says it was undone", Says(w, "Undone"));

            await Click(w, Named(w, "Settings"));
            await Shot(w, $"{t}-6-settings");
            await Click(w, Find<ToggleSwitch>(w, _ => true));
            Check("a switch is saved", Settings.Load(s.Places.Support).NameScreenshots);
            s.Change(s.Settings with { NameScreenshots = false });

            await Click(w, Named(w, "Desktop"));
            await Settled(w);
            await Shot(w, $"{t}-7-desktop");
            (w.Width, w.Height) = (w.MinWidth, w.MinHeight);
            await Click(w, Named(w, "Downloads"));
            await Settled(w);
            await Shot(w, $"{t}-8-smallest");
            w.Close();

            // a 13 inch laptop at 150%, the least room anyone has
            w = new MainWindow(s);
            w.Fit(new(911, 480));
            w.Show();
            await Settled(w);
            await Shot(w, $"{t}-8b-laptop");
            Check("fits a small laptop", w.Width <= 911 && w.Height + 32 <= 480);
            Check("and its list still shows three whole rows", Find<WholeRows>(w, _ => true) is { } l && l.Bounds.Height >= 49 + 3 * WholeRows.RowHeight);
            Find<PilesAndList>(w, _ => true).Child!.SetValue(ScrollViewer.OffsetProperty, new(0, 9999));
            await Shot(w, $"{t}-8c-laptop-scrolled");
            w.Close();

            // the page's own Undo, then looking at the same folder again and again
            w = new MainWindow(s);
            w.Show();
            await Settled(w);
            before = Snapshot(d);
            await Click(w, Named(w, "Tidy Downloads"));
            await Settled(w);
            await Click(w, Named(w, "Undo"));
            await Settled(w);
            Check("Undo on the page puts everything back too", before.SequenceEqual(Snapshot(d)));
            Check("and shows the files again", Says(w, "20 files to sort") && Says(w, "Obsidian-1.7.7.exe") && !Says(w, "Looking") && !Says(w, "are tidy"));
            for (var i = 0; i < 2; i++) { await Click(w, Named(w, "Downloads")); await Settled(w); }
            Check("so does clicking Downloads again", Says(w, "20 files to sort") && Says(w, "Obsidian-1.7.7.exe") && !Says(w, "Looking"));
            await Shot(w, $"{t}-8d-looked-again");
            w.Close();
            Check("nothing went wrong behind the scenes", !File.Exists(Path.Combine(s.Places.Support, "problems.log")));

            // an empty folder, one with a problem, and the notes in the corner
            s = Pc("empty-" + t);
            foreach (var f in Directory.GetFiles(s.Places.Downloads)) File.Delete(f);
            w = new MainWindow(s);
            w.Show();
            await Settled(w);
            await Shot(w, $"{t}-9-empty");
            w.Close();

            var shot = Path.Combine(s.Places.Screenshots, "weekly-sync-summary 2026-12-20 094122.png");
            File.Copy(Path.Combine(_out, $"{t}-2-downloads.png"), shot, overwrite: true);
            var run = new Run(RunKind.ScreenshotName, "x", s.Places.Screenshots, [new(OpKind.Rename, Path.Combine(s.Places.Screenshots, "Screenshot 2026-12-20 094122.png"), shot)]);
            s.History.Add(run with { Title = "Screenshot 2026-12-20 094122.png → weekly-sync-summary 2026-12-20 094122.png" });
            var n = new NoticeWindow(s, new(Path.GetFileNameWithoutExtension(shot), run, shot, "Was Screenshot 2026-12-20 094122"));
            n.Show();
            await Shot(n, $"{t}-note-1-named");
            await Click(n, Named(n, "Name it myself"));
            await Shot(n, $"{t}-note-2-naming");
            n.KeyTextInput("Team sync notes");
            await Click(n, Named(n, "Save"));
            for (var i = 0; i < 100 && !Says(n, "Named by you"); i++) await Task.Delay(20);
            Check("your own name is kept", File.Exists(Path.Combine(s.Places.Screenshots, "Team sync notes.png")));
            n.Close();

            // undoing the first of two names, and a file that isn't there anymore
            w = new MainWindow(s);
            w.Show();
            await Click(w, Named(w, "Recent"));
            Button Last() => w.GetVisualDescendants().OfType<Button>().Last(b => b.Content is "Undo");
            await Click(w, Last());
            for (var i = 0; i < 100 && !Says(w, "Undone"); i++) await Task.Delay(20);
            Check("undoing the first name brings the first file back", File.Exists(run.Ops[0].From) && !File.Exists(Path.Combine(s.Places.Screenshots, "Team sync notes.png")));
            Check("and both names say Undone", s.History.Runs.All(r => r.Undone));
            s.History.Add(new(RunKind.AutoSort, "Harbor Studio lease.pdf → Documents", s.Places.Downloads, [new(OpKind.Move, Path.Combine(s.Places.Downloads, "Harbor Studio lease.pdf"), Path.Combine(s.Places.Downloads, "Documents", "Harbor Studio lease.pdf"))]));
            for (var i = 0; i < 100 && !Says(w, "Harbor Studio"); i++) await Task.Delay(20);
            await Click(w, Last());
            for (var i = 0; i < 100 && !Says(w, "since"); i++) await Task.Delay(20);
            Check("an Undo that can't happen says why", Says(w, "Harbor Studio lease.pdf was moved or renamed since, so it stays where it is"));
            await Shot(w, $"{t}-9b-recent-why");
            w.Close();
            n = new NoticeWindow(s, new("Tidied Downloads · 34 sorted · 5 duplicates to the Recycle Bin", run));
            n.Show();
            await Shot(n, $"{t}-note-3-tidied");
            n.Close();
            n = new NoticeWindow(s, new(s.Places.IsTidy(s.Places.Downloads, "already tidy")));
            n.Show();
            await Shot(n, $"{t}-note-4-already");
            n.Close();
        }
    }

    static List<string> Snapshot(string dir) => [.. Directory.EnumerateFileSystemEntries(dir, "*", SearchOption.AllDirectories).Select(p => $"{Path.GetRelativePath(dir, p)} {(File.Exists(p) ? new FileInfo(p).Length : -1)}").Order()];
}

/// A made-up PC with the kind of Downloads and Desktop people really have.
static class Demo
{
    static void Put(string dir, string name, double mb, int daysAgo, string? body = null)
    {
        var p = Path.Combine(dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        using (var s = File.Create(p))
        {
            s.Write(System.Text.Encoding.UTF8.GetBytes(body ?? name));
            // takes no room on the disk, however big it says it is
            s.SetLength(Math.Max(s.Length, (long)(mb * 1024 * 1024)));
        }
        var d = DateTime.Now.AddDays(-daysAgo).AddHours(-2);
        File.SetCreationTime(p, d);
        File.SetLastWriteTime(p, d);
    }

    public static void Fill(Places p)
    {
        var d = p.Downloads;
        Put(d, "resume.pdf", .18, 4); Put(d, "resume (1).pdf", .18, 3, "resume.pdf");
        Put(d, "Harbor Studio lease.pdf", 1.4, 21); Put(d, "boarding-pass-jfk.pdf", .3, 9); Put(d, "Stripe invoice 1043.pdf", .09, 12);
        Put(d, "Stripe invoice 1043 (1).pdf", .09, 12, "Stripe invoice 1043.pdf");
        Put(d, "W-9 signed.pdf", .22, 30); Put(d, "IKEA Malm manual.pdf", 5.8, 44); Put(d, "meeting notes.docx", .04, 2); Put(d, "recipe ideas.txt", .01, 15);
        Put(d, "Q4 budget.xlsx", .6, 6); Put(d, "guest list.csv", .02, 17); Put(d, "Q3 board deck.pptx", 18.2, 8);
        Put(d, "cat-on-windowsill.jpg", 3.4, 5); Put(d, "headshot.png", 2.2, 11); Put(d, "logo-final.svg", .02, 13); Put(d, "beach-sunset.heic", 2.9, 26);
        Put(d, "birthday-toast.mp4", 214, 19); Put(d, "podcast-ep-12.mp3", 48, 7);
        Put(d, "Photos from Dana.zip", 312, 10); Put(d, "Photos from Dana/IMG_0412.jpg", 3, 10); Put(d, "Brand assets.zip", 27, 14);
        Put(d, "Obsidian-1.7.7.exe", 241, 16); Put(d, "Firefox Setup 133.0.exe", 66, 25); Put(d, "SteamSetup.exe", 2.3, 33);
        Put(d, "Unconfirmed 88213.crdownload", 96, 20); Put(d, "Inter.ttf", .8, 22); Put(d, "Steam.lnk", .002, 33);
        var k = p.Desktop;
        Put(k, "Screenshot 2026-12-14 101533.png", 1.1, 6); Put(k, "Screenshot 2026-12-16 164210.png", .7, 4); Put(k, "Screen Recording 2026-12-15 120904.mp4", 38, 5);
        Put(k, "to do.txt", .001, 3); Put(k, "Holiday cards.xlsx", .05, 8); Put(k, "Chrome.lnk", .002, 90); Put(k, "Projects/readme.txt", .001, 60);
    }
}
#endif
