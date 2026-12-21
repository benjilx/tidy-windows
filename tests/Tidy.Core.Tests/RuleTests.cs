using Tidy.Core;

namespace Tidy.Core.Tests;

public class RuleTests
{
    [Theory]
    [InlineData("Lumen-4.2", "lumen")]
    [InlineData("Obsidian-1.7.7", "obsidian")]
    [InlineData("ChromeSetup", "chrome")]
    [InlineData("DiscordSetup", "discord")]
    [InlineData("Firefox Setup 133.0", "firefox")]
    [InlineData("vlc-3.0.21-win64", "vlc")]
    [InlineData("python-3.13.1-amd64", "python")]
    [InlineData("Git-2.47.1-64-bit", "git")]
    [InlineData("VSCodeUserSetup-x64-1.95.3", "vscode")]
    [InlineData("Install Paperline", "paperline")]
    [InlineData("Setup-4.2.1", null)]
    [InlineData("setup", null)]
    [InlineData("ab-1.0", null)]
    [InlineData("Lumen-4.2-invoice", null)]
    public void InstallerKeys(string stem, string? key) => Assert.Equal(key, Rules.InstallerKey(stem));

    [Fact]
    public void FindsTheInstalledApp()
    {
        var apps = new AppIndex([new("Mozilla Firefox (x64 en-US)", "Mozilla", "133.0"), new("Google Chrome", "Google LLC", "131.0.6778"),
            new("Microsoft Visual Studio Code (User)", "Microsoft Corporation", "1.95.3"), new("7-Zip 24.08 (x64)", "Igor Pavlov", "24.08"),
            new("Obsidian", "Obsidian", "1.7.5"), new("Python 3.13.1 (64-bit)", "Python Software Foundation", "3.13.1150.0")]);
        Assert.Equal("Mozilla Firefox (x64 en-US)", apps.For("Firefox Setup 133.0")?.Name);
        Assert.Equal("Google Chrome", apps.For("ChromeSetup")?.Name);
        Assert.Equal("Microsoft Visual Studio Code (User)", apps.For("VSCodeUserSetup-x64-1.95.3")?.Name);
        Assert.Equal("Python 3.13.1 (64-bit)", apps.For("python-3.13.1-amd64")?.Name);
        // newer than what's installed: you may not have run it yet
        Assert.Null(apps.For("Obsidian-1.7.7"));
        Assert.NotNull(apps.For("Obsidian-1.7.5"));
        Assert.Null(apps.For("Lumen-4.2"));
    }

    [Theory]
    [InlineData("lease-renewal (1)", "lease-renewal")]
    [InlineData("Report - Copy", "Report")]
    [InlineData("Report - Copy (2)", "Report")]
    [InlineData("Report copy 2", "Report")]
    [InlineData("invoice-0921", "invoice-0921")]
    public void CopyEndings(string stem, string bare)
    {
        Assert.Equal(bare, Rules.BaseStem(stem));
        Assert.Equal(stem != bare, Rules.HasCopySuffix(stem));
    }

    [Theory]
    [InlineData("Screenshot 2026-12-20 094122.png", Category.Screenshots)]
    [InlineData("Screenshot (12).png", Category.Screenshots)]
    [InlineData("Capture d'écran 2026-12-20 094122.png", Category.Screenshots)]
    [InlineData("Screenshot 2026-11-28 at 9.41.12 AM.png", Category.Screenshots)]
    [InlineData("Screen Recording 2026-12-20 094122.mp4", Category.ScreenRecordings)]
    [InlineData("trailer.mov", Category.Video)]
    [InlineData("photo.PNG", Category.Images)]
    [InlineData("snippet.png", Category.Images)]
    [InlineData("setup.exe", Category.Installers)]
    [InlineData("budget.xlsx", Category.Spreadsheets)]
    [InlineData("deck.pptx", Category.Presentations)]
    [InlineData("backup.ps1", Category.Code)]
    [InlineData("thing.xyz", Category.Other)]
    [InlineData("no-extension", Category.Other)]
    public void Folders(string name, Category folder) => Assert.Equal(folder, Rules.CategoryOf(name, Rules.SplitExt(name).Ext));

    [Theory]
    [InlineData("Chrome.lnk")]
    [InlineData("YouTube.url")]
    [InlineData("engine.dll")]
    public void ShortcutsStay(string name) => Assert.Null(Rules.CategoryOf(name, Rules.SplitExt(name).Ext));

    [Fact]
    public void ExplorerUnits()
    {
        Assert.Equal("512 bytes", Fmt.Bytes(512));
        Assert.Equal("1 KB", Fmt.Bytes(1024));
        Assert.Equal("2.35 MB", Fmt.Bytes((long)(2.359 * 1024 * 1024)));
        Assert.Equal("12.4 GB", Fmt.Bytes((long)(12.45 * 1024 * 1024 * 1024)));
        Assert.Equal("0.97 GB", Fmt.Bytes(1000L << 20));
        Assert.Equal("12 duplicates and 1 other file", Fmt.BinCount(13, 12));
        Assert.Equal("1 duplicate", Fmt.BinCount(1, 1));
        Assert.Equal("3 files", Fmt.BinCount(3, 0));
        var now = new DateTime(2026, 12, 20, 15, 0, 0);
        Assert.Equal("Just now", Fmt.Ago(now.AddSeconds(-20), now));
        Assert.Equal("1 minute ago", Fmt.Ago(now.AddMinutes(-1), now));
        Assert.Equal("3 hours ago", Fmt.Ago(now.AddHours(-3), now));
        Assert.Equal("Yesterday", Fmt.Ago(now.AddHours(-20), now));
        Assert.Equal("Dec 3", Fmt.Ago(new(2026, 12, 3), now));
    }
}

public class NameTests
{
    [Theory]
    [InlineData("IMG_2775.PNG")]
    [InlineData("document (3).pdf")]
    [InlineData("download.pdf")]
    [InlineData("unnamed.jpg")]
    [InlineData("Untitled design (4).png")]
    [InlineData("1732893456789.pdf")]
    [InlineData("a8f3e9c2b1d4e5f6.pdf")]
    [InlineData("WhatsApp Image 2026-11-29 at 14.02.11.jpeg")]
    [InlineData("PXL_20261129_140211123.jpg")]
    [InlineData("Statement_2026-10.pdf")]
    [InlineData("invoice.pdf")]
    [InlineData("scan0001.pdf")]
    [InlineData("f_3a9c1e77b2.pdf")]
    [InlineData("receipt-2391-1782.pdf")]
    [InlineData("file - Copy (2).docx")]
    [InlineData("file copy 2.docx")]
    public void JunkNamesGetReplaced(string n) => Assert.True(NameRules.NeedsName(n));

    [Theory]
    [InlineData("Figma-124.3.exe")]
    [InlineData("lease-renewal.pdf")]
    [InlineData("Q3 Board Deck.pptx")]
    [InlineData("2026 Taxes.pdf")]
    [InlineData("resume.pdf")]
    [InlineData("Invoice_Acme_Nov.pdf")]
    [InlineData("ChatGPT Image Nov 29.png")]
    [InlineData("boarding pass JFK.pdf")]
    [InlineData("Q4 report.pdf")]
    [InlineData("W2 2026.pdf")]
    [InlineData("Fonts.zip")]
    [InlineData("請求書.pdf")]
    public void GoodNamesStay(string n) => Assert.False(NameRules.NeedsName(n));

    [Theory]
    [InlineData("Stripe Invoice #1043 – Nov 2026", "stripe-invoice-1043-nov-2026")]
    [InlineData("quicktime-player-quick-time", "quicktime-player")]
    [InlineData("calendar-29", "calendar")]
    [InlineData("permission-trigger-dy", "permission-trigger")]
    [InlineData("\"the-q3-board-deck.pdf\"", "q3-board-deck")]
    [InlineData("Café Straße", "cafe-strasse")]
    [InlineData("29", null)]
    public void Cleaning(string raw, string? name) => Assert.Equal(name, NameRules.Clean(raw));

    [Fact]
    public void InventedWordsAreDropped()
    {
        const string text = "Stripe, Inc. Invoice number 1043. Date of issue November 3, 2026. Amount due $240.00";
        Assert.Equal("stripe-invoice-1043-nov-2026", NameRules.Grounded("stripe-invoice-1043-nov-2026", text));
        Assert.Equal("stripe-invoice", NameRules.Grounded("acme-stripe-invoice-dec", text));
        Assert.Null(NameRules.Grounded("acme-contract", text));
    }

    [Theory]
    [InlineData("Q3 Board Deck", "Screenshot 2026-12-20 094122.png", "Q3 Board Deck.png")]
    [InlineData("  lease v2.pdf ", "download (2).pdf", "lease v2.pdf")]
    [InlineData("a/b: c?", "x.png", "a-b- c-.png")]
    [InlineData("ends in dots...", "x.png", "ends in dots.png")]
    [InlineData("   ", "x.png", null)]
    [InlineData(".hidden", "x.png", null)]
    [InlineData("CON", "x.png", null)]
    [InlineData("nul", "x.txt", null)]
    public void YourOwnName(string typed, string original, string? name) => Assert.Equal(name, NameRules.ManualFileName(typed, original));

    [Fact]
    public void ScreenshotsKeepTheTimeWindowsWrote()
    {
        Assert.Equal("weekly-sync 2026-12-20 094122.png", ScreenshotNames.FileName("Screenshot 2026-12-20 094122.png", "weekly-sync", null));
        // no time in "Screenshot (12)": the file's own
        Assert.Equal("weekly-sync 2026-12-20 160503.png", ScreenshotNames.FileName("Screenshot (12).png", "weekly-sync", new(2026, 12, 20, 16, 5, 3)));
        // one from a Mac keeps the Mac's
        Assert.Equal("weekly-sync 2026-12-01 at 4.51.49\u202FPM.png", ScreenshotNames.FileName("Screenshot 2026-12-01 at 4.51.49\u202FPM.png", "weekly-sync", null));
        Assert.Equal(new DateTime(2026, 12, 20, 9, 41, 22), ScreenshotNames.CaptureDate("Screenshot 2026-12-20 094122.png"));
        Assert.Null(ScreenshotNames.CaptureDate("notes.png"));
        Assert.Equal(("weekly-sync", "2026-12-20 094122"), ScreenshotNames.Split("weekly-sync 2026-12-20 094122"));
        Assert.Equal(("weekly-sync", "2026-12-20"), ScreenshotNames.Split("weekly-sync 2026-12-20"));
        Assert.Equal(("Q3 Board Deck", null), ScreenshotNames.Split("Q3 Board Deck"));
    }

    [Theory]
    [InlineData("Boarding Pass – JFK", "boarding-pass-jfk")]
    [InlineData("screenshot-of-figma-pricing-page.png", "figma-pricing-page")]
    [InlineData("Café menu\nsecond line", "cafe-menu")]
    [InlineData("2026 stripe invoice 1043", "stripe-invoice-1043")]
    [InlineData("a", null)]
    public void Slugs(string raw, string? slug) => Assert.Equal(slug, ScreenshotNames.Slug(raw));
}
