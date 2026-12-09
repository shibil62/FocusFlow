using System.Globalization;

namespace FocusFlow.Utilities;

/// <summary>Date/time helpers. All persisted times are epoch milliseconds, exactly like the Java original.</summary>
public static class Time
{
    public static TimeZoneInfo Zone => TimeZoneInfo.Local;
    private static readonly CultureInfo En = CultureInfo.InvariantCulture; // English names; app is English-only (README), and invariant mode avoids loading ICU (lower RAM)

    public static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>Wall-clock -> epoch ms. Mirrors java.time: a time inside a DST gap moves forward by the gap, an ambiguous time takes the earlier offset.</summary>
    public static long Ms(DateTime local)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        var tz = Zone;
        TimeSpan offset;
        if (tz.IsInvalidTime(local))
        {
            var before = tz.GetUtcOffset(local.AddDays(-1));
            var after = tz.GetUtcOffset(local.AddDays(1));
            local = local.Add(after - before);
            offset = after;
        }
        else if (tz.IsAmbiguousTime(local))
            offset = tz.GetAmbiguousTimeOffsets(local).Max();
        else
            offset = tz.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUnixTimeMilliseconds();
    }
    public static long? MsOrNull(DateTime? t) => t is null ? null : Ms(t.Value);

    public static DateTime Dt(long ms)
    {
        var utc = DateTimeOffset.FromUnixTimeMilliseconds(ms);
        return TimeZoneInfo.ConvertTime(utc, Zone).DateTime;
    }
    public static DateTime? DtOrNull(long? ms) => ms is null ? null : Dt(ms.Value);
    public static DateTime Today() => DateTime.Now.Date;

    public static long DaysBetween(DateTime a, DateTime b) => b.Date.DayNumber() - a.Date.DayNumber();
    public static int DayNumber(this DateTime d) => (int)(d.Date - DateTime.MinValue).TotalDays;
    /// <summary>ISO day of week, Monday = 1 ... Sunday = 7 (java.time.DayOfWeek.getValue()).</summary>
    public static int Iso(DayOfWeek d) => d == DayOfWeek.Sunday ? 7 : (int)d;

    public static string TimeText(DateTime t) => t.ToString("h:mm tt", En);
    public static string DateShort(DateTime d) => d.ToString("ddd, d MMM", En);
    public static string DateLong(DateTime d) => d.ToString("dddd, d MMMM yyyy", En);
    public static string DateMed(DateTime d) => d.ToString("d MMM yyyy", En);

    public static string Range(DateTime a, DateTime b)
    {
        var r = TimeText(a) + " – " + TimeText(b);
        long extra = DaysBetween(a, b);
        if (b.TimeOfDay == TimeSpan.Zero) extra--;
        if (extra > 0) r += extra == 1 ? " (+1 day)" : " (+" + extra + " days)";
        return r;
    }

    public static string RelativeDay(DateTime d)
    {
        var t = Today();
        if (d.Date == t) return "Today";
        if (d.Date == t.AddDays(1)) return "Tomorrow";
        if (d.Date == t.AddDays(-1)) return "Yesterday";
        return DateShort(d);
    }

    /// <summary>90 -> "1h 30m"</summary>
    public static string Minutes(long m)
    {
        if (m < 60) return m + "m";
        long h = m / 60, r = m % 60;
        return r == 0 ? h + "h" : h + "h " + r + "m";
    }
    public static string Seconds(long s) => s < 60 ? s + "s" : Minutes(JavaRound(s / 60.0));

    public static DateTime WeekStart(DateTime d, DayOfWeek first)
    {
        int diff = (Iso(d.DayOfWeek) - Iso(first) + 7) % 7;
        return d.Date.AddDays(-diff);
    }

    /// <summary>java.lang.Math.round semantics (round half up), NOT banker's rounding.</summary>
    public static long JavaRound(double x) => (long)Math.Floor(x + 0.5);
}
