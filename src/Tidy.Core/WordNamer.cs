using System.Text.RegularExpressions;

namespace Tidy.Core;

/// Names a file from the words in it. No model and nothing online: every word in a name is one the file
/// itself says. When the words don't make clear what it is, the file keeps its name.
public static partial class WordNamer
{
    /// Menus, tabs and buttons that are on screen in every screenshot of an app.
    static readonly HashSet<string> Chrome = Rules.Set(
        "file edit view go run terminal help home insert layout references review window tools selection search type here url address bar tab tabs new open save close back forward " +
        "refresh reload settings menu share sign log out login account profile cancel ok apply next previous edge chrome firefox bookmarks favorites extensions more");

    static List<string> Words(string s) => [.. s.Split([.. s.Where(c => !char.IsLetterOrDigit(c) && c is not ('\'' or '’')).Distinct()], StringSplitOptions.RemoveEmptyEntries)
        .Select(w => w.Trim('\'', '’')).Where(w => w.Length >= 2 && w.Any(char.IsLetter))];

    /// The biggest line that says something, then the next if that's only one word:
    /// "Weekly sync summary" -> "weekly-sync-summary".
    public static string? Screenshot(IReadOnlyList<TextLine> lines)
    {
        var said = lines.Select(l => (Line: l, Words: Words(NameRules.Redact(l.Text))))
            .Where(l => l.Words.Any(w => w.Length >= 3) && !l.Words.All(Chrome.Contains))
            .OrderByDescending(l => Math.Round(l.Line.Height, 3)).ThenBy(l => l.Line.Top).ToList();
        if (said.Count == 0) return null;
        var picked = new List<string>();
        foreach (var l in said.Take(3))
        {
            picked.AddRange(l.Words.Take(5));
            if (NameRules.Clean(string.Join(' ', picked), maxWords: 5) is { } s && s.Contains('-')) break;
        }
        return NameRules.Clean(string.Join(' ', picked), maxWords: 5) is { } name ? ScreenshotNames.Slug(name) : null;
    }

    /// What a paper is, by the words it uses for itself. The longer, surer phrases first.
    static readonly (string Says, string Name)[] Kinds =
    [
        ("boarding pass", "boarding-pass"), ("purchase order", "purchase-order"), ("order confirmation", "order-confirmation"), ("booking confirmation", "booking-confirmation"),
        ("lease renewal", "lease-renewal"), ("lease agreement", "lease-agreement"), ("rental agreement", "rental-agreement"), ("residential lease", "lease"),
        ("non-disclosure agreement", "nda"), ("nondisclosure agreement", "nda"), ("employment agreement", "employment-agreement"), ("service agreement", "service-agreement"),
        ("pay stub", "pay-stub"), ("earnings statement", "pay-stub"), ("payslip", "payslip"), ("tax return", "tax-return"), ("insurance policy", "insurance-policy"),
        ("invoice", "invoice"), ("receipt", "receipt"), ("statement", "statement"), ("quotation", "quote"), ("estimate", "estimate"), ("itinerary", "itinerary"),
        ("transcript", "transcript"), ("syllabus", "syllabus"), ("warranty", "warranty"), ("certificate", "certificate"),
    ];

    [GeneratedRegex(@"(?<!\w)([A-Z0-9][\w&’'.-]*(?: (?:&|[A-Z0-9][\w&’'.-]*)){0,3}),? (?:Inc|LLC|L\.L\.C|Ltd|Limited|Corp|Corporation|GmbH|PLC|LLP|Pty|B\.V)\b")] private static partial Regex Company();
    [GeneratedRegex(@"(bill(ed)?|ship(ped)?|sold|deliver(ed)?|prepared|issued) (to|for)|customer|client|tenant|attn|recipient", RegexOptions.IgnoreCase)] private static partial Regex Addressee();
    [GeneratedRegex(@"\b(?:invoice|receipt|order|confirmation|reference|quote|estimate|po)\s*(?:number|no\.?|num\.?|id|ref\.?)?\s*[:#]*\s*#?\s*(?!(?:19|20)\d\d-\d\d-\d\d)([A-Z]{0,5}-?\d[\dA-Z]*(?:-[\dA-Z]+)?)\b", RegexOptions.IgnoreCase)] private static partial Regex PaperNumber();
    [GeneratedRegex(@"\b(Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\.? (?:\d{1,2}(?:st|nd|rd|th)?,? )?(20\d\d)\b", RegexOptions.IgnoreCase)] private static partial Regex MonthYear();
    [GeneratedRegex(@"\b\d{1,2}(?:st|nd|rd|th)? (Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\.?,? (20\d\d)\b", RegexOptions.IgnoreCase)] private static partial Regex DayMonthYear();
    [GeneratedRegex(@"\b(20\d\d)-(0[1-9]|1[0-2])-\d\d\b")] private static partial Regex IsoDate();

    /// "stripe-invoice-1043-nov-2026", "harbor-lane-lease-renewal", "q3-board-deck". null to keep the name.
    public static string? Download(DocContent c)
    {
        if (Paper(c) is { } paper) return paper;
        foreach (var t in new[] { c.Title, Heading(c) })
            if (t is not null && NameRules.Clean(t, maxWords: 6) is { } s && s.Split('-').Length >= 2 && !NameRules.NeedsName(s)) return s;
        return null;
    }

    static string? Paper(DocContent c)
    {
        // only near the top: an article can mention an invoice anywhere
        var top = string.Join("\n", c.Lines.Take(25).Select(l => l.Text));
        if (top.Length > 900) top = top[..900];
        var kind = Kinds.Select(k => (k.Name, At: Regex.Match(top, $@"\b{Regex.Escape(k.Says)}\b", RegexOptions.IgnoreCase))).FirstOrDefault(k => k.At.Success && IsLabel(top, k.At));
        if (kind.Name is null) return null;
        var parts = new List<string>();
        if (From(c) is { } who) parts.Add(who);
        parts.Add(kind.Name);
        var number = PaperNumber().Matches(c.Text).Select(m => m.Groups[1].Value).FirstOrDefault(n => n.Count(char.IsDigit) >= 3 && n.Length <= 14);
        if (number is not null) parts.Add(number);
        if (When(c.Text) is { } when) parts.Add(when);
        // "invoice" alone says no more than the old name did
        return parts.Count >= 2 ? NameRules.Clean(string.Join(' ', parts), maxWords: 8) : null;
    }

    /// The word is a label or a heading ("INVOICE", "Invoice number 1043"), not part of a sentence.
    static bool IsLabel(string text, Match m)
    {
        var start = text.LastIndexOf('\n', Math.Max(0, m.Index - 1)) + 1;
        if (m.Index == 0) start = 0;
        var end = text.IndexOf('\n', m.Index);
        var line = text[start..(end < 0 ? text.Length : end)];
        return Words(line).Count <= 9 && !line.TrimEnd().EndsWith('.');
    }

    /// Who it's from: the site it was downloaded from when the file names it too, or the first company
    /// that isn't the one it's addressed to.
    static string? From(DocContent c)
    {
        if (c.Site is { } site)
        {
            var labels = site.Split('.');
            var name = labels.Length >= 2 ? labels[^2] : site;
            if (name.Length > 3 && Regex.IsMatch(c.Text, $@"\b{Regex.Escape(name)}", RegexOptions.IgnoreCase)) return name;
        }
        for (var i = 0; i < c.Lines.Count; i++)
        {
            if (Addressee().IsMatch(c.Lines[i].Text) || (i > 0 && Addressee().IsMatch(c.Lines[i - 1].Text) && c.Lines[i - 1].Text.Length < 24)) continue;
            if (Company().Match(c.Lines[i].Text) is { Success: true } m) return string.Join(' ', Words(m.Groups[1].Value).Take(3));
        }
        return null;
    }

    static string? When(string text)
    {
        if (MonthYear().Match(text) is { Success: true } m) return $"{m.Groups[1].Value} {m.Groups[2].Value}";
        if (DayMonthYear().Match(text) is { Success: true } d) return $"{d.Groups[1].Value} {d.Groups[2].Value}";
        if (IsoDate().Match(text) is { Success: true } i) return $"{"jan feb mar apr may jun jul aug sep oct nov dec".Split(' ')[int.Parse(i.Groups[2].Value) - 1]} {i.Groups[1].Value}";
        return null;
    }

    /// The biggest line on the page, or the first one that reads like a heading and not a sentence.
    static string? Heading(DocContent c)
    {
        static bool Reads(TextLine l) => Words(l.Text).Count is >= 2 and <= 9 && !l.Text.TrimEnd().EndsWith('.') && !l.Text.Contains("://");
        var sized = c.Lines.Where(l => l.Height > 0 && Reads(l)).OrderByDescending(l => Math.Round(l.Height, 3)).ThenBy(l => l.Top).FirstOrDefault();
        return (sized ?? c.Lines.Take(3).FirstOrDefault(l => l.Height == 0 && Reads(l)))?.Text;
    }
}
