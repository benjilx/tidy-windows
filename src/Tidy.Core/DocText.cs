using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Tidy.Core;

/// A line of text and how big and where it is on the page (0 to 1, from the top left).
public sealed record TextLine(string Text, double Height = 0, double Top = 0, double Left = 0);

/// Reads the words in a picture or on a PDF's first page. Windows does this itself, on the PC.
public interface IPageReader
{
    Task<IReadOnlyList<TextLine>?> ReadImage(string path);
    Task<IReadOnlyList<TextLine>?> ReadPdf(string path);
}

/// What a file says: its title, its lines, and the site it came from.
public sealed record DocContent(string? Title, IReadOnlyList<TextLine> Lines, string? Site)
{
    public string Text { get; } = string.Join("\n", Lines.Select(l => l.Text));
}

public static partial class DocText
{
    public static readonly HashSet<string> ImageExts = Rules.Set("png jpg jpeg jfif bmp gif tif tiff webp heic");
    static readonly HashSet<string> PlainExts = Rules.Set("txt md markdown csv tsv");
    static readonly HashSet<string> WebExts = Rules.Set("html htm");
    static readonly HashSet<string> OfficeExts = Rules.Set("docx docm pptx pptm xlsx xlsm");
    const int HeadBytes = 65_536, MaxXml = 2_000_000;

    /// Files Tidy can read well enough to name. Installers, zips, audio and video keep their names:
    /// what's inside can't say what they are, and their names usually already do.
    public static bool CanRead(string name)
    {
        var ext = Rules.SplitExt(name).Ext;
        return ext == "pdf" || ImageExts.Contains(ext) || PlainExts.Contains(ext) || WebExts.Contains(ext) || OfficeExts.Contains(ext);
    }

    public static async Task<DocContent?> Read(string path, IPageReader pages)
    {
        var ext = Rules.SplitExt(Path.GetFileName(path)).Ext;
        var site = Origin.Site(path);
        IReadOnlyList<TextLine>? lines;
        string? title = null;
        if (ext == "pdf") lines = await pages.ReadPdf(path);
        else if (ImageExts.Contains(ext)) lines = await pages.ReadImage(path);
        else if (OfficeExts.Contains(ext)) (title, lines) = Office(path, ext);
        else if (WebExts.Contains(ext)) (title, lines) = Web(Head(path));
        else if (PlainExts.Contains(ext)) lines = Split(Head(path));
        else return null;
        return lines is null ? null : new(Useful(title), [.. lines.Select(l => l with { Text = NameRules.Redact(l.Text).Trim() }).Where(l => l.Text.Length > 0)], site);
    }

    static string Head(string path)
    {
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var buf = new byte[HeadBytes];
        var n = s.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false);
        using var r = new StreamReader(new MemoryStream(buf, 0, n), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return r.ReadToEnd();
    }

    static List<TextLine> Split(string text, int max = 60) =>
        [.. text.Split('\n').Select(l => l.Trim().TrimStart('#', '*', '-', '>', ' ')).Where(l => l.Length > 0).Take(max).Select(l => new TextLine(l.Length > 300 ? l[..300] : l))];

    [GeneratedRegex(@"<title[^>]*>([^<]*)</title>", RegexOptions.IgnoreCase)] private static partial Regex TitleTag();
    [GeneratedRegex(@"<(script|style)[^>]*>.*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex ScriptTag();
    [GeneratedRegex(@"</?(p|div|h\d|li|tr|br|section|article|header)[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex BlockTag();
    [GeneratedRegex(@"<[^>]+>")] private static partial Regex AnyTag();

    /// A saved web page, read as text only. Its pictures and scripts are never loaded.
    static (string?, IReadOnlyList<TextLine>) Web(string html)
    {
        var title = TitleTag().Match(html) is { Success: true } m ? WebUtility.HtmlDecode(m.Groups[1].Value) : null;
        var body = AnyTag().Replace(BlockTag().Replace(ScriptTag().Replace(html, " "), "\n"), " ");
        return (title, Split(WebUtility.HtmlDecode(body)));
    }

    /// Word, PowerPoint and Excel files are zips of XML; only the first page's worth is read.
    static (string?, IReadOnlyList<TextLine>?) Office(string path, string ext)
    {
        try
        {
            using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var zip = new ZipArchive(s, ZipArchiveMode.Read);
            var title = Xml(zip, "docProps/core.xml", "title", "title").FirstOrDefault();
            var lines = ext[0] switch
            {
                'd' => Xml(zip, "word/document.xml", "p", "t"),
                'p' => Xml(zip, "ppt/slides/slide1.xml", "p", "t"),
                _ => Xml(zip, "xl/sharedStrings.xml", "si", "t"),
            };
            return (title, [.. lines.Take(60).Select(l => new TextLine(l.Length > 300 ? l[..300] : l))]);
        }
        catch (Exception e) when (e is InvalidDataException or XmlException) { return (null, null); }
    }

    /// The text inside each <block> of one part of the file.
    static List<string> Xml(ZipArchive zip, string part, string block, string text)
    {
        var found = new List<string>();
        if (zip.GetEntry(part) is not { } entry) return found;
        using var stream = entry.Open();
        // no outside references, and never more than 2 MB however big it says it is
        using var r = XmlReader.Create(stream, new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxXml, IgnoreWhitespace = false });
        var line = new StringBuilder();
        var inText = false;
        try
        {
            while (r.Read() && found.Count < 80)
            {
                if (r.NodeType == XmlNodeType.Element && r.LocalName == text && !r.IsEmptyElement) inText = true;
                else if (r.NodeType is XmlNodeType.Text or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace && inText) line.Append(r.Value);
                else if (r.NodeType == XmlNodeType.EndElement)
                {
                    if (r.LocalName == text) inText = false;
                    if (r.LocalName == block)
                    {
                        if (line.ToString().Trim() is { Length: > 0 } l) found.Add(l);
                        line.Clear();
                    }
                }
            }
        }
        catch (XmlException) when (found.Count > 0) { /* longer than Tidy reads: the start is enough */ }
        return found;
    }

    /// Titles like "Microsoft Word - Document1" or "untitled" say nothing.
    static string? Useful(string? title)
    {
        var s = title?.Trim();
        if (s is null || s.Length < 4 || s.StartsWith("Microsoft Word", StringComparison.OrdinalIgnoreCase)
            || s.Equals("PowerPoint Presentation", StringComparison.OrdinalIgnoreCase) || NameRules.NeedsName(s + ".pdf")) return null;
        return s;
    }
}

/// Where Windows says a download came from: its "mark of the web". Only the site is used, never the address.
public static class Origin
{
    static readonly string[] Prefixes = ["www.", "mail.", "drive.", "docs.", "dl.", "download.", "cdn.", "files.", "storage."];
    /// File hosts, mail and drives carry other people's files: they aren't who a file is from.
    static readonly string[] Hosts = ["googleusercontent.com", "amazonaws.com", "cloudfront.net", "dropboxusercontent.com", "box.com", "sharepoint.com", "slack-edge.com",
        "discordapp.net", "discordapp.com", "whatsapp.net", "icloud.com", "windows.net", "google.com", "gmail.com", "live.com", "outlook.com", "office.com", "office365.com", "yahoo.com",
        "proton.me", "dropbox.com", "wetransfer.com", "we.tl", "apple.com", "onedrive.com", "1drv.ms", "slack.com", "notion.so", "github.com", "githubusercontent.com"];

    public static string? Site(string path)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try { return SiteFrom(File.ReadAllText(path + ":Zone.Identifier")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException) { return null; }
    }

    /// "HostUrl=https://dashboard.stripe.com/..." -> "stripe.com"
    internal static string? SiteFrom(string mark)
    {
        foreach (var key in new[] { "ReferrerUrl=", "HostUrl=" })
        {
            var line = mark.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith(key, StringComparison.OrdinalIgnoreCase));
            if (line is null || !Uri.TryCreate(line[key.Length..], UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) continue;
            var h = u.Host.ToLowerInvariant();
            foreach (var p in Prefixes) if (h.StartsWith(p, StringComparison.Ordinal)) h = h[p.Length..];
            if (h.Length > 0 && !Hosts.Any(x => h == x || h.EndsWith("." + x, StringComparison.Ordinal))) return h;
        }
        return null;
    }
}
