using System.Globalization;

namespace Tidy.Core;

public static class Fmt
{
    /// Explorer's units: 1 KB is 1,024 bytes, three figures ("2.35 MB", "120 KB").
    public static string Bytes(long n)
    {
        if (n < 1024) return Count(n, "byte");
        double v = n;
        var unit = -1;
        string[] units = ["KB", "MB", "GB", "TB", "PB"];
        do { v /= 1024; unit++; } while (v >= 1000 && unit < units.Length - 1);
        var digits = v >= 100 ? 0 : v >= 10 ? 1 : 2;
        // cut, never rounded up, like Explorer; a trailing ".0" says nothing
        var scale = Math.Pow(10, digits);
        return (Math.Floor(v * scale) / scale).ToString("0.##", CultureInfo.CurrentCulture) + " " + units[unit];
    }

    /// "Nov 24", or "Nov 24, 2025" when it isn't this year.
    public static string Day(DateTime d, DateTime? now = null) =>
        d.ToString(d.Year == (now ?? DateTime.Now).Year ? "MMM d" : "MMM d, yyyy", CultureInfo.InvariantCulture);

    public static string Count(long n, string one, string? many = null) => $"{n.ToString("N0", CultureInfo.CurrentCulture)} {(n == 1 ? one : many ?? one + "s")}";

    /// Files going to the Recycle Bin, saying plainly how many are duplicates:
    /// "12 duplicates", "3 files", "12 duplicates and 3 other files".
    public static string BinCount(int total, int duplicates)
    {
        var d = Math.Clamp(duplicates, 0, total);
        if (d == 0) return Count(total, "file");
        return d == total ? Count(total, "duplicate") : $"{Count(d, "duplicate")} and {Count(total - d, "other file")}";
    }

    /// "Just now", "12 minutes ago", "Yesterday", "Dec 3".
    public static string Ago(DateTime then, DateTime? at = null)
    {
        var now = at ?? DateTime.Now;
        var t = now - then;
        if (t.TotalMinutes < 1) return "Just now";
        if (t.TotalHours < 1) return $"{Count((int)t.TotalMinutes, "minute")} ago";
        if (then.Date == now.Date) return $"{Count((int)t.TotalHours, "hour")} ago";
        return then.Date == now.Date.AddDays(-1) ? "Yesterday" : Day(then, now);
    }
}
