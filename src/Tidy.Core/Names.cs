using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Tidy.Core;

/// How Tidy decides a name is worth replacing, and how words read from a file become an honest file
/// name. Accuracy over coverage: a good name is never touched, and a word the file doesn't back up
/// never makes it into a name.
public static partial class NameRules
{
    /// Words that say nothing about a file on their own ("IMG_2775", "document (3)", "download").
    static readonly HashSet<string> Generic = Rules.Set(
        "download downloads file files document documents doc docs untitled unnamed image images img photo photos pic pics picture scan scanned attachment " +
        "attachments export exported output print printout temp tmp new copy final draft pdf dsc dscn dscf pxl mvimg screenshot screen shot capture report " +
        "invoice receipt statement data sheet page form letter upload uploaded media video audio clip rec recording camera whatsapp signal telegram fullsizerender " +
        "edited generated default item record version ver rev blob share shared sample test image0 frame still snapshot noname none null undefined book presentation");

    /// Kinds of thing a file can be. These may stand in a name without the file spelling them out.
    internal static readonly HashSet<string> Describers = Rules.Set(
        "invoice receipt statement contract agreement lease renewal resume cv ticket tickets boarding pass itinerary booking reservation confirmation quote estimate " +
        "proposal report slides deck presentation spreadsheet budget form application letter certificate policy manual guide menu schedule timetable syllabus " +
        "transcript paystub payslip tax taxes return bill order shipping label photo logo diagram chart map poster flyer brochure catalog newsletter " +
        "article paper notes minutes agenda invite invitation card passport license warranty terms nda plan design mockup wireframe icon banner thumbnail " +
        "screenshot page website site settings calendar notification dialog chat message messages email inbox code terminal error dashboard pricing checkout " +
        "cart profile login signup onboarding editor preview graph table list recipe portrait selfie landscape sunset beach city street dog cat food drawing " +
        "sketch illustration wallpaper meme screenshots photos scan id w2 w9 summary overview draft signed cover brief spec specs roadmap timeline");

    static readonly Dictionary<string, string[]> Months = new()
    {
        ["jan"] = ["jan", "january"], ["feb"] = ["feb", "february"], ["mar"] = ["mar", "march"], ["apr"] = ["apr", "april"],
        ["may"] = ["may"], ["jun"] = ["jun", "june"], ["jul"] = ["jul", "july"], ["aug"] = ["aug", "august"],
        ["sep"] = ["sep", "sept", "september"], ["oct"] = ["oct", "october"], ["nov"] = ["nov", "november"], ["dec"] = ["dec", "december"],
    };

    /// Short words that still carry meaning in a file name.
    static readonly HashSet<string> KeepShort = Rules.Set("us uk eu ai ui ux tv pr hr id q1 q2 q3 q4 w2 w9 3d 4k ar vr ny la sf dc go ok cv os ip ev pc nyc");
    static readonly HashSet<string> Filler = Rules.Set("the a an of for and to in on at by with from your my");
    static readonly HashSet<string> NeverInNames = Rules.Set("file download downloaded copy final untitled screenshot png jpg pdf");

    [GeneratedRegex(@"\s*\(\d+\)$")] private static partial Regex Numbered();
    [GeneratedRegex(@"\s+(-\s+)?copy(\s+\(?\d+\)?)?$")] private static partial Regex Copied();

    // ---- is this name worth replacing?

    /// True when a download's name tells you nothing: camera and messenger names, numbers, random ids,
    /// "document (3)". Anything with a real word in it ("Figma-124.3", "lease renewal") is left alone.
    public static bool NeedsName(string fileName)
    {
        var stem = Rules.SplitExt(fileName).Stem.ToLowerInvariant();
        stem = Numbered().Replace(stem, "");
        stem = Copied().Replace(stem, "");
        if (stem.StartsWith("untitled", StringComparison.Ordinal)) return true;
        var compact = string.Concat(stem.Where(char.IsLetterOrDigit));
        if (compact.Length == 0 || IsRandomId(compact)) return true;
        // a word in another alphabet is a real name
        if (compact.Any(c => char.IsLetter(c) && c > 0x24F)) return false;
        return !LetterRuns(stem).Any(w => (w.Length >= 3 || KeepShort.Contains(w)) && w.Any(char.IsLetter) && !Generic.Contains(w)
            && !IsRandomId(w) && !(w.Length >= 8 && w.Any(char.IsDigit)));
    }

    /// "a8f3e9c2b1d4", "f_3a9c1e77", "Xk9fQ2LmP0aZ7bT1"
    static bool IsRandomId(string s)
    {
        var lower = s.ToLowerInvariant();
        if (!lower.Any(char.IsDigit) || !lower.Any(char.IsLetter)) return false;
        if (lower.Length >= 10 && lower.All(char.IsAsciiHexDigit)) return true;
        return lower.Length >= 16 && lower.Zip(lower.Skip(1)).Count(p => char.IsDigit(p.First) != char.IsDigit(p.Second)) >= 4;
    }

    /// Letter runs and digit runs: "IMG_2775" -> ["img", "2775"], "inv0042" -> ["inv", "0042"]
    static List<string> LetterRuns(string s)
    {
        var words = new List<string>();
        var cur = new StringBuilder();
        bool? digits = null;
        void End() { if (cur.Length > 0) words.Add(cur.ToString()); cur.Clear(); }
        foreach (var ch in s.ToLowerInvariant())
        {
            if (!char.IsAsciiLetterOrDigit(ch)) { End(); digits = null; continue; }
            var d = char.IsAsciiDigit(ch);
            // "w2" and "q4" stay whole
            if (digits is { } was && was != d && cur.Length > 0 && !(cur.Length <= 2 && !was)) End();
            cur.Append(ch);
            digits = d;
        }
        End();
        return words;
    }

    // ---- words -> name

    /// Accents off, a few letters spelled out: "Café Straße" -> "cafe strasse".
    internal static string Plain(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(ch switch { 'ß' => "ss", 'æ' or 'Æ' => "ae", 'œ' or 'Œ' => "oe", 'ø' or 'Ø' => "o", 'đ' or 'Đ' => "d", 'ł' or 'Ł' => "l", 'ı' => "i", _ => ch.ToString() });
        }
        return sb.ToString().ToLowerInvariant();
    }

    internal static string FirstLine(string raw)
    {
        var s = raw.Trim();
        var cut = s.IndexOfAny(['\n', '\r']);
        return cut >= 0 ? s[..cut] : s;
    }

    /// "Stripe Invoice #1043 – Nov 2026" -> "stripe-invoice-1043-nov-2026". Keeps years and real numbers,
    /// drops stray one- or two-digit numbers, word fragments, filler, repeats and split compounds
    /// ("quicktime-player-quick-time" -> "quicktime-player"). null when nothing honest is left.
    public static string? Clean(string raw, int maxWords = 7, int maxLength = 60)
    {
        var s = Plain(FirstLine(raw).Trim('"', '\'', '`', '*', '.', ':'));
        var dot = s.LastIndexOf('.');
        if (dot >= 0 && s.Length - dot <= 5 && s[(dot + 1)..].All(char.IsLetter)) s = s[..dot];
        var words = Rules.Tokens(s).Where(w =>
            !Filler.Contains(w) && !NeverInNames.Contains(w)
            && (w.All(char.IsDigit) ? w.Length is >= 3 and <= 10 : w.Length > 2 || KeepShort.Contains(w))).ToList();
        // split compounds: "quick" + "time" when "quicktime" is there too
        var all = words.ToHashSet();
        var drop = new HashSet<int>();
        for (var i = 0; i + 1 < words.Count; i++)
            if (all.Contains(words[i] + words[i + 1])) { drop.Add(i); drop.Add(i + 1); }
        return Join(words.Where((_, i) => !drop.Contains(i)), maxWords, maxLength);
    }

    /// Words in order, each once, as "a-b-c" within the limits. null when too little is left.
    internal static string? Join(IEnumerable<string> words, int maxWords, int maxLength)
    {
        var name = "";
        foreach (var w in words.Distinct().Take(maxWords))
        {
            var next = name.Length == 0 ? w : name + "-" + w;
            if (next.Length > maxLength) break;
            name = next;
        }
        return name.Length >= 3 ? name : null;
    }

    /// Drops every word the file doesn't back up. A word counts when it (or its first five letters)
    /// appears in the file's text, its old name or where it came from; kinds of document count on their
    /// own; month names count only when the text has that month. null when fewer than `minWords` survive.
    public static string? Grounded(string slug, string evidence, int minWords = 2, bool allowDescribers = true)
    {
        var hay = " " + string.Concat(evidence.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ')) + " ";
        var squashed = hay.Replace(" ", "");
        bool Appears(string w) => hay.Contains(" " + w, StringComparison.Ordinal) || squashed.Contains(w, StringComparison.Ordinal)
            || (w.Length >= 6 && hay.Contains(" " + w[..5], StringComparison.Ordinal));
        var kept = slug.Split('-', StringSplitOptions.RemoveEmptyEntries).Where(w =>
        {
            if (w.Length >= 3 && Months.TryGetValue(w[..3], out var forms) && forms.Contains(w)) return forms.Any(f => hay.Contains(" " + f, StringComparison.Ordinal));
            if (w.All(char.IsDigit)) return hay.Contains(w, StringComparison.Ordinal);
            return Appears(w) || (allowDescribers && Describers.Contains(w));
        }).ToList();
        return kept.Count >= minWords && kept.Any(w => !Describers.Contains(w) || Appears(w)) ? string.Join('-', kept) : null;
    }

    [GeneratedRegex(@"[<>:""/\\|?*]")] private static partial Regex NotAllowed();

    /// Your own name, as you typed it: only what Windows can't take (\ / : * ? " < > |) is swapped, a
    /// typed extension isn't doubled, and the file keeps its own. null for an empty or unusable name.
    public static string? ManualFileName(string typed, string original)
    {
        var t = NotAllowed().Replace(typed.Trim(), "-");
        var ext = Rules.SplitExt(original).Ext;
        if (ext.Length > 0 && t.EndsWith("." + ext, StringComparison.OrdinalIgnoreCase)) t = t[..^(ext.Length + 1)];
        t = string.Concat(t.Where(c => !char.IsControl(c))).Trim().TrimEnd('.', ' ');
        if (t.Length is 0 or > 200 || t.StartsWith('.')) return null;
        var name = ext.Length == 0 ? t : $"{t}.{ext}";
        return Safety.IsSafeName(name) ? name : null;
    }

    /// "stripe-invoice-1043" + "download (2).PDF" -> "stripe-invoice-1043.pdf"
    public static string FileName(string slug, string original)
    {
        var ext = Rules.SplitExt(original).Ext;
        return ext.Length == 0 ? slug : $"{slug}.{ext}";
    }

    [GeneratedRegex(@"[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase)] private static partial Regex Email();
    [GeneratedRegex(@"\d[\d \-]{8,}\d")] private static partial Regex LongNumber();

    /// Keeps email addresses, phone, card and account numbers out of names.
    public static string Redact(string s) => LongNumber().Replace(Email().Replace(s, ""), "");
}

/// Screenshot naming rules.
public static partial class ScreenshotNames
{
    static readonly HashSet<string> Banned = Rules.Set("screenshot screen shot capture image picture photo text of a an the png jpg jpeg file");

    /// When a screenshot was taken, as Windows writes it ("2026-12-20 094122") or as a Mac does
    /// ("2026-12-01 at 9.41.22 AM").
    [GeneratedRegex(@"\d{4}-\d{2}-\d{2} (?:\d{6}|\p{L}+ \d{1,2}[.:]\d{2}[.:]\d{2}(?:[ \u00A0\u202F]?[AaPp]\.?[Mm]\.?)?)(?!\d)")]
    private static partial Regex WhenRegex();
    [GeneratedRegex(@"^(?<words>.+) (?<day>\d{4}-\d{2}-\d{2})$|^(?<day>\d{4}-\d{2}-\d{2}) (?<words>.+)$")]
    private static partial Regex DayRegex();

    public static string? When(string name) => WhenRegex().Match(name) is { Success: true } m ? m.Value : null;

    /// "Screenshot 2026-12-20 094122.png" -> that moment, on this PC's clock.
    public static DateTime? CaptureDate(string name)
    {
        if (When(name) is not { } w) return null;
        return DateTime.TryParseExact(w, "yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    /// Words read from the picture -> "boarding-pass-jfk". null when nothing usable is left.
    public static string? Slug(string raw, int maxWords = 6, int maxLength = 48)
    {
        var s = NameRules.Plain(NameRules.FirstLine(raw));
        var dot = s.LastIndexOf('.');
        if (dot >= 0 && s.Length - dot <= 5) s = s[..dot];
        // dates belong after the words, not in them
        var words = Rules.Tokens(s).Where(w => !Banned.Contains(w) && !(w.Length >= 4 && w.All(char.IsDigit) && (w.StartsWith("19") || w.StartsWith("20"))));
        return NameRules.Join(words, maxWords, maxLength);
    }

    /// "boarding-pass-jfk 2026-12-20 094122.png": the words first, then the day and time it was taken, as
    /// Windows wrote them. "Screenshot (12).png" has no time in it, so the file's own time is used.
    public static string FileName(string original, string slug, DateTime? created)
    {
        var (stem, ext) = Rules.SplitExt(original);
        var stamp = When(stem) ?? created?.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture);
        var name = stamp is null ? slug : $"{slug} {stamp}";
        return ext.Length == 0 ? name : $"{name}.{ext}";
    }

    /// The words and the time of a Tidy name: "weekly-sync 2026-12-20 094122". Any other name is all words.
    public static (string Words, string? When) Split(string stem)
    {
        if (WhenRegex().Match(stem) is { Success: true } m && m.Index > 0 && m.Index + m.Length == stem.Length && stem[m.Index - 1] == ' ')
            return (stem[..(m.Index - 1)], m.Value);
        return DayRegex().Match(stem) is { Success: true } d ? (d.Groups["words"].Value, d.Groups["day"].Value) : (stem, null);
    }
}
